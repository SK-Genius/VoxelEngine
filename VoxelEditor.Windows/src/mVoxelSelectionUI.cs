using System;
using System.Linq;
using System.Numerics;
using ImGUI;
using ImGUI.SDL3;
using static mV3;
using static mVoxelEditing;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class mVoxelSelectionUI
{
	internal static void Apply(tWindowState aState, tText aKind)
	{
		var State = aState.Selection;
		var Fields = aKind == "move" ? State.Move : aKind == "scale" ? State.Scale : State.Shear;
		var Values = new tReal32[Fields.Length];
		
		for (var I = 0; I < Values.Length; I++)
		{
			if (!mVoxelSelection.Number(Fields[I], out Values[I])) { State.Error = "All operator values must be valid numbers."; return; }
		}
		
		if (aKind == "move")
		{
			if (Values.Any(V => V != MathF.Truncate(V))) { State.Error = "Translation uses whole voxels."; return; }
			mVoxelSelection.Execute(aState, M => M.Translate(V3((tInt32)Values[0], (tInt32)Values[1], (tInt32)Values[2])));
		}
		else if (aKind == "scale") { mVoxelSelection.Execute(aState, M => M.Scale(new(Values[0], Values[1], Values[2]))); }
		else { mVoxelSelection.Execute(aState, M => M.Shear(Values[0], Values[1], Values[2], Values[3], Values[4], Values[5])); }
	}

	internal static void Draw(mRef.tRef<tUIPanel> aPanel, tWindowState aState)
	{
		var State = aState.Selection;
		if (!mVoxelSelection.IsSelecting(aState) && !mVoxelSelection.HasSelection(aState)) { return; }
		aPanel.AddText($"SELECTION: {State.Model?.SelectedCount ?? 0} VOXEL", S => S with { Color = new(80, 200, 255) });
		
		if (!mVoxelSelection.IsSelecting(aState))
		{
			aPanel.AddText("Tools edit only the selection.");
			
			aPanel.AddListH(
				S => S with { MinSpacing = 4 },
				Row =>
				{
					if (mVoxelChrome.Button(Row, aState, "selection-stamp", mVoxelIcons.tIcon.Copy, "Stamp selection into the original voxel grid", "Stamp selection into the original voxel grid | Ctrl+C", aCaption: "Stamp")) { mVoxelSelection.Stamp(aState); }
					if (mVoxelChrome.Button(Row, aState, "selection-release", mVoxelIcons.tIcon.Close, "Clear selection", "Clear selection | Ctrl+Shift+A", aCaption: "")) { mVoxelSelection.Release(aState); }
					if (mVoxelChrome.Button(Row, aState, "selection-delete", mVoxelIcons.tIcon.Delete, "Delete selected voxels", "Delete selected voxels | Delete", aCaption: "")) { mVoxelSelection.Delete(aState); }
				}
			);
			
			return;
		}
		
		aPanel.AddListH(
			S => S with { MinSpacing = 4 },
			Row =>
			{
				Mode(Row, "select", "Select", mVoxelSelection.tTool.Select);
				Mode(Row, "deselect", "Deselect", mVoxelSelection.tTool.Deselect);
			}
		);
		
		aPanel.AddListH(
			S => S with { MinSpacing = 4 },
			Row =>
			{
				foreach (var (Shape, Text) in new[] { (tShape.Rectangle, "Rectangle"), (tShape.Ellipse, "Circle"), (tShape.Brush, "Brush") })
				{
					if (mVoxelChrome.Button(Row, aState, "selection-shape-" + Shape, Shape switch { tShape.Rectangle => mVoxelIcons.tIcon.Rectangle, tShape.Ellipse => mVoxelIcons.tIcon.Ellipse, _ => mVoxelIcons.tIcon.Paint }, Text, Text + " selection | Drag in an axis view", State.Shape == Shape)) { State.Shape = Shape; }
				}
			}
		);
		
		if (State.Shape == tShape.Brush) { aPanel.AddTextInput(new("selection-brush-radius"), ref State.Radius, "Radius in voxels", S => S with { Length = 130, FieldHeight = 25 }); }
		if (aPanel.AddButton(new("selection-depth"), State.FrontOnly ? "Depth: frontmost layer" : "Depth: entire voxel column")) { State.FrontOnly = !State.FrontOnly; }
		
		if (State.Tool == mVoxelSelection.tTool.Select && aPanel.AddButton(new("selection-combine"), "Selection: " + (State.Combine == tCombine.Add ? "add" : State.Combine == tCombine.Replace ? "replace" : "intersect")))
		{
			State.Combine = State.Combine == tCombine.Add ? tCombine.Replace : State.Combine == tCombine.Replace ? tCombine.Intersect : tCombine.Add;
		}
		
		if (aPanel.AddButton(new("selection-multi-plane"), State.MultiPlane ? "Masks: multiple planes" : "Mask: apply immediately")) { State.MultiPlane = !State.MultiPlane; State.Masks.Clear(); }
		
		if (State.MultiPlane)
		{
			if (aPanel.AddButton(new("selection-mask-combine"), State.Intersection ? "Planes: Intersection" : "Planes: Union")) { State.Intersection = !State.Intersection; }
			aPanel.AddText($"{State.Masks.Count} planes, {mVoxelSelection.CombinedMask(State).Count} results");
			
			aPanel.AddListH(
				S => S with { MinSpacing = 4 },
				Row =>
				{
					if (Row.AddButton(new("selection-mask-apply"), "Apply")) { mVoxelSelection.ApplyMask(aState, mVoxelSelection.CombinedMask(State)); State.Masks.Clear(); }
					if (Row.AddButton(new("selection-mask-clear"), "Discard")) { State.Masks.Clear(); }
				}
			);
		}
		
		
		aPanel.AddListH(
			S => S with { MinSpacing = 4 },
			Row =>
			{
				if (mVoxelChrome.Button(Row, aState, "selection-all", mVoxelIcons.tIcon.Select, "Select all voxels", "Select all voxels | Ctrl+A", aCaption: "All")) { mVoxelSelection.SelectAll(aState); }
				if (mVoxelChrome.Button(Row, aState, "selection-release", mVoxelIcons.tIcon.Close, "Clear selection", "Clear selection | Ctrl+Shift+A", aCaption: "")) { mVoxelSelection.Release(aState); }
			}
		);
		
		aPanel.AddListH(
			S => S with { MinSpacing = 4 },
			Row =>
			{
				if (mVoxelChrome.Button(Row, aState, "selection-stamp", mVoxelIcons.tIcon.Copy, "Stamp selection into the original voxel grid", "Stamp selection into the original voxel grid | Ctrl+C", aCaption: "Stamp")) { mVoxelSelection.Stamp(aState); }
				if (mVoxelChrome.Button(Row, aState, "selection-delete", mVoxelIcons.tIcon.Delete, "Delete selected voxels", "Delete selected voxels | Delete", aCaption: "")) { mVoxelSelection.Delete(aState); }
			}
		);
		
		
		if (mVoxelSelection.HasSelection(aState))
		{
			aPanel.AddText("EDIT SELECTION", S => S with { Color = new(160, 190, 211) });
			aPanel.AddText("Rest: 25% | Selection: highlighted");
			aPanel.AddText("TRANSLATE (voxels)");
			Inputs(aPanel, "move", State.Move, ["X", "Y", "Z"]);
			
			aPanel.AddListH(
				S => S with { MinSpacing = 4 },
				Row =>
				{
					if (Row.AddButton(new("selection-apply-move"), "Translate")) { Apply(aState, "move"); }
					Mode(Row, "drag-move", "Drag", mVoxelSelection.tTool.Move);
				}
			);
			
			aPanel.AddText("ROTATE: 90 DEGREES");
			
			foreach (var (Axis, Text) in new[] { (tAxis.X, "X"), (tAxis.Y, "Y"), (tAxis.Z, "Z") })
			{
				aPanel.AddListH(
					S => S with { MinSpacing = 4 },
					Row =>
					{
						Row.AddText(Text);
						if (Row.AddButton(new("selection-rotate-" + Text + "-minus"), "-90")) { mVoxelSelection.Execute(aState, M => M.Rotate90(Axis, -1)); }
						if (Row.AddButton(new("selection-rotate-" + Text + "-plus"), "+90")) { mVoxelSelection.Execute(aState, M => M.Rotate90(Axis)); }
					}
				);
			}
			
			aPanel.AddText("MIRROR");
			
			aPanel.AddListH(
				S => S with { MinSpacing = 4 },
				Row =>
				{
					foreach (var Axis in new[] { tAxis.X, tAxis.Y, tAxis.Z }) { if (Row.AddButton(new("selection-mirror-" + Axis), Axis.ToString())) { mVoxelSelection.Execute(aState, M => M.Mirror(Axis)); } }
				}
			);
			
			aPanel.AddText("SCALE (Factors)");
			Inputs(aPanel, "scale", State.Scale, ["X", "Y", "Z"]);
			
			aPanel.AddListH(
				S => S with { MinSpacing = 4 },
				Row =>
				{
					if (Row.AddButton(new("selection-apply-scale"), "Scale")) { Apply(aState, "scale"); }
					Mode(Row, "drag-scale", "Drag", mVoxelSelection.tTool.Scale);
				}
			);
			
			aPanel.AddText("SHEAR (X += XY * Y etc.)");
			Inputs(aPanel, "shear", State.Shear, ["XY", "XZ", "YX", "YZ", "ZX", "ZY"]);
			
			aPanel.AddListH(
				S => S with { MinSpacing = 4 },
				Row =>
				{
					if (Row.AddButton(new("selection-apply-shear"), "Shear")) { Apply(aState, "shear"); }
					Mode(Row, "drag-shear", "Drag", mVoxelSelection.tTool.Shear);
				}
			);
			
		}
		
		for (var I = 0; I < State.Error.Length; I += 34) { aPanel.AddText(State.Error.Substring(I, Math.Min(34, State.Error.Length - I)), S => S with { Color = new(255, 128, 128) }); }

		void Mode(mRef.tRef<tUIPanel> Panel, tText Id, tText Text, mVoxelSelection.tTool Tool)
		{
			if (Panel.AddButton(new("selection-tool-" + Id), Text, S => S with { BackgroundStyle = S.BackgroundStyle with { Color = State.Tool == Tool ? new(30, 131, 188) : new(35, 50, 63) } })) { mVoxelSelection.Tool(aState, Tool); }
		}
	}

	private static void Inputs(mRef.tRef<tUIPanel> aPanel, tText aKind, tText[] aValues, tText[] aLabels)
	{
		for (var RowIndex = 0; RowIndex < aValues.Length; RowIndex += 3)
		{
			var Start = RowIndex;
			
			aPanel.AddListH(
				S => S with { MinSpacing = 4 },
				Row =>
				{
					for (var I = Start; I < Math.Min(Start + 3, aValues.Length); I++) { Row.AddTextInput(new("selection-value-" + aKind + "-" + I), ref aValues[I], aLabels[I], S => S with { Length = 84, FieldHeight = 25 }); }
				}
			);
		}
	}
}