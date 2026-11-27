using ImGUI.SDL3;
using static mV2;
using static mVoxelEditorWin;

internal static class CanvasInput
{
	// The viewport is the fixed clip rectangle; the rounded texture can extend
	// a fraction of a display pixel beyond it and remains centred inside it.
	internal static (tReal32 X, tReal32 Y) At(mUIContext.tUIContext aContext, tWindowState aState, tV2 aPixel)
	{
		var R = aContext.State.ElementRectsPrev[new(mVoxelQuadView.Enabled(aState) ? "voxel-view-" + aState.QuadView.Active : "viewport")];
		var Size = aState.Editor.Canvas.Size;
		var Zoom = aState.DisplayZoom;

		return (
			R.Pos.X + (R.Size.X - Size.X * Zoom) / 2 + (aPixel.X + .5f) * Zoom,
			R.Pos.Y + (R.Size.Y - Size.Y * Zoom) / 2 + (Size.Y - 1 - aPixel.Y + .5f) * Zoom
		);
	}
}