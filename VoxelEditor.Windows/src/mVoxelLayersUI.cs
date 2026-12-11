using System;
using System.Collections.Immutable;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mV3;
using static mVoxelEditorWin;
using static mVoxelPlaneEditing;

internal static partial class mVoxelLayers
{
	internal static void DrawMode(mRef.tRef<tUIPanel> P, tWindowState S)
	{
		if (S.MeshImport != null || !mVoxelEditorCommands.IsVoxelItem(S)) { return; }
		
		void Buttons(mRef.tRef<tUIPanel> Row)
		{
			if (mVoxelChrome.Button(Row, S, "voxel-surface", mVoxelIcons.tIcon.Surface, "Surface editing", "Edit mode | Surface", !State(S).Enabled, aCaption: S.Layout.Compact ? "" : "Surface")) { SetMode(S, false); }
			if (mVoxelChrome.Button(Row, S, "voxel-layers", mVoxelIcons.tIcon.Layers, "Edit planes", "Edit mode | Draw on the selected XY / XZ / YZ planes", State(S).Enabled, aCaption: S.Layout.Compact ? "" : "Edit planes")) { SetMode(S, true); }
		}
		
		if (S.Layout.Compact) { P.AddListV(A => A with { MinSpacing = 4 }, Buttons); }
		else
		{
			P.AddText("Edit mode", A => A with { Color = new(160, 190, 211) });
			P.AddListH(A => A with { MinSpacing = 4 }, Buttons);
		}
	}

