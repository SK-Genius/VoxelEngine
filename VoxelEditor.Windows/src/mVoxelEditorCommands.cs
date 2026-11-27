using System.Linq;
using ImGUI;
using static mVoxelEditor;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class mVoxelEditorCommands
{
	internal static tBool IsVoxelItem(tWindowState aState) =>
	aState.Scene == null && (aState.File.Path == null || mVoxelSprite.IsFile(aState.File.Path));
	
	internal static void ToggleSmoothing(tWindowState aState)
	{
		var Current = CustomColors(aState.Editor.TargetBlock).SmoothMode;
		SetSmoothing(aState, (tSmoothingMode)(((tInt32)Current + 1) % 6));
	}

	internal static void SetSmoothing(tWindowState aState, tSmoothingMode aMode)
	{
		if (!IsVoxelItem(aState) || CustomColors(aState.Editor.TargetBlock).SmoothMode == aMode)
		{
			return;
		}
		
		mVoxelEditorFiles.CancelInteraction(aState);
		mVoxelHistory.Begin(aState);
		var Options = CustomColors(aState.Editor.TargetBlock);
		Options.SmoothMode = aMode;
		aState.Editor.RenderEnv.SpriteBuffer.Clear();
		aState.Editor.RenderEnv.SpriteClips.Clear();
		mVoxelHistory.Commit(aState);
		mVoxelDocuments.Capture(aState);
	}

	internal static tBool CanScale3Smooth(tWindowState aState) =>
	IsVoxelItem(aState) && aState.Editor.TargetBlock.GetSize().Max() <= mVoxelSprite.cMaxEdge / 3;

	internal static void Scale3Smooth(tWindowState aState)
	{
		if (!CanScale3Smooth(aState))
		{
			return;
		}
		
		mVoxelEditorFiles.CancelInteraction(aState);
		mVoxelHistory.Begin(aState);
		mVoxelSelection.Release(aState);
		var Scaled = aState.Editor.TargetBlock.Scale3Smooth();
		var Padded = mVoxelSprite.Create(mVoxelSprite.CubeEdge(Scaled.GetLength(0)));
		var Offset = (Padded.GetLength(0) - Scaled.GetLength(0)) / 2;
		
		for (var X = 0; X < Scaled.GetLength(0); X++)
		for (var Y = 0; Y < Scaled.GetLength(1); Y++)
		for (var Z = 0; Z < Scaled.GetLength(2); Z++) { Padded[X + Offset, Y + Offset, Z + Offset] = Scaled[X, Y, Z]; }
		
		ShareCustomColors(Scaled, Padded);
		aState.Editor.TargetBlock = Padded;
		aState.Selection.Model = null;
		aState.Editor.RenderEnv.SpriteBuffer.Clear();
		aState.Editor.RenderEnv.SpriteClips.Clear();
		aState.Editor.RenderEnv.ShadowBuffer.Clear();
		mVoxelHistory.Commit(aState);
		mVoxelNavigation.Frame(aState, true);
		mVoxelDocuments.Capture(aState);
	}

	internal static tBool IsTextField(tUIId? aFocus) =>
	aFocus?.Value.StartsWith("layer-value-", System.StringComparison.Ordinal) == true ||
	aFocus?.Value.StartsWith("selection-value-", System.StringComparison.Ordinal) == true || aFocus == new tUIId("selection-brush-radius") ||
	new[]
	{
		"dock-filter",
		"reference-x",
		"reference-y",
		"reference-z",
		"scene-x",
		"scene-y",
		"scene-z",
		"scene-floor-number",
		"scene-base-height",
		"light-brightness",
		"file-name",
		"file-filter",
		"file-tags",
		"file-edge",
		"library-scene-filter",
		"library-item-filter",
		"library-edge",
		"settings-folder",
		"settings-edge",
	}.Any(a => aFocus == new tUIId(a));

	internal static void Tool(tWindowState aState, tEditMode aMode)
	{
		mVoxelEditorFiles.CancelInteraction(aState, false);
		
		if (aMode != tEditMode.Pick)
		{
			aState.LastVoxelTool = aMode;
		}
		
		aState.Editor.EditMode = aMode;
		aState.MouseTools.Mode = mVoxelMouseTools.tMode.Edit;
		aState.Selection.Tool = mVoxelSelection.tTool.None;
		aState.QuadView.Layers.Choose = false;
	}

	internal static void Sample(tWindowState aState)
	{
		var P = aState.Editor.Pick(aState.Editor.MousePos) + mV3.V3(aState.Editor.TargetBlock.GetLength(0) / 2);
		var N = aState.Editor.TargetBlock.GetLength(0);

		if (P.X >= 0 && P.Y >= 0 && P.Z >= 0 && P.X < N && P.Y < N && P.Z < N)
		{
			var C = mVoxelSelection.HasSelection(aState) && !aState.Selection.Model!.Selected[P.X, P.Y, P.Z].IsEmpty()
			? aState.Selection.Model.Selected[P.X, P.Y, P.Z] : aState.Editor.TargetBlock[P.X, P.Y, P.Z];
			
			var Pixel = aState.Editor.RenderEnv.GetPixel(aState.Editor.Canvas, aState.Editor.MousePos);
			
			if (!C.IsEmpty() && Pixel.Depth != tInt16.MaxValue && !Pixel.Color.IsEmpty())
			{
				aState.Editor.SelectedColor = C;
			}
		}

		Tool(aState, aState.LastVoxelTool);
	}
}