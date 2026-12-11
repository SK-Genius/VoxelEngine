using System;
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

	internal static tInt32 UpscaleEdge(tWindowState aState, tSmoothingMode aMode, tInt32 aBlockyFactor = 2)
	{
		if (!IsVoxelItem(aState) || !Enum.IsDefined(aMode)) { return 0; }
		var Size = aState.Editor.TargetBlock.GetSize();
		if (aMode == tSmoothingMode.Off && (aBlockyFactor < 2 || aBlockyFactor > mVoxelSprite.cMaxEdge / Size.X)) { return 0; }
		var Edge = aMode == tSmoothingMode.Off ? Size.X * aBlockyFactor : mVoxelSmoothing.ScaledSize(Size, aMode).X;
		return Edge > mVoxelSprite.cMaxEdge ? 0 : mVoxelSprite.CubeEdge(Math.Max(2, Edge));
	}

	internal static void Upscale(tWindowState aState, tSmoothingMode aMode, tInt32 aBlockyFactor = 2)
	{
		var Edge = UpscaleEdge(aState, aMode, aBlockyFactor);
		
		if (Edge == 0)
		{
			return;
		}

		ScaleDocument(aState, Edge, Source => aMode == tSmoothingMode.Off ? Source.ScaleBlocky(aBlockyFactor) : Source.ScaleSmooth(aMode));
	}

	internal static tInt32 DownscaleEdge(tWindowState aState, tInt32 aFactor)
	{
		var Edge = aState.Editor.TargetBlock.GetLength(0);
		
		if (!IsVoxelItem(aState) || Edge < 2 || aFactor < 2)
		{
			return 0;
		}

		return mVoxelSprite.CubeEdge(mVoxelDownscale.DownscaledLength(Edge, aFactor));
	}

	internal static void Downscale(tWindowState aState, tInt32 aFactor, mVoxelDownscale.tMode aMode)
	{
		var Edge = DownscaleEdge(aState, aFactor);
		
		if (Edge == 0 || !Enum.IsDefined(aMode))
		{
			return;
		}

		ScaleDocument(aState, Edge, Source => Source.Downscale(aFactor, aMode));
	}

	private static void ScaleDocument(tWindowState aState, tInt32 aEdge, Func<tColor[,,], tColor[,,]> aScale)
	{
		mVoxelEditorFiles.CancelInteraction(aState);

		var Animation = aState.Animation;
		var Active = Animation?.Index ?? 0;
		var ScaledFrames = new tColor[Animation?.Clip.Frames.Count ?? 1][,,];
		
		for (var I = 0; I < ScaledFrames.Length; I++)
		{
			var Source = I == Active ? mVoxelSelection.Merged(aState) : Animation!.Clip.Frames[I].Voxels;
			ScaledFrames[I] = Pad(aScale(Source), aEdge);
		}

		mVoxelHistory.Begin(aState);
		
		if (Animation != null)
		{
			for (var I = 0; I < ScaledFrames.Length; I++) { Animation.Clip.Frames[I].Voxels = ScaledFrames[I]; }
			Animation.GhostStamp = -1;
		}

		aState.Editor.TargetBlock = ScaledFrames[Active];
		aState.Selection.Model = null;
		aState.Selection.Masks.Clear();
		aState.Editor.RenderEnv.SpriteBuffer.Clear();
		aState.Editor.RenderEnv.SpriteClips.Clear();
		aState.Editor.RenderEnv.ShadowBuffer.Clear();
		mVoxelHistory.Commit(aState);
		mVoxelNavigation.Frame(aState, true);
		mVoxelDocuments.Capture(aState);
	}

	private static tColor[,,] Pad(tColor[,,] aScaled, tInt32 aEdge)
	{
		var Size = aScaled.GetLength(0);
		if (Size == aEdge) { return aScaled; }
		var Padded = mVoxelSprite.Create(aEdge);
		var Offset = (aEdge - Size) / 2;
		
		for (var X = 0; X < Size; X++)
		for (var Y = 0; Y < Size; Y++)
		for (var Z = 0; Z < Size; Z++) { Padded[X + Offset, Y + Offset, Z + Offset] = aScaled[X, Y, Z]; }
		
		ShareCustomColors(aScaled, Padded);
		return Padded;
	}

	internal static tBool IsTextField(tUIId? aFocus) =>
	aFocus?.Value.StartsWith("shape-value-", System.StringComparison.Ordinal) == true ||
	aFocus?.Value.StartsWith("mesh-value-", System.StringComparison.Ordinal) == true || aFocus == new tUIId("mesh-import-path") ||
	aFocus?.Value.StartsWith("layer-value-", System.StringComparison.Ordinal) == true ||
	aFocus == new tUIId("selection-brush-radius") ||
	new[]
	{
		"dock-filter",
		"model-blocky-factor",
		"paint-brush-size",
		"animation-fps",
		"animation-reference",
		"reference-x",
		"reference-y",
		"reference-z",
		"scene-x",
		"scene-y",
		"scene-z",
		"scene-floor-number",
		"scene-base-height",
		"light-brightness",
		"lighting-hex",
		"viewport-hex",
		"file-name",
		"file-filter",
		"file-tags",
		"file-edge",
		"library-edit-name",
		"library-new-tag",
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

	internal static void Sample(tWindowState aState, tBool aRestoreTool = true)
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

		if (aRestoreTool) { Tool(aState, aState.LastVoxelTool); }
	}
}