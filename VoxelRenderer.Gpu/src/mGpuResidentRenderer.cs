using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using static mM3x3;
using static mV2;
using static mV3;
using static mVoxelRenderer;

// The editor's native path. CPU state consists of voxel sources, instance commands
// and allocation/cache metadata. Frame images, atlas contents and shadows stay on
// the GPU.
public static partial class mGpuResidentRenderer
{
	public readonly record struct tShaderProgress(tInt32 Total, tInt32 Completed, tText Current);
	private static readonly tText[] cShaderNames = ["Init", "Raster", "ObjectView", "SmoothRaster", "SmoothReduce", "SmoothBlur", "Shadow", "Clear", "Batch", "Resolve", "Pick", "Shade", "Box2x", "Selection", "ToolSetup", "ToolClear", "ToolRaster", "ToolResolve", "PreviewBounds", "Preview", "Thumbnail", "ReferenceStore", "ReferenceComposite", "Layers", "Hq3x", "PixelUpscale"];
	public sealed class tStatistics
	{
		public tInt64 VoxelUploadBytes;
		public tInt64 CommandUploadBytes;
		public tInt64 PickReadBytes;
		public tInt64 MetadataReadBytes;
		public tInt64 ValidationReadBytes;
		public tInt64 SpriteBuilds;
		public tInt64 SmoothingBuilds;
		public tInt64 SmoothingDispatches;
		public tInt64 SmoothingScratchBytes;
		public tInt64 ShadowBuilds;
		public tInt64 Frames;
		public tInt64 BatchDispatches;
		public tInt64 FrameSpritePixels;
		public tInt64 FrameSpriteThreads;
		public tInt64 FrameShadowThreads;
		public tInt64 LightUploadBytes;
		public tInt64 LightVoxelUploadBytes;
		public tInt64 SpriteCompactions;
		public tInt64 ShadowCompactions;
		public tInt32 VisibleInstances;
	}

	public sealed class tAsset
	{
		internal tNat32 Buffer;
		internal tInt32 Id;
		internal tInt64 Used;
		internal tInt64 Bytes;
		internal tInt32 BrickCount;
		public tV3 Size { get; internal set; }
		public tV3 Min { get; internal set; }
		public tV3 Max { get; internal set; }
		public tBool Empty { get; internal set; }
		public tNat8 Materials { get; internal set; }
		internal tCustomColors Colors = new();
		public tSmoothingMode SmoothMode { get; internal set; }
		public tBool Smoothing => this.SmoothMode != tSmoothingMode.Off;

		public (tV3 Min, tV3 Max) Bounds(tInt32 aRotation) =>
		mVoxelOrientation.Bounds(this.Min, this.Max, this.Size, aRotation);
	}

	private sealed record tSpriteEntry(
		tInt32 Offset,
		tV2 Size,
		tV3 Center,
		tV3 Dimensions,
		tInt32 TransparentOffset,
		tInt32 AllocationOffset,
		tInt32 AllocationCount
	)
	{
		internal tInt64 Used;
	}

	private readonly record struct tSpriteLayout(tV2 Size, tV3 Center, tV3 Dimensions);

	private sealed record tShadowEntry(tInt32 Offset, tV2 Size)
	{
		internal tInt64 Used;
	}

	// Fixed physical pages; compaction changes CPU address metadata only.
	private sealed class tAtlas(
		tOpenGL aGL,
		tInt32 aStride,
		tInt32 aBudget,
		tNat32 aPageBuffer,
		tInt32 aPageOffset,
		Action<tInt32> aUploaded
	)
	{
		internal const tInt32 PageSize = 64;
		internal const tInt32 PageTableSize = 1 << 20;
		internal readonly tNat32 Buffer = aGL.NewBuffer();
		internal tInt32 Capacity;
		internal tInt32 Used;
		internal readonly List<(tInt32 Offset, tInt32 Count)> Free = new();
		private Dictionary<tInt32, tInt32[]> Allocations = new();
		private readonly Stack<tInt32> PhysicalFree = new();
		internal tInt32 Live => Used - Free.Sum(a => a.Count);
		internal tInt32 Limit => aBudget / aStride / PageSize * PageSize;

		internal tInt32 Allocate(tInt32 aCount)
		{
			if (aCount <= 0)
			{
				return 0;
			}
			
			var Count = checked((aCount + PageSize - 1) / PageSize * PageSize);
			
			if (Count > Limit - Live)
			{
				return -1;
			}

			if (Capacity == 0)
			{
				aGL.Allocate(Buffer, Limit * aStride);
				Capacity = Limit;
				
				for (var I = Limit / PageSize - 1; I >= 0; I--)
				{
					PhysicalFree.Push(I);
				}
			}

			var Offset = -1;

			for (var I = 0; I < Free.Count; I++)
			{
				var Block = Free[I];
				
				if (Block.Count < Count)
				{
					continue;
				}
				
				Free.RemoveAt(I);
				
				if (Block.Count > Count)
				{
					Free.Add((Block.Offset + Count, Block.Count - Count));
				}
				
				Offset = Block.Offset;
				break;
			}

			if (Offset < 0)
			{
				if (Used + Count > Limit)
				{
					return -1;
				}
				
				Offset = Used;
				Used += Count;
			}
			
			var Pages = new tInt32[Count / PageSize];
			
			for (var I = 0; I < Pages.Length; I++)
			{
				Pages[I] = PhysicalFree.Pop();
			}
			
			Allocations.Add(Offset, Pages);
			UploadPages(Offset, Pages);
			return Offset;
		}

		private unsafe void UploadPages(tInt32 aOffset, tInt32[] aPages)
		{
			fixed (tInt32* P = aPages)
			{
				aGL.Update(aPageBuffer, (IntPtr)P, aPages.Length * 4, (aPageOffset + aOffset / PageSize) * 4);
			}
			
			aUploaded(aPages.Length * 4);
		}

		internal void Release(tInt32 aOffset, tInt32 aCount)
		{
			if (aCount <= 0)
			{
				return;
			}
			
			var Pages = Allocations[aOffset];
			Allocations.Remove(aOffset);
			
			foreach (var Page in Pages)
			{
				PhysicalFree.Push(Page);
			}
			
			Free.Add((aOffset, Pages.Length * PageSize));
			Free.Sort((a, b) => a.Offset.CompareTo(b.Offset));

			for (var I = Free.Count - 2; I >= 0; I--)
			{
				if (Free[I].Offset + Free[I].Count == Free[I + 1].Offset)
				{
					Free[I] = (Free[I].Offset, Free[I].Count + Free[I + 1].Count);
					Free.RemoveAt(I + 1);
				}
			}

			if (Free.Count > 0 && Free[^1].Offset + Free[^1].Count == Used)
			{
				Used = Free[^1].Offset;
				Free.RemoveAt(Free.Count - 1);
			}
		}

		internal Dictionary<tInt32, tInt32> Compact(IEnumerable<(tInt32 Offset, tInt32 Count)> aBlocks)
		{
			var Offsets = new Dictionary<tInt32, tInt32>();
			var Next = new Dictionary<tInt32, tInt32[]>();
			var End = 0;

			foreach (var Block in aBlocks.OrderBy(a => a.Offset))
			{
				var Pages = Allocations[Block.Offset];
				Offsets.Add(Block.Offset, End);
				Next.Add(End, Pages);
				UploadPages(End, Pages);
				End += Pages.Length * PageSize;
			}

			Allocations = Next;
			Used = End;
			Free.Clear();
			return Offsets;
		}
	}

	public sealed partial class tRenderer : iRenderer
	{
		private readonly tOpenGL GL;
		private readonly Dictionary<tText, tNat32> Programs = new();
		private readonly Dictionary<(tColor[,,] Source, tInt64 Revision), tAsset> Assets = new();
		
		private readonly Dictionary<
			(
				tInt32 Asset,
				tInt32 Rotation,
				tM3x3 Matrix,
				tAxis[,] Normals,
				tInt16[,] Depths,
				tV2 Clip,
				tV2 Size,
				tSmoothingMode Smoothing,
				tObjectView? View
			),
			tSpriteEntry
		> Sprites = new();
		
