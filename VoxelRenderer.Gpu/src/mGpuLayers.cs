using System;
using static mV2;
using static mV3;
using static mVoxelRenderer;

public static partial class mGpuResidentRenderer
{
	public sealed partial class tRenderer
	{
		private tV2 LastOutputSize;
		// Full-resolution presentation keeps the 2x2 mask fixed in screen pixels,
		// while the normal frame/picking grid keeps its existing camera mapping.
		public void RenderLayers(tNat32 aTexture, tAsset aOriginal, tAsset? aSelected, tV2 aOutput, tV2 aView, tV2 aOrigin, tReal32 aZoom, tV3 aCenter, tInt32 aAxis, tInt32 aCoordinate, tCustomColors aColors, tInt32 aBackground = -1)
		{
			IntPtr Fence;
			
			using (this.GL.Enter())
			{
				this.LastTexture = aTexture;
				this.LastOutputSize = aOutput;
				this.LastReferenceTool = false;
				this.GL.Allocate(this.FrameBuffer, checked(this.Size.X * this.Size.Y * 16));
				this.GL.Allocate(this.WinnerBuffer, checked(this.Size.X * this.Size.Y * 4));
				this.GL.Bind(0, aOriginal.Buffer);
				this.GL.Bind(13, (aSelected ?? aOriginal).Buffer);
				this.GL.Bind(3, this.FrameBuffer);
				this.GL.Bind(5, this.WinnerBuffer);
				this.GL.Image(aTexture);
				var Program = this.Use("Layers");
				this.SetCamera(Program);
				this.V(Program, "blockSize", aOriginal.Size);
				this.GL.Set(Program, "voxelSparse", aOriginal.BrickCount >= 0 ? 1 : 0);
				this.GL.Set(Program, "layerSelectionSparse", aSelected is { BrickCount: >= 0 } ? 1 : 0);
				this.V(Program, "layerCenter", aCenter);
				this.V(Program, "layerOrigin", aOrigin);
				this.V(Program, "layerOutput", aOutput);
				this.V(Program, "layerView", aView);
				this.GL.Set(Program, "layerZoomBits", BitConverter.SingleToInt32Bits(aZoom));
				this.GL.Set(Program, "layerAxis", aAxis);
				this.GL.Set(Program, "layerBackground", aBackground);
				this.GL.Set(Program, "layerCoordinate", aCoordinate);
				this.GL.Set(Program, "layerSelected", aSelected == null ? 0 : 1);
				this.GL.Set(Program, "layerColors", aColors.First.Value | (aColors.Second.Value << 8));
				this.GL.Dispatch(Math.Max(this.Size.X, aOutput.X), Math.Max(this.Size.Y, aOutput.Y));
				this.Statistics.BatchDispatches++;
				this.Statistics.Frames++;
				this.GL.Barrier(0x20 | 0x8);
				Fence = this.GL.Fence();
			}
			
			this.GL.WaitShared(Fence);
		}
	}
}