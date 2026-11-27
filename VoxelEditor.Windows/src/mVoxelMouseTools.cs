using System;
using ImGUI;
using ImGUI.SDL3;
using static mVoxelEditorWin;
using static mVoxelIcons;

internal static class mVoxelMouseTools
{
	internal enum tMode { Edit, Pan, Orbit, Zoom, Light, Move, Rotate, Place }
	internal sealed class tState
	{
		internal tMode Mode;
		internal tReal32 HeightWheelRemainder;
		internal tBool Ellipse;
		internal tBool Square;
	}

	internal static void Select(tWindowState S, tMode Mode)
	{
		mVoxelPointer.Cancel(S);
		mVoxelEditorFiles.CancelInteraction(S, false);
		S.MouseTools.Mode = Mode;
		S.MouseTools.HeightWheelRemainder = 0;
		if (S.Scene is { } Scene) { Scene.PlaceMode = Mode == tMode.Place; }
	}

	internal static tText Name(tWindowState S) => S.MouseTools.Mode switch
	{
		tMode.Pan => S.Scene == null ? "Pan view" : "Navigate",
		tMode.Orbit => "Orbit view",
		tMode.Zoom => "Zoom",
		tMode.Light => "Light direction",
		tMode.Move => "Move objects",
		tMode.Rotate => "Rotate objects",
		tMode.Place => "Place object",
		_ => S.Scene != null ? "Select objects" : mVoxelSelection.IsSelecting(S) ? "Selection: " + S.Selection.Tool : mVoxelLayers.State(S).Choose && mVoxelLayers.State(S).Enabled ? "Choose planes" : mVoxelTools.Name(S.Editor.EditMode),
	};

	internal static tIcon Icon(tWindowState S) => S.MouseTools.Mode switch
	{
		tMode.Pan => tIcon.Hand,
		tMode.Orbit => tIcon.Orbit,
		tMode.Zoom => tIcon.ZoomIn,
		tMode.Light => tIcon.Light,
		tMode.Move => tIcon.Move,
		tMode.Rotate => tIcon.Rotate,
		tMode.Place => tIcon.Build,
		_ => EditIcon(S),
	};

	private static tIcon EditIcon(tWindowState S)
	{
		if (S.Scene != null) { return tIcon.Select; }
		if (mVoxelSelection.IsSelecting(S)) { return S.Selection.Tool switch { mVoxelSelection.tTool.Move => tIcon.Move, mVoxelSelection.tTool.Scale => tIcon.Scale3, mVoxelSelection.tTool.Shear => tIcon.Tilt, _ => tIcon.Select }; }
		var Planes = mVoxelLayers.State(S);
		if (!Planes.Enabled) { return mVoxelTools.Icon(S.Editor.EditMode); }
		if (Planes.Choose) { return tIcon.Layers; }
		if (S.Editor.EditMode is mVoxelEditor.tEditMode.Erase or mVoxelEditor.tEditMode.Pick) { return mVoxelTools.Icon(S.Editor.EditMode); }
		return Planes.Shape switch { mVoxelPlaneEditing.tShape.Brush => tIcon.Paint, mVoxelPlaneEditing.tShape.Line => tIcon.Line, mVoxelPlaneEditing.tShape.Rectangle => tIcon.Rectangle, mVoxelPlaneEditing.tShape.Ellipse => tIcon.Ellipse, _ => tIcon.Fill };
	}

	private static tText EditHint(tWindowState S)
	{
		if (S.Scene != null) { return "Click to select; double-click to open"; }
		if (mVoxelSelection.IsSelecting(S)) { return "Drag in an axis view to " + (S.Selection.Tool is mVoxelSelection.tTool.Select or mVoxelSelection.tTool.Deselect ? "draw the selection" : "transform the selection"); }
		if (mVoxelLayers.State(S).Enabled) { return mVoxelLayers.State(S).Choose ? "Click an axis view to choose edit planes" : "Drag in an axis view to draw"; }
		return S.Editor.EditMode == mVoxelEditor.tEditMode.Pick ? "Click a voxel to sample its color" : "Click or drag to edit voxels";
	}

	private static tText RotationHint(tWindowState S) =>
	mVoxelGroups.IsGroup(S.File.Path) ? "Drag left/right to turn, up/down to tilt by 90 deg"
	: $"Drag to turn/tilt by 90 deg; Shift: {90f / S.Editor.RenderEnv.Matrixes.GetLength(0):0.##} deg around Z for one object";

	private const tText MoveHint = "Drag: XY | Wheel: Z | Shift: substep | Alt: 1 voxel";