		private readonly Dictionary<(tInt32 Asset, tInt32 Rotation, tV3 Light, tInt32 Phase, tObjectView? View), tShadowEntry> Shadows = new();
		private readonly tAtlas SpriteAtlas;
		private readonly tAtlas ShadowAtlas;
		private readonly tNat32 PatternBuffer;
		private readonly tNat32 FrameBuffer;
		private readonly tNat32 ReferenceBuffer;
		private readonly tNat32 ShadowBuffer;
		private readonly tNat32 WinnerBuffer;
		private readonly tNat32 InstanceBuffer;
		private readonly tNat32 BatchIndexBuffer;
		private readonly tNat32 PickBuffer;
		private readonly tNat32 AtlasPageBuffer;
		private readonly tNat32 SmoothHighBuffer;
		private readonly tNat32 SmoothLowBuffer;
		private readonly tNat32 StrictPatternBuffer;
		private readonly tNat32 ToolInfoBuffer;
		private readonly tNat32 ToolFrameBuffer;
		private readonly tNat32 PreviewBoundsBuffer;
		private readonly tNat32 PointLightBuffer;
		private readonly tNat32 LightVoxelBuffer;
		private readonly tNat32 LightMapBuffer;
		private tInt32[]? UploadedLightVoxels;
		private readonly List<tInt32> Commands = new();
		private readonly List<tInt32> ShadowCommands = new();
		private tCamera Camera;
		private tCamera PatternCamera;
		private tV3 Light;
		private tLightColors LightColors;
		private tV2 Size;
		private tV2 ShadowSize;
		private tV2 ShadowOffset;
		private tV3 ShadowOrigin;
		private tShadowMode ShadowMode = tShadowMode.Hard;
		private tInt32 NextAsset;
		private tInt32 InstanceCount;
		private tInt64 Generation;
		private tInt64 AssetBytes;
		private tV2 LastPick = V2(-1);
		private tInt64 PickGeneration = -1;
		private tPixel PickValue;
		private tNat32 LastTexture;
		private tBool LastReferenceTool;
		private tNat32 OwnedTexture;
		private tV2 OwnedSize;
		private tNat32 SampleTexture;
		private tV2 SampleTextureSize;
		public tText Name => this.GL.Name + " / resident atlas";
		public tStatistics Statistics { get; } = new();
		public tInt32 SpriteEntries => this.Sprites.Count;
		public tInt32 ShadowEntries => this.Shadows.Count;
		public tInt64 BufferReadBytes => this.GL.BufferReadBytes;
		public tInt64 BufferCopyBytes => this.GL.BufferCopyBytes;
		public tInt64 ContextActivations => this.GL.ContextActivations;

		// Keep source/instance commands and Render in one compute context.
		// Render publishes the final texture; no SDL operations inside this scope.
		public IDisposable BeginCommands() => this.GL.Enter();

		public tRenderer(tBool aShareCurrent = false, Action<tShaderProgress>? aShaderProgress = null)
		: this(aShareCurrent, 512 * 1024 * 1024, 256 * 1024 * 1024, 512, aShaderProgress) { }

		internal tRenderer(tBool aShareCurrent, tInt32 aSpriteBudget, tInt32 aShadowBudget, tInt32 aSmoothingTileSize = 512, Action<tShaderProgress>? aShaderProgress = null)
		{
			if (aSmoothingTileSize < 1 || aSmoothingTileSize > 512)
			{
				throw new ArgumentOutOfRangeException(nameof(aSmoothingTileSize));
			}
			
			this.SmoothingTileSize = aSmoothingTileSize;
			aShaderProgress?.Invoke(new(cShaderNames.Length, 0, "OpenGL context"));
			this.GL = new(aShareCurrent);

			try
			{
				var Assembly = typeof(tRenderer).Assembly;
				
				tText Read(tText aName)
				{
					using var S = Assembly.GetManifestResourceStream(
						$"VoxelRenderer.Gpu.Shaders.Resident{aName}.glsl"
					)!;
					
					using var R = new StreamReader(S);
					return R.ReadToEnd();
				}
				
				var Common = Read("Common") + "\n" + Read("PointLighting");
				var PixelImages = Read("PixelImages") + "\n" + Read("PixelFilter");
				
				var CompletedShaders = 0;
				
				foreach (var Name in cShaderNames)
				{
					Report(Name);
					var Trace = Environment.GetEnvironmentVariable("VOXEL_GPU_SHADER_TIMINGS") == "1";
					var Compilation = System.Diagnostics.Stopwatch.StartNew();
					if (Trace) { Console.WriteLine("Compiling GPU shader " + Name); }
					
					this.Programs.Add(
						Name,
						this.GL.Compile(
							(
								Name switch
								{
									"Layers" => Read("Common"),
									"Hq3x" or "PixelUpscale" or "Preview" => PixelImages,
									_ => Common,
								}
							)
							+ "\n"
							+ (Name.StartsWith("Smooth", StringComparison.Ordinal) ? Read("Smoothing") + "\n" + Read("StrictSmoothing") + "\n" : "")
							+ Read(Name)
						)
					);
					
					if (Trace) { Console.WriteLine($"Compiled {Name}: {Compilation.Elapsed.TotalMilliseconds:F0} ms"); }
					CompletedShaders++;
					Report("");
				}
				
				void Report(tText Current)
				{
					if (aShaderProgress == null) { return; }
					this.GL.RestoreShared();
					
					try { aShaderProgress(new(cShaderNames.Length, CompletedShaders, Current)); }
					finally { this.GL.MakeCurrent(); }
				}

				this.AtlasPageBuffer = this.GL.NewBuffer();
				this.GL.Allocate(this.AtlasPageBuffer, tAtlas.PageTableSize * 2 * 4);
				
				this.SpriteAtlas = new(
					this.GL,
					16,
					aSpriteBudget,
					this.AtlasPageBuffer,
					0,
					a =>
					this.Statistics.CommandUploadBytes += a
				);
				
				this.ShadowAtlas = new(
					this.GL,
					4,
					aShadowBudget,
					this.AtlasPageBuffer,
					tAtlas.PageTableSize,
					a =>
					this.Statistics.CommandUploadBytes += a
				);
				
				this.SmoothHighBuffer = this.GL.NewBuffer();
				this.SmoothLowBuffer = this.GL.NewBuffer();
				this.StrictPatternBuffer = this.GL.NewBuffer();
				var StrictPatterns = mStrictSmoothing.PlaneCommands();
				this.GL.Upload(this.StrictPatternBuffer, StrictPatterns);
				this.Statistics.CommandUploadBytes += StrictPatterns.Length * 4;
				this.GL.Allocate(this.SpriteAtlas.Buffer, 16);
				this.GL.Allocate(this.ShadowAtlas.Buffer, 4);
				this.PatternBuffer = this.GL.NewBuffer();
				this.FrameBuffer = this.GL.NewBuffer();
				this.ShadowBuffer = this.GL.NewBuffer();
				this.WinnerBuffer = this.GL.NewBuffer();
				this.InstanceBuffer = this.GL.NewBuffer();
				this.BatchIndexBuffer = this.GL.NewBuffer();
				this.PickBuffer = this.GL.NewBuffer();
				this.ReferenceBuffer = this.GL.NewBuffer();
				this.ToolInfoBuffer = this.GL.NewBuffer();
				this.ToolFrameBuffer = this.GL.NewBuffer();
				this.GL.Allocate(this.ToolInfoBuffer, 64);
				this.PreviewBoundsBuffer = this.GL.NewBuffer();
				this.GL.Allocate(this.PreviewBoundsBuffer, 16);
				this.GL.Allocate(this.PickBuffer, 32);
				this.GL.RestrictReadbacksToPixel(this.PickBuffer);
				this.PointLightBuffer = this.GL.NewBuffer();
				this.GL.Allocate(this.PointLightBuffer, 16);
				this.LightVoxelBuffer = this.GL.NewBuffer();
				this.GL.Allocate(this.LightVoxelBuffer, 16);
				this.LightMapBuffer = this.GL.NewBuffer();
				this.GL.Allocate(this.LightMapBuffer, 16);
			}
			catch
			{
				this.GL.Dispose();
				throw;
			}
			finally
			{
				this.GL.RestoreShared();
			}
		}

		private tNat32 Use(tText aName)
		{
			var P = this.Programs[aName];
			this.GL.Use(P);
			this.GL.Bind(9, this.AtlasPageBuffer);
			this.GL.Set(P, "atlasPaged", 1);
			return P;
		}

		private void V(tNat32 aProgram, tText aName, tV3 aValue) =>
		this.GL.Set(aProgram, aName, aValue.X, aValue.Y, aValue.Z);

		private void V(tNat32 aProgram, tText aName, tV2 aValue) => this.GL.Set(aProgram, aName, aValue.X, aValue.Y, 0);

