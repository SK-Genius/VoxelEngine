using System;
using static mV2;
using static mPixelUpscale;

public static partial class mGpuResidentRenderer
{
	public sealed partial class tRenderer
	{
		private tNat32 HqWeightBuffer;
		private tNat32 HqTexture;
		private tV2 HqTextureSize;

		public void UpscalePixels(tNat32 aSource, tV2 aSourceSize, tNat32 aOutput, tV2 aOutputSize, tFilter aFilter)
		{
			if (aSource == 0 || aOutput == 0 || aSource == aOutput) { throw new ArgumentException("Pixel upscaling requires distinct input and output textures."); }
			if (!Applies(aFilter, aSourceSize, aOutputSize)) { throw new ArgumentException("An active pixel filter and a larger output are required."); }
			IntPtr Fence;

			using (this.GL.Enter())
			{
				if (aFilter == tFilter.Hq3x) { this.BuildHq3x(aSource, aSourceSize, false); }
				this.GL.ReadImage(aFilter == tFilter.Hq3x ? this.HqTexture : aSource);
				this.GL.Image(aOutput);
				var Program = this.Use("PixelUpscale");
				this.V(Program, "canvasSize", aFilter == tFilter.Hq3x ? aSourceSize * 3 : aSourceSize);
				this.V(Program, "previewSize", aOutputSize);
				this.GL.Set(Program, "pixelFilter", (tInt32)aFilter);
				this.GL.Dispatch(aOutputSize.X, aOutputSize.Y);
				this.GL.Barrier(0x20 | 0x8);
				Fence = this.GL.Fence();
			}

			this.GL.WaitShared(Fence);
		}

		private void BuildHq3x(tNat32 aSource, tV2 aExtent, tBool aPreview)
		{
			if (this.HqWeightBuffer == 0)
			{
				this.HqWeightBuffer = this.GL.NewBuffer();
				var Weights = Hq3xWeightCommands();
				this.GL.Upload(this.HqWeightBuffer, Weights);
				this.Statistics.CommandUploadBytes += Weights.Length * sizeof(tInt32);
			}

			var Size = aExtent * 3;
			
			if (Size.X > this.HqTextureSize.X || Size.Y > this.HqTextureSize.Y)
			{
				var Allocation = mV2.Max(this.HqTextureSize, (Size + V2(63)) / 64 * 64);
				this.GL.FreeTexture(this.HqTexture);
				this.HqTexture = this.GL.NewTexture(Allocation.X, Allocation.Y);
				this.HqTextureSize = Allocation;
			}

			var Program = this.Use("Hq3x");
			this.GL.Bind(8, this.HqWeightBuffer);
			this.GL.ReadImage(aSource);
			this.GL.Image(this.HqTexture);
			this.V(Program, "canvasSize", aExtent);
			this.V(Program, "previewSize", aExtent);
			this.GL.Set(Program, "previewFit", 1);
			this.GL.Set(Program, "filterPreview", aPreview ? 1 : 0);
			this.GL.Set(Program, "pixelFilter", (tInt32)tFilter.Hq3x);
			this.GL.Dispatch(aExtent.X, aExtent.Y);
			this.GL.Barrier(0x20);
		}
	}
}