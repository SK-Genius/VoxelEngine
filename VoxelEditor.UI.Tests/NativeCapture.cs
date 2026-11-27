using static mVoxelEditorWin;

// Opt-in inspection for assertions only. The application does not perform these
// full readbacks; dedicated resident tests verify its transfer counters separately.
internal static class NativeCapture
{
	internal static void Read(tWindowState aState)
	{
		if (
			aState.WorkspaceTab != mVoxelWorkspace.tTab.Document
			|| aState.Editor.RenderEnv.Renderer is not mGpuResidentRenderer.tRenderer Native
			|| Native.Statistics.Frames == 0
		)
		{
			return;
		}
		
		var Frame = Native.ReadbackForValidation();
		aState.Editor.Canvas = Frame.Canvas;
		aState.Editor.Shadow = Frame.Shadow;
		aState.Pixels = Frame.Pixels;
	}
}