		private void SetPointLighting(tNat32 aProgram, mPointLighting.tFrame? aLighting)
		{
			this.GL.Bind(13, this.PointLightBuffer);
			this.GL.Bind(14, this.LightVoxelBuffer);
			this.GL.Bind(15, this.LightMapBuffer);
			this.GL.Set(aProgram, "pointLightCount", aLighting?.Lights.Length ?? 0);
			this.GL.Set(aProgram, "hasLightMap", aLighting == null ? 0 : 1);
			this.GL.Set(aProgram, "showLightMap", aLighting?.ShowMap == true ? 1 : 0);
			
			if (aLighting == null)
			{
				return;
			}
			
			var Values = new tInt32[aLighting.Lights.Length * 12];

			for (var I = 0; I < aLighting.Lights.Length; I++)
			{
				var L = aLighting.Lights[I];
				var At = I * 12;
				Values[At] = L.Position.X;
				Values[At + 1] = L.Position.Y;
				Values[At + 2] = L.Position.Z;
				Values[At + 3] = L.Instance;
				Values[At + 4] = L.Color.X;
				Values[At + 5] = L.Color.Y;
				Values[At + 6] = L.Color.Z;
				Values[At + 7] = BitConverter.SingleToInt32Bits(L.Brightness);
				Values[At + 8] = BitConverter.SingleToInt32Bits(L.Radius);
				Values[At + 9] = (tInt32)L.Shadows;
			}

			this.GL.Allocate(this.PointLightBuffer, Math.Max(16, Values.Length * 4));
			
			if (Values.Length > 0)
			{
				this.GL.Update(this.PointLightBuffer, Values);
				this.Statistics.LightUploadBytes += Values.Length * 4;
			}
			
			var Packed = aLighting.Voxels.Pack();

			if (!ReferenceEquals(this.UploadedLightVoxels, Packed))
			{
				this.GL.Allocate(this.LightVoxelBuffer, Packed.Length * 4);
				this.GL.Update(this.LightVoxelBuffer, Packed);
				this.Statistics.LightVoxelUploadBytes += Packed.Length * 4;
				this.UploadedLightVoxels = Packed;
			}

			this.GL.Set(aProgram, "lightVoxelMask", aLighting.Voxels.TableSize - 1);
			this.GL.Allocate(this.LightMapBuffer, checked(this.Size.X * this.Size.Y * 16));
		}

		public System.Numerics.Vector3[] ReadLightMapForValidation()
		{
			using var Scope = this.GL.Enter();
			using var Readback = this.GL.ValidationReadback();
			var Values = new tInt32[this.Size.X * this.Size.Y * 4];
			this.GL.Read(this.LightMapBuffer, Values);
			this.Statistics.ValidationReadBytes += Values.LongLength * 4;
			var Result = new System.Numerics.Vector3[this.Size.X * this.Size.Y];

			for (var X = 0; X < this.Size.X; X++)
			{
				for (var Y = 0; Y < this.Size.Y; Y++)
				{
					var I = (X * this.Size.Y + Y) * 4;
					
					Result[Y * this.Size.X + X] = new(
						BitConverter.Int32BitsToSingle(Values[I]),
						BitConverter.Int32BitsToSingle(Values[I + 1]),
						BitConverter.Int32BitsToSingle(Values[I + 2])
					);
				}
			}

			return Result;
		}

		private void SetCamera(tNat32 aProgram)
		{
			this.V(aProgram, "matrixX", this.Camera.M.X);
			this.V(aProgram, "matrixY", this.Camera.M.Y);
			this.V(aProgram, "matrixZ", this.Camera.M.Z);
			this.V(aProgram, "inverseX", this.Camera.InvM.X);
			this.V(aProgram, "inverseY", this.Camera.InvM.Y);
			this.V(aProgram, "inverseZ", this.Camera.InvM.Z);
			this.GL.Set(aProgram, "determinant", this.Camera.Det);
			this.GL.Set(aProgram, "depthOffset", this.Camera.DepthOffset);
			this.GL.Set(aProgram, "pixelStep", this.Camera.Step);
			this.GL.Set(aProgram, "pixelSamples", this.Camera.Samples);
			this.V(aProgram, "canvasSize", this.Size);
			this.V(aProgram, "shadowSize", this.ShadowSize);
			this.V(aProgram, "shadowOffset", this.ShadowOffset);
			this.V(aProgram, "shadowOrigin", this.ShadowOrigin);
			this.GL.Set(aProgram, "shadowMode", (tInt32)(this.ShadowSize == V2() ? tShadowMode.Off : this.ShadowMode));
			this.V(aProgram, "light", this.Light);
		}

		public tAsset GetAsset(tColor[,,] aSource, tInt64 aRevision)
		{
			if (this.Assets.TryGetValue((aSource, aRevision), out var Found))
			{
				Found.Used = this.Generation;
				Found.SmoothMode = CustomColors(aSource).SmoothMode;
				return Found;
			}
			
			using var Timing = new tProfileScope(ref this.AssetLoadTicks);
			using var Scope = this.GL.Enter();
			
			// A mutable voxel source receives a new revision on edit; no per-frame
			// hashing or CPU image construction is required for cache invalidation.
			foreach (var Old in this.Assets.Where(a => ReferenceEquals(a.Key.Source, aSource)).ToArray())
			{
				this.RemoveAsset(Old.Key, Old.Value);
			}
			
			const tInt64 Budget = 128 * 1024 * 1024;
			
			var Asset = new tAsset
			{
				Size = V3(aSource.GetLength(0), aSource.GetLength(1), aSource.GetLength(2)),
				Used = this.Generation,
				Colors = CustomColors(aSource),
			};
			
			var (Table, Bricks, Bytes) = InspectVoxels(aSource, Asset);
			Asset.Bytes = Bytes;
			Asset.SmoothMode = Asset.Colors.SmoothMode;
			
			if (Asset.Bytes > Budget)
			{
				throw new NotSupportedException("The voxel asset exceeds the 128 MiB cache budget.");
			}
			
			while (this.Assets.Count >= 256 || this.AssetBytes + Asset.Bytes > Budget)
			{
				var Old = this.Assets.MinBy(a => a.Value.Used);
				
				if (Old.Value.Used == this.Generation)
				{
					throw new NotSupportedException("The frame exceeds the voxel cache budget.");
				}
				
				this.RemoveAsset(Old.Key, Old.Value);
			}
			
			Asset.Id = ++this.NextAsset;
			Asset.Buffer = this.GL.NewBuffer();

			try { this.UploadVoxelSource(Asset, aSource, Table, Bricks); }
			catch { this.GL.FreeBuffer(Asset.Buffer); throw; }

			this.Assets.Add((aSource, aRevision), Asset);
			this.AssetBytes += Asset.Bytes;
			return Asset;
		}

		private void RemoveAsset((tColor[,,], tInt64) aKey, tAsset aAsset)
		{
			foreach (var Item in this.Sprites.Where(a => a.Key.Asset == aAsset.Id).ToArray())
			{
				this.SpriteAtlas.Release(Item.Value.AllocationOffset, Item.Value.AllocationCount);
				this.Sprites.Remove(Item.Key);
			}
			
			foreach (var Item in this.Shadows.Where(a => a.Key.Asset == aAsset.Id).ToArray())
			{
				this.ShadowAtlas.Release(Item.Value.Offset, Item.Value.Size.X * Item.Value.Size.Y);
				this.Shadows.Remove(Item.Key);
			}
			
			this.GL.FreeBuffer(aAsset.Buffer);
			this.Assets.Remove(aKey);
			this.AssetBytes -= aAsset.Bytes;
		}

		private tInt32 AllocateSprite(tInt32 aPixels)
		{
			var Offset = this.SpriteAtlas.Allocate(aPixels);

			while (Offset < 0)
			{
				// Reclaim old views first. Once only this frame's pinned entries
				// remain, fragmented holes must not count as a full atlas.
				var Old = this.Sprites.MinBy(a => a.Value.Used);

				if (Old.Value == null || Old.Value.Used == this.Generation)
				{
					if ((tInt64)this.SpriteAtlas.Live + aPixels > this.SpriteAtlas.Limit)
					{
						throw new NotSupportedException(
							$"The frame exceeds the sprite atlas budget ({this.SpriteAtlas.Live * 16L} + {aPixels * 16L} > {this.SpriteAtlas.Limit * 16L} bytes)."
						);
					}
					
					this.CompactSprites();
				}
				else
				{
					this.SpriteAtlas.Release(Old.Value.AllocationOffset, Old.Value.AllocationCount);
					this.Sprites.Remove(Old.Key);
				}

				Offset = this.SpriteAtlas.Allocate(aPixels);
			}

			return Offset;
		}

		private tInt32 AllocateShadow(tInt32 aPixels)
		{
			var Offset = this.ShadowAtlas.Allocate(aPixels);

			while (Offset < 0)
			{
				var Old = this.Shadows.MinBy(a => a.Value.Used);

				if (Old.Value == null || Old.Value.Used == this.Generation)
				{
					if ((tInt64)this.ShadowAtlas.Live + aPixels > this.ShadowAtlas.Limit)
					{
						throw new NotSupportedException(
							$"The frame exceeds the shadow atlas budget ({this.ShadowAtlas.Live * 4L} + {aPixels * 4L} > {this.ShadowAtlas.Limit * 4L} bytes)."
						);
					}
					
					this.CompactShadows();
				}
				else
				{
					this.ShadowAtlas.Release(Old.Value.Offset, Old.Value.Size.X * Old.Value.Size.Y);
					this.Shadows.Remove(Old.Key);
				}

				Offset = this.ShadowAtlas.Allocate(aPixels);
			}

			return Offset;
		}

