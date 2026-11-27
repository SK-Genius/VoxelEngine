using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using SDL3;
using static mV2;

internal static partial class mVoxelThumbnails
{
	internal sealed partial class tCache
	{
		private sealed record tCompletion(
			tImage Entry,
			tInt32 Generation,
			tImage? Result,
			IntPtr Fence,
			tBool Changed = false
		);

		private sealed class tWorker : IDisposable
		{
			internal readonly BlockingCollection<Action<tCache>> Jobs = new();
			internal readonly ConcurrentQueue<tCompletion> Completed = new();
			internal mGpuResidentRenderer.tRenderer? Gpu;
			internal tInt64 Builds;
			private readonly Thread Thread;
			private tBool Disposed;

			internal tWorker()
			{
				this.Thread = new(
					() =>
					{
						var Renderer = new tCache { IsWorker = true };

						try
						{
							foreach (var Job in this.Jobs.GetConsumingEnumerable())
							{
								Job(Renderer);
							}
						}
						finally
						{
							this.Gpu?.Dispose();
						}
					}
				)
				{
					IsBackground = true,
					Name = "Voxel thumbnail loader",
				};

				this.Thread.Start();
			}

			internal void EnableGpu()
			{
				if (this.Gpu != null)
				{
					return;
				}
				
				var Gpu = new mGpuResidentRenderer.tRenderer(true);
				Gpu.ReleaseToPreviewWorker();
				this.Gpu = Gpu;
				this.Jobs.Add(_ => Gpu.AdoptPreviewWorker());
			}

			internal tInt32[] Validate(tNat32 aTexture)
			{
				var Done = new TaskCompletionSource<tInt32[]>(TaskCreationOptions.RunContinuationsAsynchronously);
				
				this.Jobs.Add(
					_ =>
					{
						try
						{
							Done.SetResult(this.Gpu!.ReadTextureForValidation(aTexture, V2(cSize)));
						}
						catch (Exception Error)
						{
							Done.SetException(Error);
						}
					}
				);
				
				return Done.Task.GetAwaiter().GetResult();
			}

			public void Dispose()
			{
				if (this.Disposed)
				{
					return;
				}
				
				this.Disposed = true;
				this.Jobs.CompleteAdding();
				this.Thread.Join();
				this.Jobs.Dispose();
			}
		}

		private void QueueLoad(IntPtr aRenderer, tImage aImage)
		{
			this.Worker ??= new();
			var Worker = this.Worker;
			var Gpu = this.Native != null;
			
			if (Gpu)
			{
				SDL.FlushRenderer(aRenderer);
				Worker.EnableGpu();
			}
			
			if (aImage.Texture == IntPtr.Zero)
			{
				aImage.Texture = this.NewTexture(aRenderer);
				aImage.GpuTexture = this.TextureHandle(aImage.Texture);
			}
			
			var Fence = Gpu ? Worker.Gpu!.PreviewAllocationFence() : IntPtr.Zero;
			aImage.Loading = true;
			aImage.Checking = false;
			aImage.Dirty = false;
			var Generation = ++aImage.Generation;
			var Options = this.Options;

			Worker.Jobs.Add(
				Renderer =>
				{
					Renderer.Configure(Options);
					tImage Result;
					tText[]? Ids = null;
					tText? Stamp = null;
					Renderer.Native = Gpu ? Worker.Gpu : null;
					Renderer.WorkerTarget = aImage.GpuTexture;

					try
					{
						if (Gpu)
						{
							Worker.Gpu!.WaitPreviewAllocation(Fence);
						}
						
						this.BeforeLoadForValidation?.Invoke(aImage.PathName);
						var File = new FileInfo(aImage.PathName);
						Interlocked.Increment(ref Worker.Builds);
						
						Result = mVoxelEnvironment.IsEnvironment(File.FullName)
						? Renderer.CreateScene(IntPtr.Zero, File.FullName, out Ids, out Stamp)
						: Renderer.Create(IntPtr.Zero, mVoxelSprite.Load(File.FullName));
						
						Result.SceneIds = Ids;
						Result.DependencyStamp = Stamp;
						Result.Modified = File.Exists ? File.LastWriteTimeUtc.Ticks : 0;
						Result.Length = File.Exists ? File.Length : 0;
					}
					catch (Exception Error)
					{
						Result = new() { Error = Error.Message };
					}

					Result.SceneIds = Ids;
					Result.DependencyStamp = Stamp;
					
					try
					{
						var File = new FileInfo(aImage.PathName);
						Result.Modified = File.Exists ? File.LastWriteTimeUtc.Ticks : 0;
						Result.Length = File.Exists ? File.Length : 0;
					}
					catch (IOException) { }
					
					Worker.Completed.Enqueue(
						new(aImage, Generation, Result, Gpu ? Worker.Gpu!.TakePreviewFence() : IntPtr.Zero)
					);
				}
			);
		}