	internal static tText Name(tShape aShape) => aShape switch { tShape.Brush => "Pencil", tShape.Line => "Line", tShape.Rectangle => "Rectangle", tShape.Ellipse => "Ellipse", _ => "Fill" };
	internal static void Apply(tWindowState aState)
	{
		var State = mVoxelLayers.State(aState);
		var Values = new tInt32[3];
		var Edge = aState.Editor.TargetBlock.GetLength(0);
		
		for (var I = 0; I < 3; I++)
		{
			if (!int.TryParse(State.Values[I], out Values[I]) || Values[I] < -Edge / 2 || Values[I] >= Edge - Edge / 2) { State.Error = $"Planes from {-Edge / 2} to {Edge - Edge / 2 - 1}."; return; }
		}
		
		mVoxelEditorFiles.CancelInteraction(aState);
		State.Position = V3(Values[0], Values[1], Values[2]);
		State.Error = "";
	}
	internal static void Draw(mRef.tRef<tUIPanel> aPanel, tWindowState aState)
	{
		var State = mVoxelLayers.State(aState);
		if (!State.Enabled) { return; }
		aPanel.AddText("EDIT PLANES", S => S with { Color = new(80, 200, 255) });
		
		aPanel.AddListH(
			S => S with { MinSpacing = 4 },
			Row =>
			{
				for (var I = 0; I < 3; I++)
				{
					Row.AddTextInput(new("layer-value-" + I), ref State.Values[I], "XYZ"[I].ToString(), S => S with { Length = 72, FieldHeight = 25 });
				}
			}
		);
		
		if (mVoxelChrome.Button(aPanel, aState, "layer-apply", mVoxelIcons.tIcon.PlanePosition, "Apply plane positions", "Apply plane positions | Enter")) { Apply(aState); }
		if (mVoxelChrome.Button(aPanel, aState, "layer-choose", mVoxelIcons.tIcon.Layers, "Choose planes", "Choose planes | Click an axis view | P", State.Choose)) { mVoxelEditorFiles.CancelInteraction(aState); aState.MouseTools.Mode = mVoxelMouseTools.tMode.Edit; State.Choose = !State.Choose; }
		aPanel.AddTextInput(new("layer-value-width"), ref State.Width, "Brush width", S => S with { Length = 230, FieldHeight = 25 });
		if (State.Error.Length > 0) { aPanel.AddText(State.Error, S => S with { Color = new(255, 128, 128) }); }
	}
	internal static void DrawTools(mRef.tRef<tUIPanel> aPanel, tWindowState aState)
	{
		var State = mVoxelLayers.State(aState);
		if (!State.Enabled) { return; }
		
		aPanel.AddListWrappedH(
			S => mVoxelTools.Row(S, 4),
			Row =>
			{
				if (mVoxelChrome.Button(Row, aState, "layer-choose-bar", mVoxelIcons.tIcon.Layers, "Choose planes", "Choose planes | Click an axis view | P", State.Choose && aState.MouseTools.Mode == mVoxelMouseTools.tMode.Edit, aHeight: 28)) { mVoxelEditorFiles.CancelInteraction(aState); aState.MouseTools.Mode = mVoxelMouseTools.tMode.Edit; State.Choose = !State.Choose; }
				
				foreach (var Shape in Enum.GetValues<tShape>())
				{
					if (mVoxelChrome.Button(Row, aState, "layer-shape-" + Shape, Shape switch { tShape.Brush => mVoxelIcons.tIcon.Paint, tShape.Line => mVoxelIcons.tIcon.Line, tShape.Rectangle => mVoxelIcons.tIcon.Rectangle, tShape.Ellipse => mVoxelIcons.tIcon.Ellipse, _ => mVoxelIcons.tIcon.Fill }, Name(Shape), Name(Shape) + " | B: pencil | L: line | R: rectangle | O: ellipse | G: fill", State.Shape == Shape && !State.Choose && aState.MouseTools.Mode == mVoxelMouseTools.tMode.Edit, aHeight: 28)) { SelectShape(aState, Shape); }
				}
				
				if (mVoxelChrome.Button(Row, aState, "layer-filled", State.Filled ? mVoxelIcons.tIcon.Fill : mVoxelIcons.tIcon.Outline, "Fill plane shape", "Toggle filled shapes and outlines", State.Filled, aHeight: 28)) { mVoxelEditorFiles.CancelInteraction(aState); State.Filled = !State.Filled; }
				Row.AddText("Width");
				if (mVoxelChrome.Button(Row, aState, "layer-width-less", mVoxelIcons.tIcon.Minus, "Narrower brush", "Decrease plane brush width", aWidth: 28, aHeight: 28)) { ChangeWidth(aState, -2); }
				Row.AddText(State.Width);
				if (mVoxelChrome.Button(Row, aState, "layer-width-more", mVoxelIcons.tIcon.Add, "Wider brush", "Increase plane brush width", aWidth: 28, aHeight: 28)) { ChangeWidth(aState, 2); }
			}
		);
	}
	private static void SelectShape(tWindowState aState, tShape aShape)
	{
		mVoxelEditorFiles.CancelInteraction(aState);
		var State = mVoxelLayers.State(aState);
		State.Shape = aShape;
		aState.MouseTools.Mode = mVoxelMouseTools.tMode.Edit;
		State.Choose = false;
		if (aState.Editor.EditMode == mVoxelEditor.tEditMode.Pick) { mVoxelEditorCommands.Tool(aState, aState.LastVoxelTool); }
	}
	private static void ChangeWidth(tWindowState aState, tInt32 aDelta)
	{
		mVoxelEditorFiles.CancelInteraction(aState);
		var State = mVoxelLayers.State(aState);
		var Width = int.TryParse(State.Width, out var N) ? N : 1;
		State.Width = Math.Clamp((Width | 1) + aDelta, 1, 33).ToString();
	}
	internal static tBool Key(tWindowState aState, SDL.Keycode aKey)
	{
		if (!Active(aState) || aState.ControlDown || aState.AltDown) { return false; }
		var State = mVoxelLayers.State(aState);
		var Shape = aKey switch { SDL.Keycode.B => tShape.Brush, SDL.Keycode.L => tShape.Line, SDL.Keycode.R => tShape.Rectangle, SDL.Keycode.O => tShape.Ellipse, SDL.Keycode.G => tShape.Fill, _ => (tShape?)null };
		if (Shape.HasValue) { SelectShape(aState, Shape.Value); return true; }
		if (aKey == SDL.Keycode.P) { mVoxelEditorFiles.CancelInteraction(aState); State.Choose = true; aState.MouseTools.Mode = mVoxelMouseTools.tMode.Edit; return true; }
		if (aKey is SDL.Keycode.E or SDL.Keycode.I) { mVoxelEditorCommands.Tool(aState, aKey == SDL.Keycode.E ? mVoxelEditor.tEditMode.Erase : mVoxelEditor.tEditMode.Pick); State.Choose = false; return true; }
		
		if (aKey is SDL.Keycode.Comma or SDL.Keycode.Period)
		{
			mVoxelEditorFiles.CancelInteraction(aState);
			var Axis = mVoxelPlaneEditing.Axis(aState.QuadView.Active);
			State.Position = With(State.Position, Axis, Component(State.Position, Axis) + (aKey == SDL.Keycode.Comma ? -1 : 1));
			Sync(aState);
			return true;
		}
		
		return false;
	}
	internal static ImmutableArray<mUICommands.tDraw> Overlay(tWindowState aState, tInt32 aView, mVoxelRenderer.tCamera aCamera, tV2 aCanvas, tReal32 aZoom, tV2 aSize, tV3 aCenter)
	{
		if (aState.Procedural.Draft != null || !mVoxelLayers.State(aState).Enabled || aView > 2) { return []; }
		var State = mVoxelLayers.State(aState);
		var Draws = ImmutableArray.CreateBuilder<mUICommands.tDraw>();
		
		(tReal32 X, tReal32 Y) Project(tV3 P)
		{
			var Q = (P - aCenter) * aCamera.M;
			return ((aSize.X - aCanvas.X * aZoom) / 2 + ((aCanvas.X * aCamera.Step / 2 + Q.X) / (float)aCamera.Step + .5f) * aZoom, (aSize.Y - aCanvas.Y * aZoom) / 2 + (aCanvas.Y - .5f - (aCanvas.Y * aCamera.Step / 2 + Q.Y) / (float)aCamera.Step) * aZoom);
		}
		
		var At = Project(State.Position);
		Draws.Add(new mUICommands.tFillRect((At.X, 0), (1, aSize.Y), new(255, 96, 96, 210)));
		Draws.Add(new mUICommands.tFillRect((0, At.Y), (aSize.X, 1), new(64, 210, 170, 210)));
		
		if (aView == aState.QuadView.Active && State.Stroke is { Choose: false } Stroke)
		{
			var U = mVoxelPlaneRaster.RowAxis(aCamera.M.X);
			var V = mVoxelPlaneRaster.RowAxis(aCamera.M.Y);
			var CellWidth = Math.Abs(mVoxelPlaneRaster.C(aCamera.M.X, U)) * aZoom / aCamera.Step;
			var CellHeight = Math.Abs(mVoxelPlaneRaster.C(aCamera.M.Y, V)) * aZoom / aCamera.Step;
			
			foreach (var Row in Stroke.Points.GroupBy(P => Component(P, V)))
			{
				var Points = Row.OrderBy(P => Component(P, U)).ToArray();
				
				for (var I = 0; I < Points.Length;)
				{
					var First = I;
					while (++I < Points.Length && Component(Points[I], U) == Component(Points[I - 1], U) + 1) { }
					var A = Project(Points[First]);
					var B = Project(Points[I - 1]);
					Draws.Add(new mUICommands.tFillRect((Math.Min(A.X, B.X) - CellWidth / 2, A.Y - CellHeight / 2), (Math.Abs(B.X - A.X) + CellWidth, CellHeight), new(255, 190, 40, 90)));
				}
			}
		}
		
		return [new mUICommands.tDrawGroup(default, (aSize.X, aSize.Y), new("layer-overlay-" + aView), Draws.ToImmutable())];
	}
}