		private void CompactSprites()
		{
			var Allocations = this.SpriteAtlas.Compact(
				this.Sprites.Values.Select(a => (a.AllocationOffset, a.AllocationCount))
			);
			
			var Offsets = new Dictionary<tInt32, tInt32>();

			foreach (var Item in this.Sprites.ToArray())
			{
				var Entry = Item.Value;
				var Allocation = Allocations[Entry.AllocationOffset];
				var Delta = Allocation - Entry.AllocationOffset;
				var Opaque = Entry.Offset < 0 ? -1 : Entry.Offset + Delta;
				var Transparent = Entry.TransparentOffset < 0 ? -1 : Entry.TransparentOffset + Delta;
				
				if (Entry.Offset >= 0)
				{
					Offsets.Add(Entry.Offset, Opaque);
				}
				
				if (Entry.TransparentOffset >= 0)
				{
					Offsets.Add(Entry.TransparentOffset, Transparent);
				}
				
				this.Sprites[Item.Key] = Entry with
				{
					Offset = Opaque,
					TransparentOffset = Transparent,
					AllocationOffset = Allocation,
				};
			}

			this.RemapCommands(Offsets, true);
			this.Statistics.SpriteCompactions++;
		}

		private void CompactShadows()
		{
			var Offsets = this.ShadowAtlas.Compact(this.Shadows.Values.Select(a => (a.Offset, a.Size.X * a.Size.Y)));
			
			foreach (var Item in this.Shadows.ToArray())
			{
				this.Shadows[Item.Key] = Item.Value with { Offset = Offsets[Item.Value.Offset] };
			}
			
			this.RemapCommands(Offsets, false);
			this.Statistics.ShadowCompactions++;
		}

		private void RemapCommands(Dictionary<tInt32, tInt32> aOffsets, tBool aSprites)
		{
			foreach (var Commands in new[] { this.Commands, this.ShadowCommands })
			{
				for (var I = 0; I < Commands.Count; I += 16)
				{
					if (aSprites)
					{
						if (Commands[I + 4] >= 0)
						{
							Commands[I + 4] = aOffsets[Commands[I + 4]];
						}
						
						if (Commands[I + 13] >= 0)
						{
							Commands[I + 13] = aOffsets[Commands[I + 13]];
						}
					}
					else if (Commands[I + 9] > 0 && Commands[I + 10] > 0)
					{
						Commands[I + 8] = aOffsets[Commands[I + 8]];
					}
				}
			}
		}

		private tSpriteLayout Layout(tAsset aAsset, tInt32 aRotation, tObjectView? aView = null, (tV3 Min, tV3 Max)? aBounds = null, tBool aSmoothing = true)
		{
			var Bounds = aBounds ?? aAsset.Bounds(aRotation);
			var Span = Bounds.Max - Bounds.Min;
			var D = Span + V3(1 - Span.X % 2, 1 - Span.Y % 2, 1 - Span.Z % 2);
			var Center = Bounds.Min + D / 2;
			if (aSmoothing && SmoothingExpands(aAsset.SmoothMode)) { D += V3(2); }
			return new(GetSpriteSize(D, (aView?.Local ?? this.Camera).M), Center, D);
		}

		private tSpriteEntry Sprite(tAsset aAsset, tInt32 aRotation, tSpriteLayout aLayout, tV2 aClip, tV2 aSize, tBool aSmoothing, tObjectView? aView)
		{
			var SceneCamera = this.Camera;
			
			try
			{
				this.Camera = aView?.Local ?? SceneCamera;
				this.Camera.PixelStep = 1;
				this.Camera.PixelSamples = 1;
				this.SetPatterns(this.Camera);
				return this.LocalSprite(aAsset, aRotation, aLayout, aClip, aSize, aSmoothing, aView);
			}
			finally { this.Camera = SceneCamera; this.SetPatterns(SceneCamera); }
		}

		private tSpriteEntry LocalSprite(
			tAsset aAsset,
			tInt32 aRotation,
			tSpriteLayout aLayout,
			tV2 aClip,
			tV2 aSize,
			tBool aSmoothing,
			tObjectView? aView
		)
		{
			var Smoothing = aAsset.Smoothing && aSmoothing;
			var Mode = Smoothing ? aAsset.SmoothMode : tSmoothingMode.Off;
			
			var Key = (
				aAsset.Id,
				aRotation,
				this.Camera.M,
				this.Camera.NormalPattern,
				this.Camera.DeepPattern,
				aClip,
				aSize,
				Mode,
				aView
			);
			
			if (this.Sprites.TryGetValue(Key, out var Found))
			{
				if (Found.Used != this.Generation)
				{
					this.Statistics.FrameSpritePixels += Found.AllocationCount;
				}
				
				Found.Used = this.Generation;
				return Found;
			}
			
			using var Timing = new tProfileScope(ref this.SpriteBuildTicks);
			using var Scope = this.GL.Enter();
			var Size = aSize;
			var Opaque = (aAsset.Materials & 1) != 0;
			var Transparent = (aAsset.Materials & 2) != 0;
			var Pixels = checked(Size.X * Size.Y);
			var Count = Pixels * ((Opaque ? 1 : 0) + (Transparent ? 1 : 0));
			var Allocation = this.AllocateSprite(Count);
			
			var Entry = new tSpriteEntry(
				Opaque ? Allocation : -1,
				Size,
				aLayout.Center,
				aLayout.Dimensions,
				Transparent ? Allocation + (Opaque ? Pixels : 0) : -1,
				Allocation,
				Count
			)
			{
				Used = this.Generation,
			};

			if (Smoothing)
			{
				this.BuildSmoothed(aAsset, aRotation, aLayout, aClip, Entry);
				this.ResolveObjectView(Entry, aLayout.Size, aClip, aView);
				this.Sprites.Add(Key, Entry);
				this.Statistics.FrameSpritePixels += Count;
				this.Statistics.SpriteBuilds += 1;
				return Entry;
			}

			this.GL.Bind(0, aAsset.Buffer);
			this.GL.Bind(1, this.PatternBuffer);
			this.GL.Bind(2, this.SpriteAtlas.Buffer);
			this.GL.Bind(7, this.ShadowAtlas.Buffer);

			for (var Pass = 0; Pass < 2; Pass += 1)
			{
				var Base = Pass == 0 ? Entry.Offset : Entry.TransparentOffset;
				
				if (Base < 0)
				{
					continue;
				}
				
				var Init = this.Use("Init");
				this.V(Init, "spriteSize", Size);
				this.V(Init, "shadowSize", V2());
				this.GL.Set(Init, "atlasBase", Base);
				this.GL.Dispatch(Size.X, Size.Y);
				var Program = this.Use("Raster");
				this.SetCamera(Program);
				this.V(Program, "blockSize", aAsset.Size);
				this.GL.Set(Program, "voxelSparse", aAsset.BrickCount >= 0 ? 1 : 0);
				this.V(Program, "cropCenter", Entry.Center);
				this.V(Program, "spriteSize", Size);
				this.V(Program, "spriteFullSize", aLayout.Size);
				this.V(Program, "spriteClip", aClip);
				
				this.V(
					Program,
					"patternSize",
					V2(this.Camera.NormalPattern.GetLength(0), this.Camera.NormalPattern.GetLength(1))
				);
				
				this.GL.Set(Program, "atlasBase", Base);
				this.GL.Set(Program, "rotation", aRotation);
				this.GL.Set(Program, "materialPass", Pass);
				this.GL.Set(Program, "phase", 0);
				this.DispatchSourceVoxels(aAsset, aAsset.Size);
				this.GL.Set(Program, "phase", 1);
				this.DispatchSourceVoxels(aAsset, aAsset.Size);
				this.GL.Set(Program, "phase", 2);
				this.GL.Dispatch(Size.X, Size.Y);
			}

			this.ResolveObjectView(Entry, aLayout.Size, aClip, aView);
			this.Sprites.Add(Key, Entry);
			this.Statistics.FrameSpritePixels += Count;
			this.Statistics.SpriteBuilds += 1;
			return Entry;
		}

