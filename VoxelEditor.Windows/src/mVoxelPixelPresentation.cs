using System;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mVoxelEditorWin;
using static mPixelUpscale;

internal static class mVoxelPixelPresentation
{
	internal sealed class tSurface : IDisposable
	{
		internal IntPtr Texture;
		internal tV2 Size;
		internal tBool Active;
		internal tBool Gpu;
		internal tInt32[] Pixels = [];
		internal tInt32[] HqBuffer = [];
		internal IntPtr Visible(IntPtr aSource) => this.Active ? this.Texture : aSource;

		public void Dispose()
		{
			if (this.Texture != IntPtr.Zero) { SDL.DestroyTexture(this.Texture); }
			this.Texture = IntPtr.Zero;
			this.Pixels = this.HqBuffer = [];
			this.Active = false;
		}
	}

	internal static tNat32 TextureHandle(IntPtr aTexture) =>
	(tNat32)SDL.GetNumberProperty(SDL.GetTextureProperties(aTexture), SDL.Props.TextureOpenGLTextureNumber, 0);

	internal static unsafe void Filter(tWindowState aState, mUIContext.tUIContext aContext, tInt32 aView)
	{
		var Surface = aState.FilteredViews[aView];
		var Filter = mVoxelDisplaySettings.Active(aState).PixelFilter;
		var Scale = aState.DisplayZoom * aContext.Scale;
		var Canvas = aState.Editor.Canvas.Size;
		var Size = V2(Math.Max(1, (tInt32)MathF.Round(Canvas.X * Scale)), Math.Max(1, (tInt32)MathF.Round(Canvas.Y * Scale)));
		var SourceSize = aState.TextureSize;
		Surface.Active = false;

		if (aState.Editor.ZoomMode != mVoxelZoom.tZoomMode.Pixel || mVoxelLayers.Active(aState) || !Applies(Filter, SourceSize, Size)) { return; }
		var Renderer = aState.Editor.RenderEnv.Renderer as mGpuResidentRenderer.tRenderer;
		var Gpu = Renderer != null;

		if (Surface.Texture == IntPtr.Zero || Surface.Size != Size || Surface.Gpu != Gpu)
		{
			if (Surface.Texture != IntPtr.Zero) { SDL.DestroyTexture(Surface.Texture); }
			Surface.Texture = SDL.CreateTexture(aContext.Renderer, SDL.PixelFormat.ARGB8888, Gpu ? SDL.TextureAccess.Static : SDL.TextureAccess.Streaming, Size.X, Size.Y);
			if (Surface.Texture == IntPtr.Zero) { throw new InvalidOperationException(SDL.GetError()); }
			SDL.SetTextureScaleMode(Surface.Texture, SDL.ScaleMode.Nearest);
			Surface.Size = Size;
			Surface.Gpu = Gpu;
		}

		if (Renderer != null)
		{
			SDL.FlushRenderer(aContext.Renderer);
			Renderer.UpscalePixels(TextureHandle(aState.Texture), SourceSize, TextureHandle(Surface.Texture), Size, Filter);
		}
		else
		{
			var Source = aState.Editor.RenderEnv.Camera.Samples == 2 ? aState.PresentationPixels : aState.Pixels;
			var Count = checked(Size.X * Size.Y);
			if (Surface.Pixels.Length != Count) { Surface.Pixels = new tInt32[Count]; }
			mPixelUpscale.Draw(Source, SourceSize, V2(), SourceSize, Surface.Pixels, Size, V2(), Size, Filter, false, ref Surface.HqBuffer);

			fixed (tInt32* Pixels = Surface.Pixels)
			{
				if (!SDL.UpdateTexture(Surface.Texture, IntPtr.Zero, (IntPtr)Pixels, Size.X * sizeof(tInt32))) { throw new InvalidOperationException(SDL.GetError()); }
			}
		}

		Surface.Active = true;
	}
}