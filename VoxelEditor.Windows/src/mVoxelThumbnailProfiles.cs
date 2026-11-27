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
				Environment = Env;
				EnvironmentDirty = false;
			}
			
			return Environment.Value;
		}

		private tImage CreateConfigured(IntPtr aRenderer, tColor[,,] aVoxels, tInt64 aRevision)
		{
			var Empty = !aVoxels.Cast<tColor>().Any(a => !a.IsEmpty());
			var Data = new mVoxelEnvironment.tEnvironment { Assets = ["current"] };
			if (!Empty) { Data.Instances.Add(new() { AssetIndex = 0 }); }
			var Linked = new mVoxelSceneEditor.tLinked { Asset = new("current", "Preview", [], "", aVoxels.GetLength(0)), Voxels = aVoxels, Modified = aRevision };
			
			var Bounds = Empty ? (Min: V3(), Max: V3())
			: Native != null ? Native.GetAsset(aVoxels, aRevision).Bounds(0)
			: mVoxelSceneEditor.AssetBounds(Linked, 0);
			
			var Image = CreateLitScene(aRenderer, Data, new() { [0] = Linked }, PreviewEnvironment(), Bounds.Min, Bounds.Max);
			Image.Empty = Empty;
			return Image;
		}
	}
}