		private tShadowEntry Shadow(tAsset aAsset, tInt32 aRotation, tSpriteLayout aLayout, tV3 aWorld, tObjectView? aView)
		{
			var Axis = GetMainAxis(this.Light).Axis;
			var Divisor = Math.Max(1, this.Light.Abs().Max());
			
			var Coordinate =
			Axis == tAxis.X ? aWorld.X
			: Axis == tAxis.Y ? aWorld.Y
			: aWorld.Z;
			
			var Phase = ((Coordinate % Divisor) + Divisor) % Divisor;
			var Key = (aAsset.Id, aRotation, this.Light, Phase, aView);
			
			if (this.Shadows.TryGetValue(Key, out var Found))
			{
				Found.Used = this.Generation;
				return Found;
			}
			
			using var Timing = new tProfileScope(ref this.ShadowBuildTicks);
			using var Scope = this.GL.Enter();
			var Size = aView?.ShadowSize(aLayout.Dimensions, this.Light) ?? GetShadowSize(aLayout.Dimensions, this.Light);
			var Entry = new tShadowEntry(this.AllocateShadow(Size.X * Size.Y), Size) { Used = this.Generation };
			this.GL.Bind(0, aAsset.Buffer);
			this.GL.Bind(7, this.ShadowAtlas.Buffer);
			this.GL.Bind(2, this.SpriteAtlas.Buffer);
			var Init = this.Use("Init");
			this.V(Init, "spriteSize", V2());
			this.V(Init, "shadowSize", Size);
			this.GL.Set(Init, "shadowBase", Entry.Offset);
			this.GL.Dispatch(Size.X, Size.Y);
			var Program = this.Use("Shadow");
			this.SetCamera(Program);
			this.SetObjectView(Program, aView);
			this.V(Program, "blockSize", aAsset.Size);
			this.GL.Set(Program, "voxelSparse", aAsset.BrickCount >= 0 ? 1 : 0);
			this.V(Program, "shadowVoxelMin", aAsset.Min);
			this.V(Program, "shadowVoxelSize", aAsset.Max - aAsset.Min);
			this.V(Program, "cropCenter", aLayout.Center);
			this.V(Program, "shadowSize", Size);
			this.V(Program, "light", this.Light);
			this.V(Program, "baseWorld", aWorld);
			this.GL.Set(Program, "shadowBase", Entry.Offset);
			this.GL.Set(Program, "rotation", aRotation);
			this.DispatchSourceVoxels(aAsset, aAsset.Max - aAsset.Min);
			this.Shadows.Add(Key, Entry);
			this.Statistics.ShadowBuilds += 1;
			return Entry;
		}

		// Asset preloading may occur during drag/drop, after the last frame.
		// Release its source pins without invalidating its viewport/picking data.
		public void BeginAssetLoad()
		{
			this.Generation++;
		}

		public void Begin(
			tCamera aCamera,
			tV3 aLight,
			tV2 aSize,
			tV2 aShadowSize,
			tV2 aShadowOffset,
			tV3 aShadowOrigin = default,
			tShadowMode aShadowMode = tShadowMode.Hard,
			tLightColors? aLightColors = null
		)
		{
			this.Camera = aCamera;
			this.Light = aLight;
			this.LightColors = aLightColors ?? tLightColors.Default;
			this.Size = aSize;
			this.ShadowSize = aShadowSize;
			this.ShadowOffset = aShadowOffset;
			this.ShadowOrigin = aShadowOrigin;
			this.ShadowMode = aShadowMode;
			this.Generation += 1;
			this.Commands.Clear();
			this.ShadowCommands.Clear();
			this.InstanceCount = 0;
			this.Statistics.FrameSpritePixels = 0;
			this.Statistics.FrameSpriteThreads = this.Statistics.FrameShadowThreads = 0;
			this.Statistics.VisibleInstances = 0;
			this.PickGeneration = -1;
			
			this.SetPatterns(aCamera);
		}

		private void SetPatterns(tCamera aCamera)
		{
			if (
				this.PatternCamera.M.Equals(aCamera.M)
				&& ReferenceEquals(this.PatternCamera.NormalPattern, aCamera.NormalPattern)
				&& ReferenceEquals(this.PatternCamera.DeepPattern, aCamera.DeepPattern)
			)
			{
				return;
			}
			
			using var Scope = this.GL.Enter();
			var W = aCamera.NormalPattern.GetLength(0);
			var H = aCamera.NormalPattern.GetLength(1);
			var Pattern = new tInt32[W * H * 4];
			
			var Normals = new[]
			{
				V3(),
				V3(127, 0, 0),
				V3(0, 127, 0),
				V3(90, 90, 0),
				V3(0, 0, 127),
				V3(90, 0, 90),
				V3(0, 90, 90),
				V3(73),
			};
			
			var Turns = (aCamera.M.X.X, aCamera.M.X.Y) switch
			{
				(<= 0, > 0) => 1,
				(< 0, <= 0) => 2,
				(>= 0, < 0) => 3,
				_ => 0,
			};
			
			for (var N = 0; N < Normals.Length; N += 1)
			{
				for (var T = 0; T < Turns; T += 1)
				{
					Normals[N] = V3(Normals[N].Y, -Normals[N].X, Normals[N].Z);
				}
			}
			
			for (var X = 0; X < W; X += 1)
			{
				for (var Y = 0; Y < H; Y += 1)
				{
					var I = (X * H + Y) * 4;
					var Axis = (tInt32)aCamera.NormalPattern[X, Y];
					Pattern[I] = Axis;
					Pattern[I + 1] = aCamera.DeepPattern[X, Y];
					Pattern[I + 2] = Normals[Axis].X;
					Pattern[I + 3] = Normals[Axis].Y;
				}
			}
			
			this.GL.Upload(this.PatternBuffer, Pattern);
			this.Statistics.CommandUploadBytes += Pattern.Length * 4;
			this.PatternCamera = aCamera;
		}

		// aOrigin is the voxel cube's minimum corner, in frame-relative world units.
		// aRotation: yaw in bits 0/1, local X/Y reflections in bits 2/3, face tilt in bits 4..6.
		public void Queue(
			tAsset aAsset,
			tInt32 aRotation,
			tV3 aOrigin,
			tInt32 aInstance,
			tCustomColors? aColors = null,
			tBool aVisible = true,
			tBool aCastShadow = true,
			tBool aSmoothing = true,
			tObjectView? aView = null,
			(tV3 Min, tV3 Max)? aBounds = null
		)
		{
			if (aAsset.Empty)
			{
				return;
			}
			
			aAsset.Used = this.Generation;
			var Layout = this.Layout(aAsset, aRotation, aView, aBounds, aSmoothing);
			var World = aOrigin + Layout.Center;
			var Screen = World * this.Camera.M;
			var Projection = SpritePlacement(this.Size, Layout.Size, Screen, this.Camera);
			var Visible = aVisible && Projection.Visible;
			
			var HasShadow =
			aCastShadow
			&& (aAsset.Materials & 1) != 0
			&& this.ShadowMode != tShadowMode.Off
			&& this.ShadowSize.X > 0
			&& this.ShadowSize.Y > 0
			&& this.Light.Abs().Max() != 0;
			
			if (!Visible && !HasShadow)
			{
				return;
			}
			
			var Colors = aColors ?? aAsset.Colors;
			
			var Sprite = Visible
			? this.Sprite(aAsset, aRotation, Layout, Projection.Clip, Projection.Size, aSmoothing, aView)
			: null;
			
			var Shadow = HasShadow
			? this.Shadow(aAsset, aRotation, Layout, World + this.ShadowOrigin, aView)
			: new tShadowEntry(0, V2());
			
			var Offset = Projection.Origin;
			
			(Visible ? this.Commands : this.ShadowCommands).AddRange(
				new[]
				{
					World.X,
					World.Y,
					World.Z,
					aInstance,
					Sprite?.Offset ?? -1,
					Sprite?.Size.X ?? 0,
					Sprite?.Size.Y ?? 0,
					Offset.X,
					Shadow.Offset,
					Shadow.Size.X,
					Shadow.Size.Y,
					Offset.Y,
					Colors.First.Value | (Colors.Second.Value << 8),
					Sprite?.TransparentOffset ?? -1,
					aAsset.Materials,
					0,
				}
			);
			
			if (Visible)
			{
				this.Statistics.VisibleInstances++;
			}
			
			this.InstanceCount += 1;
		}

		private sealed record tBatchPlan(tInt32[] Commands, tV2 Size, tInt32 Step, tInt32 Samples, tInt32 SpriteCount, tBool Shadows, tInt32 OpaqueCount, tInt32 TransparentCount, tInt32 ShadowCount, tInt32 TransparentOffset, tInt32 ShadowOffset, tInt32 OpaqueGroups, tInt32 TransparentGroups, tInt32 ShadowGroups);
		private tBatchPlan? CachedBatchPlan;

		private readonly record struct tBatch(tInt32 Offset, tInt32 Count, tInt32 Width, tInt32 Height);

