using static mV2;
using static mVoxelRenderer;

public static partial class mGpuResidentRenderer
{
	public sealed partial class tRenderer
	{
		private readonly tInt32 SmoothingTileSize;
		private tInt32 SmoothHighBytes;
		private tInt32 SmoothLowBytes;

		private void BuildSmoothed(
			tAsset aAsset,
			tInt32 aRotation,
			tSpriteLayout aLayout,
			tV2 aClip,
			tSpriteEntry aEntry,
			tCustomColors aColors
		)
		{
			this.GL.Bind(0, aAsset.Buffer);
			this.GL.Bind(1, this.PatternBuffer);
			this.GL.Bind(7, this.ShadowAtlas.Buffer);

			// Bound temporary storage independently of viewport, source size and zoom.
			// Each tile has its own normal-filter halo; output goes directly to the atlas.
			for (var X = 0; X < aEntry.Size.X; X += this.SmoothingTileSize)
			{
				for (var Y = 0; Y < aEntry.Size.Y; Y += this.SmoothingTileSize)
				{
					var Offset = V2(X, Y);
					var Size = mV2.Min(V2(this.SmoothingTileSize), aEntry.Size - Offset);
					this.BuildSmoothedTile(aAsset, aRotation, aLayout, aClip, aEntry, aColors, Offset, Size);
				}
			}

			this.Statistics.SmoothingBuilds++;
		}

		private void BuildSmoothedTile(
			tAsset aAsset,
			tInt32 aRotation,
			tSpriteLayout aLayout,
			tV2 aClip,
			tSpriteEntry aEntry,
			tCustomColors aColors,
			tV2 aOffset,
			tV2 aSize
		)
		{
			var WorkSize = aSize + V2(2);
			var Scale = SmoothingScale(aAsset.SmoothMode);
			var HighSize = WorkSize * Scale;
			var Clip = aClip + aOffset * this.Camera.Step - V2(this.Camera.Step);
			var HighBytes = checked(HighSize.X * HighSize.Y * 16);
			var LowBytes = checked(WorkSize.X * WorkSize.Y * 16);
			
			if (HighBytes > this.SmoothHighBytes)
			{
				this.GL.Allocate(this.SmoothHighBuffer, HighBytes);
				this.SmoothHighBytes = HighBytes;
			}
			
			if (LowBytes > this.SmoothLowBytes)
			{
				this.GL.Allocate(this.SmoothLowBuffer, LowBytes);
				this.SmoothLowBytes = LowBytes;
			}
			
			this.Statistics.SmoothingScratchBytes = (tInt64)this.SmoothHighBytes + this.SmoothLowBytes;

			for (var Pass = 0; Pass < 2; Pass++)
			{
				var Base = Pass == 0 ? aEntry.Offset : aEntry.TransparentOffset;
				
				if (Base < 0)
				{
					continue;
				}
				
				this.GL.Bind(2, this.SmoothHighBuffer);
				this.GL.Bind(3, this.SmoothLowBuffer);
				var Init = this.Use("Init");
				this.GL.Set(Init, "atlasPaged", 0);
				this.V(Init, "spriteSize", HighSize);
				this.V(Init, "shadowSize", V2());
				this.GL.Set(Init, "atlasBase", 0);
				this.GL.Dispatch(HighSize.X, HighSize.Y);
				var Raster = this.Use("SmoothRaster");
				this.GL.Bind(12, this.StrictPatternBuffer);
				this.SetCamera(Raster);
				this.GL.Set(Raster, "strictPatternCount", 60);
				this.GL.Set(Raster, "strictSampleCount", 27);
				this.GL.Set(Raster, "smoothSubcellCount", Scale * Scale * Scale);
				this.GL.Set(Raster, "smoothCornerCount", 8);
				this.GL.Set(Raster, "smoothStayCount", 6);
				this.GL.Set(Raster, "smoothingMode", (tInt32)aAsset.SmoothMode);
				this.GL.Set(Raster, "smoothingScale", Scale);
				this.GL.Set(Raster, "atlasPaged", 0);
				this.V(Raster, "blockSize", aAsset.Size);
				this.V(Raster, "cropCenter", aLayout.Center);
				this.V(Raster, "smoothDimensions", aLayout.Dimensions);
				this.V(Raster, "spriteSize", HighSize);
				this.V(Raster, "spriteFullSize", aLayout.Size * Scale);
				this.V(Raster, "spriteClip", Clip * Scale);
				
				this.V(
					Raster,
					"patternSize",
					V2(this.Camera.NormalPattern.GetLength(0), this.Camera.NormalPattern.GetLength(1))
				);
				
				this.GL.Set(Raster, "rotation", aRotation);
				this.GL.Set(Raster, "materialPass", Pass);
				this.GL.Set(Raster, "phase", 0);
				this.GL.Dispatch(aLayout.Dimensions.X, aLayout.Dimensions.Y * aLayout.Dimensions.Z);
				this.GL.Set(Raster, "phase", 1);
				this.GL.Dispatch(aLayout.Dimensions.X, aLayout.Dimensions.Y * aLayout.Dimensions.Z);
				this.GL.Set(Raster, "phase", 2);
				this.GL.Dispatch(HighSize.X, HighSize.Y);
				var Reduce = this.Use("SmoothReduce");
				this.SetCamera(Reduce);
				this.GL.Set(Reduce, "smoothingScale", Scale);
				this.GL.Set(Reduce, "atlasPaged", 0);
				this.V(Reduce, "blockSize", aAsset.Size);
				this.V(Reduce, "cropCenter", aLayout.Center);
				this.V(Reduce, "smoothDimensions", aLayout.Dimensions);
				this.V(Reduce, "spriteSize", HighSize);
				this.V(Reduce, "smoothSize", WorkSize);
				this.V(Reduce, "spriteFullSize", aLayout.Size);
				this.V(Reduce, "spriteClip", Clip);
				this.GL.Set(Reduce, "rotation", aRotation);
				this.GL.Set(Reduce, "materialPass", Pass);
				this.GL.Set(Reduce, "smoothingColors", aColors.First.Value | (aColors.Second.Value << 8));
				this.GL.Dispatch(WorkSize.X, WorkSize.Y);				
				this.GL.Bind(2, this.SpriteAtlas.Buffer);
				var Blur = this.Use("SmoothBlur");
				this.SetCamera(Blur);
				this.V(Blur, "smoothSize", WorkSize);
				this.V(Blur, "spriteSize", aSize);
				this.V(Blur, "smoothOutputSize", aEntry.Size);
				this.V(Blur, "smoothOutputOffset", aOffset);
				this.GL.Set(Blur, "atlasBase", Base);
				this.GL.Dispatch(aSize.X, aSize.Y);
				this.Statistics.SmoothingDispatches += 6;
			}
		}
	}
}