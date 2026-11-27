using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using ImGUI.SDL3;
using static mV2;
using static mVoxelRenderer;

internal static class LazyThumbnailChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext)
	{
		var Checks = 0;
		var Folder = Path.Combine(Path.GetTempPath(), "VoxelLazy-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);

		try
		{
			var Voxels = mVoxelSprite.Create(4);
			Voxels[1, 1, 1] = RGB(4, 1, 2);
			
			for (var I = 0; I < 200; I++)
			{
				mVoxelSprite.Save(Path.Combine(Folder, $"a{I:D3}_Item.vxx"), Voxels);
			}
			
			var ScenePath = Path.Combine(Folder, "Scene.venv");
			
			mVoxelEnvironment.Save(
				ScenePath,
				new()
				{
					Assets = ["a000"],
					Instances =
					[
						new() { AssetIndex = 0, Position = [-9, 0, 0] },
						new() { AssetIndex = 0, Position = [9, 0, 0] },
					],
				}
			);
			
			tInt32[]? ExpectedScene = null;

			foreach (var Gpu in new[] { false, true })
			{
				using var Cache = new mVoxelThumbnails.tCache();
				Cache.UseGpu(Gpu);
				var UIThread = Environment.CurrentManagedThreadId;
				var LoaderThread = UIThread;
				using var Gate = new ManualResetEventSlim();
				
				Cache.BeforeLoadForValidation = _ =>
				{
					LoaderThread = Environment.CurrentManagedThreadId;
					Gate.Wait(TimeSpan.FromSeconds(5));
				};
				
				var Image = Cache.GetFile(aContext.Renderer, ScenePath);
				
				Check(
					Image.Loading
					&& Image.Error == null
					&& ReferenceEquals(Image, Cache.GetFile(aContext.Renderer, ScenePath)),
					"A pending thumbnail was not a stable lazy object."
				);
				
				Check(
					Cache.FileBuilds == 0 && Cache.CachedPaths.Length == 1,
					"A cache lookup loaded or duplicated a pending thumbnail."
				);
				
				SpinWait.SpinUntil(() => LoaderThread != UIThread, TimeSpan.FromSeconds(5));
				Gate.Set();
				Cache.BeforeLoadForValidation = null;
				var Scene = Cache.GetFileForValidation(aContext.Renderer, ScenePath);
				
				Check(
					!Scene.Loading && Scene.Error == null && LoaderThread != UIThread,
					"The thumbnail did not load on a background thread: " + Scene.Error
				);
				
				var Before = Scene.ReadPixelsForValidation().ToArray();
				ExpectedScene ??= Before;
				Check(ExpectedScene.SequenceEqual(Before), "Background GPU and software scene previews differ.");
				var Texture = Scene.Texture;
				var SceneHandle = Scene.GpuTexture;
				
				using var Host = new mVoxelEditorWin.tWindowState
				{
					Editor = mVoxelEditor.Create(V2(320, 240), 1),
					UIRenderer = aContext.Renderer,
					ShowAssets = false,
				};
				
				Host.Editor.TargetBlock = Voxels;
				Host.Editor.MousePos = V2(-1);
				mVoxelEditorWin.SetIsometricView(Host);
				
				if (Gpu)
				{
					mVoxelEditorWin.ToggleRenderer(Host);
				}
				
				var Entries = Enumerable
				.Range(0, 200)
				.Select(I => Cache.GetFile(aContext.Renderer, Path.Combine(Folder, $"a{I:D3}_Item.vxx")))
				.ToArray();
				
				foreach (var I in Enumerable.Range(0, 200))
				{
					Check(
						ReferenceEquals(
							Entries[I],
							Cache.GetFile(aContext.Renderer, Path.Combine(Folder, $"a{I:D3}_Item.vxx"))
						),
						"Fast scrolling queued a duplicate lazy entry."
					);
				}
				
				var Start = Stopwatch.GetTimestamp();
				
				while (Entries.Any(a => a.Loading))
				{
					if (Gpu)
					{
						mVoxelEditorWin.RenderFrame(Host, aContext, V2(320, 240));
					}
					
					Cache.BeginFrame();
					Thread.Sleep(1);
					
					if (Stopwatch.GetElapsedTime(Start).TotalSeconds > 60)
					{
						throw new TimeoutException("Background previews did not finish.");
					}
				}
				
				Check(
					!Gpu
					|| Host.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer
					&& Host.RendererError.Length == 0,
					"Concurrent preview loading disabled the main GPU renderer: " + Host.RendererError
				);
				
				Check(
					Entries.All(a => a.Error == null)
					&& Entries.Select(a => a.Texture).Append(Texture).Distinct().Count() == 201,
					"Scene and item previews reused a texture or failed to load."
				);
				
				Check(
					Scene.Texture == Texture
					&& Scene.GpuTexture == SceneHandle
					&& Before.SequenceEqual(Scene.ReadPixelsForValidation()),
					"Item scrolling overwrote the scene preview."
				);
				
				Check(
					Cache.FileBuilds == 201
					&& ReferenceEquals(Scene, Cache.GetFileForValidation(aContext.Renderer, ScenePath))
					&& Cache.FileBuilds == 201,
					"Scrolling evicted/reloaded a scene preview."
				);
				
				Check(
					Cache.CachedPaths.Length == 201 && Entries.All(a => a.Texture != IntPtr.Zero),
					"The dictionary evicted populated lazy entries."
				);
				
				Cache.UseGpu(!Gpu);
				
				Check(
					ReferenceEquals(Scene, Cache.GetFileForValidation(aContext.Renderer, ScenePath))
					&& Cache.FileBuilds == 201,
					"A renderer switch discarded ready previews."
				);
				
				Cache.UseGpu(Gpu);
				
				Check(
					!Gpu
					|| Scene.Pixels.Length == 0
					&& Cache.WorkerStatistics is { MetadataReadBytes: 0 }
					&& Cache.BufferCopyBytes == 0,
					"The GPU loader copied buffers or used a CPU image."
				);
				
				Voxels[1, 1, 1] = RGB(1, 4, 0);
				var ItemPath = Path.Combine(Folder, "a000_Item.vxx");
				mVoxelSprite.Save(ItemPath, Voxels);
				Cache.Invalidate(ItemPath);
				var Updated = Cache.GetFileForValidation(aContext.Renderer, ScenePath);
				
				Check(
					ReferenceEquals(Scene, Updated)
					&& Updated.Texture == Texture
					&& !Before.SequenceEqual(Updated.ReadPixelsForValidation()),
					"An edited asset failed to update its stable dependent scene entry."
				);
				
				Voxels[1, 1, 1] = RGB(4, 1, 2);
				mVoxelSprite.Save(ItemPath, Voxels);
			}
		}
		finally
		{
			Directory.Delete(Folder, true);
		}

		return Checks;
		
		void Check(tBool aValue, tText aMessage)
		{
			if (!aValue)
			{
				throw new Exception(aMessage);
			}
			
			Checks++;
		}
	}
}