		private tBatch[] Batches(tInt32[] aCommands, tInt32 aCount, tInt32 aKind, List<tInt32> aIndices)
		{
			var Groups = new Dictionary<(tInt32 Width, tInt32 Height), List<tInt32>>();
			static tInt32 Bucket(tInt32 Size) { var Result = 8; while (Result < Size) { Result *= 2; } return Result; }
			
			for (var I = 0; I < aCount; I++)
			{
				var At = I * 16;
				var Shadow = aKind == 2;
				if (!Shadow && (aCommands[At + 14] & (aKind == 0 ? 1 : 2)) == 0) { continue; }
				var Size = V2(aCommands[At + 9], aCommands[At + 10]);
				
				if (!Shadow)
				{
					var Target = SpriteTargetBounds(this.Size, V2(aCommands[At + 7], aCommands[At + 11]), V2(aCommands[At + 5], aCommands[At + 6]), this.Camera);
					Size = Target.Max - Target.Min;
				}
				
				var (Width, Height) = Size;
				if (Width <= 0 || Height <= 0) { continue; }
				var Key = (Bucket(Width), Bucket(Height));
				if (!Groups.TryGetValue(Key, out var Group)) { Groups.Add(Key, Group = new()); }
				Group.Add(I);
			}
			
			var Result = new List<tBatch>();
			
			foreach (var (Size, Items) in Groups)
			{
				Result.Add(new(aIndices.Count, Items.Count, Size.Width, Size.Height));
				aIndices.AddRange(Items);
			}
			
			return Result.ToArray();
		}

		// Four control words per size bucket: exclusive workgroup end, index-list
		// address and tile dimensions. Instance records remain in draw order.
		private static tInt32 BatchTable(tBatch[] aBatches, List<tInt32> aData, tInt32 aIndexBase)
		{
			var Groups = 0;
			
			foreach (var Batch in aBatches)
			{
				Groups = checked(Groups + Batch.Width / 8 * (Batch.Height / 8) * Batch.Count);
				aData.AddRange(new[] { Groups, aIndexBase + Batch.Offset, Batch.Width / 8, Batch.Height / 8 });
			}
			
			return Groups;
		}

		private tBatchPlan PrepareBatches(tInt32[] aCommands, tInt32 aSpriteCount)
		{
			if (this.CachedBatchPlan is { } Found && Found.Size == this.Size && Found.Step == this.Camera.Step && Found.Samples == this.Camera.Samples && Found.SpriteCount == aSpriteCount && Found.Shadows == (this.ShadowSize.X > 0 && this.ShadowSize.Y > 0) && aCommands.AsSpan().SequenceEqual(Found.Commands)) { return Found; }
			var Indices = new List<tInt32>();
			var OpaqueBatches = this.Batches(aCommands, aSpriteCount, 0, Indices);
			var TransparentBatches = this.Batches(aCommands, aSpriteCount, 1, Indices);
			var ShadowBatches = this.Batches(aCommands, this.ShadowSize.X > 0 && this.ShadowSize.Y > 0 ? this.InstanceCount : 0, 2, Indices);
			var TransparentOffset = OpaqueBatches.Length * 4;
			var ShadowOffset = TransparentOffset + TransparentBatches.Length * 4;
			var IndexBase = ShadowOffset + ShadowBatches.Length * 4;
			var BatchData = new List<tInt32>(IndexBase + Indices.Count);
			var OpaqueGroups = BatchTable(OpaqueBatches, BatchData, IndexBase);
			var TransparentGroups = BatchTable(TransparentBatches, BatchData, IndexBase);
			var ShadowGroups = BatchTable(ShadowBatches, BatchData, IndexBase);
			BatchData.AddRange(Indices);
			
			this.GL.Allocate(this.BatchIndexBuffer, Math.Max(4, BatchData.Count * 4));
			if (BatchData.Count > 0) { this.GL.Update(this.BatchIndexBuffer, BatchData.ToArray()); this.Statistics.CommandUploadBytes += BatchData.Count * 4; }
			
			return this.CachedBatchPlan = new(aCommands, this.Size, this.Camera.Step, this.Camera.Samples, aSpriteCount, this.ShadowSize.X > 0 && this.ShadowSize.Y > 0, OpaqueBatches.Length, TransparentBatches.Length, ShadowBatches.Length, TransparentOffset, ShadowOffset, OpaqueGroups, TransparentGroups, ShadowGroups);
		}

		private void DispatchBatches(tNat32 aProgram, tInt32 aPhase, tInt32 aOffset, tInt32 aCount, tInt32 aGroups)
		{
			if (aGroups == 0) { return; }
			this.GL.Set(aProgram, "phase", aPhase);
			this.GL.Set(aProgram, "batchTableOffset", aOffset);
			this.GL.Set(aProgram, "batchCount", aCount);
			this.GL.Set(aProgram, "batchGroupCount", aGroups);
			this.GL.Dispatch(Math.Min(65535, aGroups) * 8, ((aGroups - 1) / 65535 + 1) * 8);
			this.Statistics.BatchDispatches++;
			var Threads = (tInt64)aGroups * 64;
			
			if (aPhase == 2) { this.Statistics.FrameShadowThreads += Threads; }
			else { this.Statistics.FrameSpriteThreads += Threads; }
		}

