using System;
using System.Linq;
using static mVoxelEditor;

public static class mVoxelZoom
{
	public enum tZoomMode
	{
		Pixel,
		Voxel,
	}

	private static readonly (tInt32 Pixel, tInt32 Voxel)[] cLevels =
	[
		(1, 1),
		(2, 1),
		(1, 3),
		(4, 1),
		(2, 3),
		(1, 9),
		(4, 3),
		(2, 9),
		(1, 27),
		(4, 9),
	];

	public static tInt32 Factor(tEditorState aEditor) => aEditor.Zoom * aEditor.RenderEnv.PatternScale;

	private static tInt32 Index(tInt32 aFactor) =>
	Enumerable.Range(0, cLevels.Length).MinBy(a => Math.Abs(cLevels[a].Pixel * cLevels[a].Voxel - aFactor));

	private static void SetLevel(ref tEditorState aEditor, tInt32 aIndex)
	{
		var Level = cLevels[aIndex];
		var Voxel = aEditor.ZoomMode == tZoomMode.Voxel;
		aEditor.Zoom = Voxel ? 1 : Level.Pixel * Level.Voxel;
		var Scale = Voxel ? Level.Pixel * Level.Voxel : 1;
		
		if (aEditor.RenderEnv.PatternScale != Scale)
		{
			aEditor.RenderEnv._SetScale(Scale)._Update();
		}
	}

	public static void Step(ref tEditorState aEditor, tInt32 aCount) =>
	SetLevel(ref aEditor, Math.Clamp(Index(Factor(aEditor)) + aCount, 0, cLevels.Length - 1));
}