		private void QueueCheck(tImage aImage)
		{
			var Worker = this.Worker!;
			aImage.Checking = true;
			aImage.DependencyChecked = Stopwatch.GetTimestamp();
			var Generation = aImage.Generation;
			var Modified = aImage.Modified;
			var Length = aImage.Length;
			var Ids = aImage.SceneIds;
			var Stamp = aImage.DependencyStamp;

			Worker.Jobs.Add(
				_ =>
				{
					var Changed = false;

					try
					{
						var File = new FileInfo(aImage.PathName);
						
						Changed =
						Modified != (File.Exists ? File.LastWriteTimeUtc.Ticks : 0)
						|| Length != (File.Exists ? File.Length : 0)
						|| Ids != null && Stamp != SceneStamp(File.FullName, Ids);
					}
					catch (Exception)
					{
						Changed = true;
					}

					Worker.Completed.Enqueue(new(aImage, Generation, null, IntPtr.Zero, Changed));
				}
			);
		}

		// Publish completed jobs before building the UI draw tree. Existing SDL
		// textures never get evicted or reused for another path while scrolling.
		internal void BeginFrame()
		{
			this.Drain();
		}

		private void Drain()
		{
			if (this.Worker == null)
			{
				return;
			}

			while (this.Worker.Completed.TryDequeue(out var Completion))
			{
				this.Worker.Gpu?.PublishPreviewFence(Completion.Fence);
				var Image = Completion.Entry;
				
				if (Image.Generation != Completion.Generation)
				{
					continue;
				}
				
				if (Completion.Result is not { } Result)
				{
					Image.Checking = false;
					Image.DependencyChecked = Stopwatch.GetTimestamp();
					Image.Dirty |= Completion.Changed;
					continue;
				}
				
				if (Result.Error == null && Result.Pixels.Length > 0)
				{
					this.SetPixels(Image.Texture, Result.Pixels);
				}
				
				Image.Pixels = Result.Pixels;
				Image.Empty = Result.Empty;
				Image.Error = Result.Error;
				Image.Modified = Result.Modified;
				Image.Length = Result.Length;
				Image.SceneIds = Result.SceneIds;
				Image.DependencyStamp = Result.DependencyStamp;
				
				Image.ValidationReadback =
				Result.Pixels.Length > 0 || Result.Error != null
				? null
				: () => this.Worker.Validate(Image.GpuTexture);
				
				Image.DependencyChecked = Stopwatch.GetTimestamp();
				Image.Loading = false;
				Image.Checking = false;
			}
		}

		// Only explicit test callers may block waiting for a thumbnail/read pixels.
		internal tImage GetFileForValidation(IntPtr aRenderer, tText aPath)
		{
			this.BeginFrame();
			var Image = this.GetFile(aRenderer, aPath);
			
			if (!Image.Loading && !Image.Checking && !Image.Dirty)
			{
				this.QueueCheck(Image);
			}
			
			var Start = Stopwatch.GetTimestamp();

			while (Image.Loading || Image.Checking || Image.Dirty)
			{
				this.BeginFrame();
				this.GetFile(aRenderer, aPath);
				
				if (Stopwatch.GetElapsedTime(Start).TotalSeconds > 60)
				{
					throw new TimeoutException("Thumbnail loader did not finish: " + aPath);
				}
				
				Thread.Sleep(1);
			}

			return Image;
		}
	}
}