		public void Render(
			tNat32 aTexture,
			tDebugRenderMode aMode,
			tBool aScene,
			tV3 aCenter,
			tInt32 aGridZ,
			tBool aGround,
			IReadOnlyList<(tV3 Min, tV3 Max)>? aSelections = null,
			tV2? aCursor = null,
			tInt32 aBackground = -1,
			(tV3 Size, tV3 Start, tV3 End, tInt32 Axis, tInt32 Keys)? aTool = null,
			tInt32 aGridStep = 27,
			mPointLighting.tFrame? aLighting = null,
			tInt32 aDepthOutlineThreshold = 0,
			tInt32 aDepthOutlineRadius256 = 256,
			tInt32 aSelectedInstance = -1,
			tV3? aGridColor = null
		)
		{
			IntPtr Fence;

			using (var Scope = this.GL.Enter())
			{
				this.ProfileTimestamp(1);
				var Resolve2x = aScene && this.Camera.Samples == 2;
				var OutputSize = Resolve2x ? this.Size / 2 : this.Size;
				
				if (aTexture == 0)
				{
					if (this.OwnedTexture == 0 || this.OwnedSize != OutputSize)
					{
						this.GL.FreeTexture(this.OwnedTexture);
						this.OwnedTexture = this.GL.NewTexture(OutputSize.X, OutputSize.Y);
						this.OwnedSize = OutputSize;
					}
					
					aTexture = this.OwnedTexture;
				}
				
				if (Resolve2x && this.SampleTextureSize != this.Size)
				{
					this.GL.FreeTexture(this.SampleTexture);
					this.SampleTexture = this.GL.NewTexture(this.Size.X, this.Size.Y);
					this.SampleTextureSize = this.Size;
				}
				
				this.LastTexture = Resolve2x ? this.SampleTexture : aTexture;
				this.LastOutputSize = this.Size;
				this.LastReferenceTool = aTool != null && (aCursor ?? V2(-1)).IsInRange(V2(), this.Size - V2(1));
				this.GL.Allocate(this.FrameBuffer, checked(this.Size.X * this.Size.Y * 16));
				this.GL.Allocate(this.WinnerBuffer, checked(this.Size.X * this.Size.Y * 4));
				this.GL.Allocate(this.ShadowBuffer, checked(this.ShadowSize.X * this.ShadowSize.Y * 4));
				var SpriteCount = this.Commands.Count / 16;
				var Commands = this.Commands.Concat(this.ShadowCommands).ToArray();
				this.GL.Allocate(this.InstanceBuffer, Math.Max(64, Commands.Length * 4));
				
				if (Commands.Length > 0)
				{
					this.GL.Update(this.InstanceBuffer, Commands);
					this.Statistics.CommandUploadBytes += Commands.Length * 4;
				}
				
				this.GL.Bind(2, this.SpriteAtlas.Buffer);
				this.GL.Bind(3, this.FrameBuffer);
				this.GL.Bind(4, this.ShadowBuffer);
				this.GL.Bind(5, this.WinnerBuffer);
				this.GL.Bind(6, this.InstanceBuffer);
				this.GL.Bind(7, this.ShadowAtlas.Buffer);
				var Clear = this.Use("Clear");
				this.SetCamera(Clear);
				this.GL.Set(Clear, "selectedInstance", aSelectedInstance);
				var ClearSize = mV2.Max(this.Size, this.ShadowSize);
				this.GL.Dispatch(ClearSize.X, ClearSize.Y);
				var Plan = this.PrepareBatches(Commands, SpriteCount);
				// Binding 12 is scratch metadata: preview kernels bind their bounds
				// buffer explicitly; composition consumes only CPU tile/command IDs.
				this.GL.Bind(12, this.BatchIndexBuffer);
				var Batch = this.Use("Batch");
				this.SetCamera(Batch);
				this.GL.Set(Batch, "selectedInstance", aSelectedInstance);
				this.DispatchBatches(Batch, 0, 0, Plan.OpaqueCount, Plan.OpaqueGroups);
				this.DispatchBatches(Batch, 1, 0, Plan.OpaqueCount, Plan.OpaqueGroups);
				this.DispatchBatches(Batch, 2, Plan.ShadowOffset, Plan.ShadowCount, Plan.ShadowGroups);
				this.DispatchBatches(Batch, 3, Plan.TransparentOffset, Plan.TransparentCount, Plan.TransparentGroups);
				this.DispatchBatches(Batch, 4, Plan.TransparentOffset, Plan.TransparentCount, Plan.TransparentGroups);

				var Resolve = this.Use("Resolve");
				this.SetCamera(Resolve);
				this.GL.Set(Resolve, "selectedInstance", aSelectedInstance);
				this.GL.Dispatch(this.Size.X, this.Size.Y);
				this.GL.Image(this.LastTexture);
				this.ProfileTimestamp(2);
				var Shade = this.Use("Shade");
				this.SetCamera(Shade);
				this.V(Shade, "ambientColor", this.LightColors.Ambient);
				this.V(Shade, "directionalColor", this.LightColors.Directional);
				this.GL.Set(Shade, "selectedInstance", aSelectedInstance);
				
				this.SetPointLighting(
					Shade,
					aMode is tDebugRenderMode.None or tDebugRenderMode.Lightmap ? aLighting : null
				);
				
				this.GL.Set(Shade, "mode", (tInt32)aMode);
				this.GL.Set(Shade, "sceneMode", aScene ? 1 : 0);
				this.GL.Set(Shade, "showGrid", aScene ? 1 : 0);
				this.GL.Set(Shade, "showGround", aGround ? 1 : 0);
				this.GL.Set(Shade, "gridZ", aGridZ);
				this.GL.Set(Shade, "gridStep", Math.Max(1, aGridStep));
				this.GL.Set(Shade, "background", aBackground);
				this.V(Shade, "gridColor", aGridColor ?? V3(227, 233, 237));
				this.GL.Set(Shade, "depthOutlineThreshold", aDepthOutlineThreshold);
				this.GL.Set(Shade, "depthOutlineRadius256", Math.Clamp(aDepthOutlineRadius256, 256, 2048));
				this.V(Shade, "sceneCenter", aCenter);
				this.V(Shade, "cursorPosition", aCursor ?? V2(-1));
				this.GL.Dispatch(this.Size.X, this.Size.Y);
				this.ProfileTimestamp(3);

				if (
					aTool is var (ToolSize, ToolStart, ToolEnd, ToolAxis, ToolKeys)
					&& (aCursor ?? V2(-1)).IsInRange(V2(), this.Size - V2(1))
				)
				{
					this.GL.Allocate(this.ToolFrameBuffer, checked(this.Size.X * this.Size.Y * 16));
					this.GL.Bind(1, this.PatternBuffer);
					this.GL.Bind(10, this.ToolInfoBuffer);
					this.GL.Bind(11, this.ToolFrameBuffer);
					var Setup = this.Use("ToolSetup");
					this.SetCamera(Setup);
					this.V(Setup, "blockSize", ToolSize);
					this.V(Setup, "toolStart", ToolStart);
					this.V(Setup, "toolEnd", ToolEnd);
					this.V(Setup, "cursorPosition", aCursor!.Value);
					this.GL.Set(Setup, "toolAxis", ToolAxis);
					this.GL.Set(Setup, "toolKeys", ToolKeys);
					this.GL.Dispatch(1);
					var ToolClear = this.Use("ToolClear");
					this.SetCamera(ToolClear);
					this.GL.Dispatch(this.Size.X, this.Size.Y);
					var Raster = this.Use("ToolRaster");
					this.SetCamera(Raster);
					this.V(Raster, "blockSize", ToolSize);
					this.V(Raster, "sceneCenter", aCenter);
					
					this.V(
						Raster,
						"patternSize",
						V2(this.Camera.NormalPattern.GetLength(0), this.Camera.NormalPattern.GetLength(1))
					);
					
					var Width = Math.Max(135, ToolSize.X);
					this.GL.Set(Raster, "toolWidth", Width);
					
					for (var Phase = 0; Phase < 2; Phase += 1)
					{
						this.GL.Set(Raster, "phase", Phase);
						this.GL.Dispatch(Width, ToolSize.Y * ToolSize.Z);
					}
					
					var ToolResolve = this.Use("ToolResolve");
					this.SetCamera(ToolResolve);
					this.V(ToolResolve, "blockSize", ToolSize);
					this.V(ToolResolve, "sceneCenter", aCenter);
					
					this.V(
						ToolResolve,
						"patternSize",
						V2(this.Camera.NormalPattern.GetLength(0), this.Camera.NormalPattern.GetLength(1))
					);
					
					this.V(ToolResolve, "cursorPosition", aCursor!.Value);
					this.GL.Set(ToolResolve, "mode", (tInt32)aMode);
					this.GL.Barrier(0x20);
					this.GL.Dispatch(this.Size.X, this.Size.Y);
				}

				if (aSelections is { Count: > 0 })
				{
					var Selection = this.Use("Selection");
					this.SetCamera(Selection);
					
					foreach (var (Min, Max) in aSelections)
					{
						this.V(Selection, "selectedMin", Min);
						this.V(Selection, "selectedMax", Max);
						var Span = GetSpriteSize(Max - Min + V3(1), this.Camera.M);
						this.GL.Barrier(0x20);
						this.GL.Dispatch(12, Span.Max() + 2);
					}
				}
				
				if (Resolve2x)
				{
					this.GL.Barrier(0x20);
					this.GL.ReadImage(this.SampleTexture);
					this.GL.Image(aTexture);
					var Filter = this.Use("Box2x");
					this.V(Filter, "canvasSize", OutputSize);
					this.GL.Dispatch(OutputSize.X, OutputSize.Y);
				}
				
				this.GL.Barrier(0x20 | 0x8);
				this.FinishGpuProfile();
				Fence = this.GL.Fence();
				this.Statistics.Frames += 1;
			}

			this.GL.WaitShared(Fence);
		}

		public unsafe tPixel ReadPixel(tV2 aPixel)
		{
			if (!aPixel.IsInRange(V2(), this.Size - V2(1)) || this.Statistics.Frames == 0)
			{
				return new(default, tInt16.MaxValue, default, V3(), -1);
			}
			
			if (this.PickGeneration == this.Generation && this.LastPick == aPixel)
			{
				return this.PickValue;
			}
			
			using var Timing = new tProfileScope(ref this.PickTicks);
			using var Scope = this.GL.Enter();
			this.GL.Bind(2, this.SpriteAtlas.Buffer);
			this.GL.Bind(3, this.FrameBuffer);
			this.GL.Bind(5, this.WinnerBuffer);
			this.GL.Bind(6, this.InstanceBuffer);
			this.GL.Bind(8, this.PickBuffer);
			var Program = this.Use("Pick");
			this.SetCamera(Program);
			this.V(Program, "pickPosition", aPixel);
			this.GL.Set(Program, "instanceCount", this.InstanceCount);
			this.GL.Dispatch(1);
			var Value = stackalloc tInt32[8];
			this.GL.Read(this.PickBuffer, (IntPtr)Value, 32);
			this.Statistics.PickReadBytes += 32;
			
			var PickColor =
			(Value[0] & mSpriteSmoothing.cRgb) != 0
			? mSpriteSmoothing.NearestColor(mSpriteSmoothing.Decode(Value[0]), (Value[0] & (1 << 25)) != 0)
			: new tColor { Value = (tNat8)Value[0] };
			
			this.PickValue = new(
				PickColor,
				Value[1],
				((tInt8)Value[2], (tInt8)(Value[2] >> 8)),
				V3(Value[4], Value[5], Value[6]),
				Value[3]
			);
			
			this.PickGeneration = this.Generation;
			this.LastPick = aPixel;
			return this.PickValue;
		}

