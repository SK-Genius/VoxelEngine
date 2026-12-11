using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using static mV2;
using static mV3;
using static mVoxelRenderer;

internal static partial class mVoxelThumbnails
{
	internal sealed partial class tCache
	{
		private mVoxelDisplaySettings.tOptions Options = new(Path.Combine(AppContext.BaseDirectory, "Patterns4_6x9.txt"), mVoxelZoom.tZoomMode.Pixel, tShadowMode.Off);
		private tBool EnvironmentDirty;
		private tBool ConfiguredFrame => Options.ShadowMode != tShadowMode.Off || Options.ZoomMode == mVoxelZoom.tZoomMode.Voxel || Options.DepthOutlines;
		private mPixelUpscale.tFilter PixelFilter => Options.ZoomMode == mVoxelZoom.tZoomMode.Pixel ? Options.PixelFilter : mPixelUpscale.tFilter.Block;
		private tInt32[] HqPreviewBuffer = [];

		private void FitPixels(tInt32[] aSource, tV2 aSize, tV2 aLo, tV2 aHi, tInt32[] aPixels, tBool aFit = true)
		{
			var Span = aHi - aLo + V2(1);
			var Scale = aFit ? MathF.Min((cSize - 16f) / Span.X, (cSize - 16f) / Span.Y) : 1;
			var Draw = mV2.Max(V2(1), V2((tInt32)(Span.X * Scale), (tInt32)(Span.Y * Scale)));
			var Size = V2(cSize);
			var Offset = (Size - Draw) / 2;
			mPixelUpscale.Draw(aSource, aSize, aLo, Span, aPixels, Size, Offset, Draw, PixelFilter, true, ref HqPreviewBuffer);
		}
		internal void Configure(mVoxelDisplaySettings.tOptions aOptions)
		{
			if (Options == aOptions) { return; }
			Options = aOptions;
			EnvironmentDirty = true;
			Current?.Dispose();
			Current = null;
			CurrentVoxels = null;
			
			foreach (var Image in Files.Values)
			{
				Image.Generation++;
				Image.Loading = Image.Checking = false;
				Image.Dirty = true;
			}
		}

		private tRenderEnv PreviewEnvironment()
		{
			if (Environment == null || EnvironmentDirty)
			{
				var Env = Environment ?? CreateEnv();
				Env.SpriteBuffer.Clear();
				Env.ShadowBuffer.Clear();
				
				if (!tText.Equals(Env.PatternFileWatcher.File.FullName, Options.Pattern, StringComparison.OrdinalIgnoreCase))
				{
					Env._LoadPatterns(new(Options.Pattern));
					Env.PatternFileWatcher.SetFile(new(Options.Pattern));
					Env.PatternFileWatcher.HasUpdated = false;
				}
				
				Env._SetScale(1)._Update();
				mVoxelView.Apply(ref Env);
				Env.SmoothingEnabled = Options.Smoothing;
				Environment = Env;
				EnvironmentDirty = false;
			}
			
			return Environment.Value;
		}

		internal tImage CreateVariant(IntPtr aRenderer, tColor[,,] aVoxels, tInt32 aOrientation, tSmoothingMode? aMode)
		{
			// These materials belong to the library's private snapshot, so the
			// renderer can reuse the same original voxel source for every variant.
			var Colors = CustomColors(aVoxels);
			var Mode = Colors.SmoothMode;
			
			try
			{
				Colors.SmoothMode = aMode ?? Mode;
				return this.CreateConfigured(aRenderer, aVoxels, 0, aOrientation);
			}
			finally { Colors.SmoothMode = Mode; }
		}

		private tImage CreateConfigured(IntPtr aRenderer, tColor[,,] aVoxels, tInt64 aRevision, tInt32 aOrientation = 0)
		{
			var Empty = !aVoxels.Cast<tColor>().Any(a => !a.IsEmpty());
			var Data = new mVoxelEnvironment.tEnvironment { Assets = ["current"] };
			
			if (!Empty)
			{
				var Instance = new mVoxelEnvironment.tInstance { AssetIndex = 0 };
				mVoxelGroups.SetOrientation(Instance, aOrientation);
				Data.Instances.Add(Instance);
			}
			
			var Linked = new mVoxelSceneEditor.tLinked { Asset = new("current", "Preview", [], "", aVoxels.GetLength(0)), Voxels = aVoxels, Modified = aRevision };
			
			var Bounds = Empty ? (Min: V3(), Max: V3())
			: Native != null ? Native.GetAsset(aVoxels, aRevision).Bounds(aOrientation)
			: mVoxelSceneEditor.AssetBounds(Linked, aOrientation);
			
			var Image = CreateLitScene(aRenderer, Data, new() { [0] = Linked }, PreviewEnvironment(), Bounds.Min, Bounds.Max);
			Image.Empty = Empty;
			return Image;
		}
	}
}