	internal static tText Hint(tWindowState S)
	{
		var Action = S.MouseTools.Mode switch
		{
			tMode.Pan => "Drag to move the view",
			tMode.Orbit => mVoxelQuadView.Fixed(S) ? "Choose the Free view to orbit" : "Drag to orbit the view",
			tMode.Zoom => "Drag up to zoom in, down to zoom out",
			tMode.Light => "Drag to change the light direction",
			tMode.Move => MoveHint,
			tMode.Rotate => RotationHint(S),
			tMode.Place => S.Scene?.AssetId.Length > 0 ? "Click the scene to place the chosen item" : "Choose an item in the side panel first",
			_ => EditHint(S),
		};
		
		var Wheel = S.MouseTools.Mode == tMode.Move ? "" : " | Wheel: zoom";
		return Name(S) + " | " + Action + Wheel + (S.Scene == null ? " | Esc: cancel" : " | Ctrl+click: toggle | Esc: deselect");
	}

	internal static void DrawScene(mRef.tRef<tUIPanel> Row, tWindowState S)
	{
		foreach (
			var (Mode, Icon, Label, Hint) in new[]
			{
				(tMode.Edit, tIcon.Select, "Select objects", "Click: select | Ctrl+click: add/remove | Esc: deselect all | Double-click: open"),
				(tMode.Move, tIcon.Move, "Move objects", MoveHint),
				(tMode.Rotate, tIcon.Rotate, "Rotate objects", RotationHint(S)),
				(tMode.Place, tIcon.Build, "Place object", "Click to place the chosen item | Ctrl+click: add/remove selection"),
			}
		)
		{
			if (mVoxelChrome.Button(Row, S, "mouse-tool-" + Mode, Icon, Label, Hint, S.MouseTools.Mode == Mode)) { Select(S, Mode); }
		}
		
		Row.AddText(Name(S));
	}

	internal static void DrawNavigation(mRef.tRef<tUIPanel> Row, tWindowState S)
	{
		Row.AddText("View");
		
		foreach (
			var (Mode, Icon, Label, Hint) in new[]
			{
				(tMode.Pan, tIcon.Hand, S.Scene == null ? "Pan view" : "Navigate", "Drag to pan | Wheel: zoom at the pointer"),
				(tMode.Orbit, tIcon.Orbit, "Orbit view", "Drag with the left mouse button to orbit the free view"),
				(tMode.Zoom, tIcon.ZoomIn, "Zoom", "Drag up / down to zoom; the wheel also zooms"),
				(tMode.Light, tIcon.Light, "Light direction", "Drag with the left mouse button to adjust the light"),
			}
		)
		{
			if (Mode == tMode.Zoom && S.Scene != null) { continue; }
			if (mVoxelChrome.Button(Row, S, "mouse-tool-" + Mode, Icon, Label, Hint, S.MouseTools.Mode == Mode, aHeight: 28)) { Select(S, Mode); }
		}
		
		if (mVoxelChrome.Button(Row, S, "mouse-fit", tIcon.Fit, "Fit view", "Fit the model or selection into the view | F", aHeight: 28)) { mVoxelNavigation.Frame(S); }
	}

	internal static void DrawBrush(mRef.tRef<tUIPanel> P, tWindowState S)
	{
		if (S.Scene != null || mVoxelLayers.State(S).Enabled || mVoxelSelection.IsSelecting(S)) { return; }
		P.AddText("Shape");
		
		P.AddListH(
			A => A with { MinSpacing = 6 },
			Row =>
			{
				if (mVoxelChrome.Button(Row, S, "brush-rectangle", tIcon.Rectangle, "Rectangle", "Draw a rectangular area", !S.MouseTools.Ellipse)) { mVoxelPointer.Cancel(S); S.MouseTools.Mode = tMode.Edit; S.MouseTools.Ellipse = false; }
				if (mVoxelChrome.Button(Row, S, "brush-ellipse", tIcon.Ellipse, "Ellipse", "Draw an elliptical area", S.MouseTools.Ellipse)) { mVoxelPointer.Cancel(S); S.MouseTools.Mode = tMode.Edit; S.MouseTools.Ellipse = true; }
				if (mVoxelChrome.Button(Row, S, "brush-square", tIcon.Square, "Equal sides", "Constrain the brush to a square / circle", S.MouseTools.Square, aCaption: "1:1")) { mVoxelPointer.Cancel(S); S.MouseTools.Mode = tMode.Edit; S.MouseTools.Square = !S.MouseTools.Square; }
			}
		);
	}

}