		// Direct atlas sampling keeps large scene previews independent of the
		// virtual scene image size; only the small UI texture is written.
		public void RenderThumbnail(tNat32 aTexture, tV2 aSize, tInt32 aBackground)
		{
			if (aTexture == 0)
			{
				throw new NotSupportedException("The thumbnail requires an OpenGL UI texture.");
			}
			
			IntPtr Fence;

			using (this.GL.Enter())
			{
				var Commands = this.Commands.ToArray();
				this.GL.Allocate(this.InstanceBuffer, Math.Max(64, Commands.Length * 4));
				
				if (Commands.Length > 0)
				{
					this.GL.Update(this.InstanceBuffer, Commands);
					this.Statistics.CommandUploadBytes += Commands.Length * 4;
				}
				
				this.GL.Bind(2, this.SpriteAtlas.Buffer);
				this.GL.Bind(6, this.InstanceBuffer);
				this.GL.Image(aTexture);
				var Program = this.Use("Thumbnail");
				this.SetCamera(Program);
				this.V(Program, "ambientColor", this.LightColors.Ambient);
				this.V(Program, "directionalColor", this.LightColors.Directional);
				this.V(Program, "previewSize", aSize);
				this.GL.Set(Program, "instanceCount", this.Commands.Count / 16);
				this.GL.Set(Program, "background", aBackground);
				this.GL.Dispatch(aSize.X, aSize.Y);
				this.GL.Barrier(0x20 | 0x8);
				Fence = this.GL.Fence();
			}

			this.GL.WaitShared(Fence);
		}

		public void StoreReferenceLayer(tInt32 aIndex, tInt32 aCount, tInt32 aAlpha, tV3? aTint = null)
		{
			if (aIndex < 0 || aIndex >= aCount || aAlpha is not (25 or 50 or 100)) { throw new ArgumentException("Invalid reference layer or alpha."); }
			using var Scope = this.GL.Enter();
			this.GL.Allocate(this.ReferenceBuffer, checked(this.Size.X * this.Size.Y * aCount * 8));
			this.GL.Bind(12, this.ReferenceBuffer);
			this.GL.Bind(3, this.FrameBuffer);
			this.GL.ReadImage(this.LastTexture);
			var Program = this.Use("ReferenceStore");
			this.SetCamera(Program);
			this.GL.Set(Program, "referenceIndex", aIndex);
			this.GL.Set(Program, "referenceAlpha", aAlpha / 25);
			this.V(Program, "referenceTint", aTint ?? V3(255));
			this.GL.Dispatch(this.Size.X, this.Size.Y);
		}

		public void CompositeReferences(tInt32 aCount, tInt32 aSelectedInstance = -1, tV2? aCursor = null)
		{
			if (aCount < 0) { throw new ArgumentOutOfRangeException(nameof(aCount)); }
			if (aCount == 0) { return; }
			IntPtr Fence;
			
			using (this.GL.Enter())
			{
				this.GL.Bind(12, this.ReferenceBuffer);
				this.GL.Bind(3, this.FrameBuffer);
				this.GL.Bind(5, this.WinnerBuffer);
				this.GL.Bind(6, this.InstanceBuffer);
				this.GL.ReadImage(this.LastTexture);
				this.GL.Image(this.LastTexture);
				var Program = this.Use("ReferenceComposite");
				if (this.LastReferenceTool) { this.GL.Bind(11, this.ToolFrameBuffer); }
				this.GL.Set(Program, "referenceTool", this.LastReferenceTool ? 1 : 0);
				this.SetCamera(Program);
				this.GL.Set(Program, "referenceCount", aCount);
				this.GL.Set(Program, "selectedInstance", aSelectedInstance);
				this.V(Program, "cursorPosition", aCursor ?? V2(-1));
				this.GL.Dispatch(this.Size.X, this.Size.Y);
				this.GL.Barrier(0x20 | 0x8);
				Fence = this.GL.Fence();
			}
			
			this.GL.WaitShared(Fence);
		}

		public void CopyPreview(tNat32 aTexture, tV2 aSize, tInt32 aBackground, tBool aFit = true, mPixelUpscale.tFilter aFilter = mPixelUpscale.tFilter.Block)
		{
			IntPtr Fence;

			using (this.GL.Enter())
			{
				this.GL.Bind(3, this.FrameBuffer);
				this.GL.Bind(12, this.PreviewBoundsBuffer);
				var Bounds = this.Use("PreviewBounds");
				this.V(Bounds, "canvasSize", this.Size);
				this.GL.Set(Bounds, "phase", 0);
				this.GL.Dispatch(1);
				this.GL.Set(Bounds, "phase", 1);
				this.GL.Dispatch(this.Size.X, this.Size.Y);
				this.GL.Barrier(0x20);
				if (!aFit) { aFilter = mPixelUpscale.tFilter.Block; }
				if (aFilter == mPixelUpscale.tFilter.Hq3x) { this.BuildHq3x(this.LastTexture, aSize, true); }
				this.GL.ReadImage(aFilter == mPixelUpscale.tFilter.Hq3x ? this.HqTexture : this.LastTexture);
				this.GL.ReadImage(this.LastTexture, 2);
				this.GL.Image(aTexture);
				var Program = this.Use("Preview");
				this.GL.Set(Program, "previewFit", aFit ? 1 : 0);
				this.GL.Set(Program, "pixelFilter", (tInt32)aFilter);
				this.V(Program, "previewSize", aSize);
				this.GL.Set(Program, "background", aBackground);
				this.GL.Dispatch(aSize.X, aSize.Y);
				this.GL.Barrier(0x20 | 0x8);
				Fence = this.GL.Fence();
			}

			this.GL.WaitShared(Fence);
		}

		public unsafe tInt32[] ReadTextureForValidation(tNat32 aTexture, tV2 aSize)
		{
			using var Scope = this.GL.Enter();
			using var Readback = this.GL.ValidationReadback();
			var Pixels = new tInt32[aSize.X * aSize.Y];
			
			fixed (tInt32* P = Pixels)
			{
				this.GL.ReadTexture(aTexture, (IntPtr)P);
			}
			
			this.Statistics.ValidationReadBytes += Pixels.LongLength * 4;
			return Pixels;
		}

		// Explicit validation/export only. The editor never calls this method.
		public unsafe (tSprite Canvas, tShadow Shadow, tInt32[] Pixels) ReadbackForValidation()
		{
			using var Scope = this.GL.Enter();
			using var Readback = this.GL.ValidationReadback();
			var Canvas = CreateSprite(this.Size);
			var Shadow = CreateShadow(this.ShadowSize, this.ShadowOffset, this.ShadowMode);
			Shadow.Origin = this.ShadowOrigin;
			var Values = new tInt32[this.Size.X * this.Size.Y * 4];
			this.GL.Read(this.FrameBuffer, Values);
			
			for (var X = 0; X < this.Size.X; X += 1)
			{
				for (var Y = 0; Y < this.Size.Y; Y += 1)
				{
					var I = (X * this.Size.Y + Y) * 4;
					
					Canvas.Color[X, Y] =
					(Values[I] & mSpriteSmoothing.cRgb) != 0
					? mSpriteSmoothing.NearestColor(
						mSpriteSmoothing.Decode(Values[I]),
						(Values[I] & (1 << 25)) != 0
					)
					: new tColor { Value = (tNat8)Values[I] };
					
					if ((Values[I] & mSpriteSmoothing.cRgb) != 0)
					{
						Canvas.Rgb[X, Y] = Values[I] & ((1 << 25) - 1);
					}
					
					Canvas.Deep[X, Y] = (tInt16)Values[I + 1];
					Canvas.Normal[X, Y] = ((tInt8)Values[I + 2], (tInt8)(Values[I + 2] >> 8));
					Canvas.PosBits[X, Y] = (tNat8)Values[I + 3];
				}
			}
			
			var Depths = new tInt32[this.ShadowSize.X * this.ShadowSize.Y];
			
			if (Depths.Length > 0)
			{
				this.GL.Read(this.ShadowBuffer, Depths);
				
				for (var X = 0; X < this.ShadowSize.X; X += 1)
				{
					for (var Y = 0; Y < this.ShadowSize.Y; Y += 1)
					{
						Shadow.Deep[X, Y] = (tInt16)Depths[X * this.ShadowSize.Y + Y];
					}
				}
			}
			
			var OutputSize = this.LastOutputSize.X > 0 ? this.LastOutputSize : this.Size;
			var Pixels = new tInt32[OutputSize.X * OutputSize.Y];
			
			fixed (tInt32* P = Pixels)
			{
				this.GL.ReadTexture(this.LastTexture, (IntPtr)P);
			}
			
			this.Statistics.ValidationReadBytes +=
			Values.LongLength * 4 + Depths.LongLength * 4 + Pixels.LongLength * 4;
			
			return (Canvas, Shadow, Pixels);
		}

		public void Dispose()
		{
			using (this.GL.Enter())
			{
				this.GL.FreeTexture(this.OwnedTexture);
				this.GL.FreeTexture(this.SampleTexture);
				this.GL.FreeTexture(this.HqTexture);
			}
			
			this.GL.Dispose();
		}
	}
}