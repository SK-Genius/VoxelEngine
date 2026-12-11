using System;
using System.Collections.Generic;
using System.Linq;
using static mVoxelEditorWin;
using static mVoxelIcons;

// Stable tool identities are shared by tiles, shortcuts and persistence.
internal static class mVoxelToolCatalog
{
	internal enum tContext { Voxel, Scene, Mesh }
	internal enum tTool { Build, Paint, Erase, Pick, Selection, Pan = 6, Orbit, Zoom, Light, SelectObjects, Move, Rotate, Place, TransformMesh, TransformSelection }
	internal sealed record tDefinition(tTool Tool, tText Id, tIcon Icon, tText Name);
	
	private static readonly tDefinition[] Definitions =
	[
		new(tTool.Build, "edit-mode-Build", tIcon.Build, "Place voxels"),
		new(tTool.Paint, "edit-mode-Paint", tIcon.Paint, "Paint"),
		new(tTool.Erase, "edit-mode-Erase", tIcon.Erase, "Erase"),
		new(tTool.Pick, "edit-mode-Pick", tIcon.Pipette, "Eyedropper"),
		new(tTool.Selection, "voxel-selection", tIcon.Select, "Selection"),
		new(tTool.TransformSelection, "selection-tool-transform", tIcon.TransformSelection, "Transform selection"),
		new(tTool.SelectObjects, "mouse-tool-Edit", tIcon.SelectObject, "Select objects"),
		new(tTool.Move, "mouse-tool-Move", tIcon.Move, "Move objects"),
		new(tTool.Rotate, "mouse-tool-Rotate", tIcon.Rotate, "Rotate objects"),
		new(tTool.Place, "mouse-tool-Place", tIcon.PlaceObject, "Place object"),
		new(tTool.TransformMesh, "mesh-tool-transform", tIcon.TransformMesh, "Transform mesh"),
		new(tTool.Pan, "mouse-tool-Pan", tIcon.Hand, "Pan view"),
		new(tTool.Orbit, "mouse-tool-Orbit", tIcon.Orbit, "Orbit view"),
		new(tTool.Zoom, "mouse-tool-Zoom", tIcon.ZoomIn, "Zoom"),
		new(tTool.Light, "mouse-tool-Light", tIcon.Light, "Light direction"),
	];

	internal static tDefinition Get(tTool Tool) => Definitions.Single(D => D.Tool == Tool);
	internal static IEnumerable<tDefinition> Available(tWindowState S) => Definitions.Where(D => Available(S, D.Tool));
	internal static tContext Context(tWindowState S) => S.MeshImport != null ? tContext.Mesh : S.Scene != null ? tContext.Scene : tContext.Voxel;
	internal static tBool Available(tWindowState S, tTool Tool) => Available(Context(S), Tool);
	internal static tBool Available(tContext Context, tTool Tool) => Tool switch
	{
		tTool.Build or tTool.Paint or tTool.Erase or tTool.Pick or tTool.Selection or tTool.TransformSelection => Context == tContext.Voxel,
		tTool.SelectObjects or tTool.Move or tTool.Rotate or tTool.Place => Context == tContext.Scene,
		tTool.TransformMesh => Context == tContext.Mesh,
		tTool.Zoom => Context != tContext.Scene,
		tTool.Pan or tTool.Orbit or tTool.Light => true,
		_ => false,
	};

	internal static tBool Enabled(tWindowState S, tTool Tool) => Available(S, Tool) && (Tool != tTool.TransformSelection || mVoxelSelection.HasSelection(S));

	internal static tTool Current(tWindowState S) => S.MouseTools.Mode switch
	{
		mVoxelMouseTools.tMode.Pan => tTool.Pan,
		mVoxelMouseTools.tMode.Orbit => tTool.Orbit,
		mVoxelMouseTools.tMode.Zoom => tTool.Zoom,
		mVoxelMouseTools.tMode.Light => tTool.Light,
		mVoxelMouseTools.tMode.Move => tTool.Move,
		mVoxelMouseTools.tMode.Rotate => tTool.Rotate,
		mVoxelMouseTools.tMode.Place => tTool.Place,
		_ => S.MeshImport != null ? tTool.TransformMesh : S.Scene != null ? tTool.SelectObjects : S.Selection.Tool == mVoxelSelection.tTool.Transform ? tTool.TransformSelection : S.Selection.Tool != mVoxelSelection.tTool.None && mVoxelEditorCommands.IsVoxelItem(S) ? tTool.Selection : Enum.Parse<tTool>(S.Editor.EditMode.ToString()),
	};

	internal static void Select(tWindowState S, tTool Tool)
	{
		if (!Enabled(S, Tool)) { return; }
		mVoxelProcedural.Apply(S);
		if (S.Procedural.Draft != null) { return; }
		
		switch (Tool)
		{
			case tTool.Build or tTool.Paint or tTool.Erase or tTool.Pick:
			mVoxelEditorCommands.Tool(S, Enum.Parse<mVoxelEditor.tEditMode>(Tool.ToString()));
			break;
			case tTool.TransformSelection:
			mVoxelSelection.Tool(S, mVoxelSelection.tTool.Transform);
			break;
			case tTool.Selection:
			mVoxelSelection.Tool(S, mVoxelSelection.tTool.Select);
			break;
			default:
			var Mode = Tool is tTool.SelectObjects or tTool.TransformMesh ? mVoxelMouseTools.tMode.Edit : Enum.Parse<mVoxelMouseTools.tMode>(Tool.ToString());
			mVoxelMouseTools.Select(S, Mode);
			break;
		}
	}
}