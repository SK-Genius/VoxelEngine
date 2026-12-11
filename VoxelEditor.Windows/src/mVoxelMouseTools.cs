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
		internal tNat8 SelectedButton = 1;
		internal mVoxelMouseBindings.tBinding? ObservedBinding;
		internal readonly mVoxelMouseBindings.tBinding?[] Bindings = new mVoxelMouseBindings.tBinding?[3];
		internal tReal32 HeightWheelRemainder;
		internal tBool Ellipse;
		internal tBool Square;
		internal tBool PaintShape;
		internal tBool RoundPaint = true;
		internal tInt32 PaintDiameter = 1;
		internal tText PaintDiameterText = "1";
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
		tMode.Pan => S.Scene == null ? mVoxelToolCatalog.Get(mVoxelToolCatalog.tTool.Pan).Name : "Navigate",
		tMode.Orbit => "Orbit view",
		tMode.Zoom => "Zoom",
		tMode.Light => "Light direction",
		tMode.Move => "Move objects",
		tMode.Rotate => "Rotate objects",
		tMode.Place => "Place object",
		_ => S.MeshImport != null ? "Transform mesh" : S.Scene != null ? "Select objects" : mVoxelSelection.IsSelecting(S) ? "Selection: " + S.Selection.Tool : mVoxelLayers.State(S).Choose && mVoxelLayers.State(S).Enabled ? "Choose planes" : mVoxelTools.Name(S.Editor.EditMode),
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
		if (S.MeshImport != null) { return S.MeshImport.Drag?.Rotate == true || mVoxelMeshGizmo.Hit(S).Rotate ? tIcon.Rotate : tIcon.Scale3; }
		if (S.Scene != null) { return tIcon.Select; }
		
		if (mVoxelSelection.IsSelecting(S))
		{
			if (S.Selection.Tool == mVoxelSelection.tTool.Transform)
			{
				return mVoxelSelection.HitTransform(S).Kind switch
				{
					mVoxelSelection.tHandleKind.Move => tIcon.Move,
					mVoxelSelection.tHandleKind.Rotate => tIcon.Rotate,
					mVoxelSelection.tHandleKind.Shear => tIcon.Tilt,
					mVoxelSelection.tHandleKind.Pivot => tIcon.Pipette,
					_ => tIcon.Scale3,
				};
			}
			
			return S.Selection.Tool switch { mVoxelSelection.tTool.Move => tIcon.Move, mVoxelSelection.tTool.Scale => tIcon.Scale3, mVoxelSelection.tTool.Shear => tIcon.Tilt, _ => tIcon.Select };
		}
		
		var Planes = mVoxelLayers.State(S);
		if (!Planes.Enabled) { return mVoxelTools.Icon(S.Editor.EditMode); }
		if (Planes.Choose) { return tIcon.Layers; }
		if (S.Editor.EditMode is mVoxelEditor.tEditMode.Erase or mVoxelEditor.tEditMode.Pick) { return mVoxelTools.Icon(S.Editor.EditMode); }
		return Planes.Shape switch { mVoxelPlaneEditing.tShape.Brush => tIcon.Paint, mVoxelPlaneEditing.tShape.Line => tIcon.Line, mVoxelPlaneEditing.tShape.Rectangle => tIcon.Rectangle, mVoxelPlaneEditing.tShape.Ellipse => tIcon.Ellipse, _ => tIcon.Fill };
	}

	private static tText EditHint(tWindowState S)
	{
		if (S.MeshImport != null) { return "Corners/edges: scale | Outside corners: rotate | Inside: move | Shift: ratio / 15 deg"; }
		if (S.Scene != null) { return "Click to select; double-click to open"; }
		if (S.Selection.Tool == mVoxelSelection.tTool.Transform) { return mVoxelSelection.TransformHint(S); }
		if (mVoxelSelection.IsSelecting(S)) { return "Drag in an axis view to " + (S.Selection.Tool is mVoxelSelection.tTool.Select or mVoxelSelection.tTool.Deselect ? "draw the selection" : "transform the selection"); }
		if (mVoxelLayers.State(S).Enabled) { return mVoxelLayers.State(S).Choose ? "Click an axis view to choose edit planes" : "Drag in an axis view to draw"; }
		if (mVoxelSurfacePaint.Active(S)) { return "Hold the left mouse button to paint the visible surface"; }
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

	internal static void DrawBrush(mRef.tRef<tUIPanel> P, tWindowState S)
	{
		if (S.Scene != null || mVoxelSelection.IsSelecting(S)) { return; }
		
		if (S.Editor.EditMode == mVoxelEditor.tEditMode.Paint)
		{
			DrawPaint(P, S);
			
			if (!S.MouseTools.PaintShape || S.QuadView.Layers.Enabled)
			{
				return;
			}
		}
		else if (S.QuadView.Layers.Enabled)
		{
			return;
		}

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

	private static void DrawPaint(mRef.tRef<tUIPanel> aRow, tWindowState aState)
	{
		var Tools = aState.MouseTools;
		var Layers = aState.QuadView.Layers;
		
		if (mVoxelChrome.Button(aRow, aState, "paint-surface", tIcon.PaintFace, "Paint visible surface", "Hold to paint the visible surface", mVoxelSurfacePaint.Active(aState)))
		{
			Select(aState, tMode.Edit);
			Tools.PaintShape = false;
			mVoxelLayers.SetMode(aState, false);
		}

		if (Layers.Enabled)
		{
			return;
		}

		if (mVoxelChrome.Button(aRow, aState, "paint-shape", tIcon.PaintPlane, "Paint shape on plane", "Drag out a shape on one voxel plane", Tools.PaintShape && Tools.Mode == tMode.Edit))
		{
			Select(aState, tMode.Edit);
			Tools.PaintShape = true;
		}

		if (Tools.PaintShape)
		{
			return;
		}

		if (mVoxelChrome.Button(aRow, aState, "paint-round", tIcon.Ellipse, "Round brush", "Round surface brush", Tools.RoundPaint))
		{
			Select(aState, tMode.Edit);
			Tools.RoundPaint = true;
		}

		if (mVoxelChrome.Button(aRow, aState, "paint-square", tIcon.Square, "Square brush", "Square surface brush", !Tools.RoundPaint))
		{
			Select(aState, tMode.Edit);
			Tools.RoundPaint = false;
		}

		var SizeId = new tUIId("paint-brush-size");
		aState.Chrome.Hints[SizeId] = $"Brush diameter in screen pixels (1 to {mVoxelSurfacePaint.cMaxDiameter})";
		
		aRow.AddTextInput(
			SizeId,
			ref Tools.PaintDiameterText,
			"Size (px)",
			Style => Style with
			{
				Length = 92,
				FieldHeight = 26,
				TextStyle = Panel => Style.TextStyle(Panel).Resolve(Panel) with { Height = 18 },
			}
		);
		
		var Valid = tInt32.TryParse(Tools.PaintDiameterText, out var Size) && Size is >= 1 and <= mVoxelSurfacePaint.cMaxDiameter;
		
		if (Valid)
		{
			Tools.PaintDiameter = Size;
		}

		if (!Valid)
		{
			aRow.AddText($"1-{mVoxelSurfacePaint.cMaxDiameter} px", Style => Style with { Height = 18 });
		}
	}

}