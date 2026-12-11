using System;
using ImGUI;
using ImGUI.SDL3;
using static mVoxelEditing;
using static mVoxelEditorWin;

internal static class mVoxelSelectionUI
{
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
					if (mVoxelChrome.Button(Row, aState, "selection-stamp", mVoxelIcons.tIcon.Stamp, "Stamp selection into the original voxel grid", "Stamp selection into the original voxel grid | Ctrl+C", aCaption: "Stamp")) { mVoxelSelection.Stamp(aState); }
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
		
		if (State.Tool != mVoxelSelection.tTool.Transform)
		{
			aPanel.AddListH(
				S => S with { MinSpacing = 4 },
				Row =>
				{
					foreach (var (Shape, Text) in new[] { (tShape.Rectangle, "Rectangle"), (tShape.Ellipse, "Circle"), (tShape.Brush, "Brush") })
					{
						if (mVoxelChrome.Button(Row, aState, "selection-shape-" + Shape, Shape switch { tShape.Rectangle => mVoxelIcons.tIcon.Rectangle, tShape.Ellipse => mVoxelIcons.tIcon.Ellipse, _ => mVoxelIcons.tIcon.Lasso }, Text, Text + " selection | Drag in an axis view", State.Shape == Shape)) { State.Shape = Shape; }
					}
				}
			);
			
			if (State.Shape == tShape.Brush) { aPanel.AddTextInput(new("selection-brush-radius"), ref State.Radius, "Radius in voxels", S => S with { Length = 130, FieldHeight = 25 }); }
			if (mVoxelChrome.Button(aPanel, aState, "selection-depth", mVoxelIcons.tIcon.Depth, "Selection depth", "Toggle between the frontmost layer and the entire voxel column", State.FrontOnly, aCaption: State.FrontOnly ? "Front layer" : "Full depth")) { State.FrontOnly = !State.FrontOnly; }
			
			if (State.Tool == mVoxelSelection.tTool.Select && aPanel.AddButton(new("selection-combine"), "Selection: " + (State.Combine == tCombine.Add ? "add" : State.Combine == tCombine.Replace ? "replace" : "intersect")))
			{
				State.Combine = State.Combine == tCombine.Add ? tCombine.Replace : State.Combine == tCombine.Replace ? tCombine.Intersect : tCombine.Add;
			}
			
			if (mVoxelChrome.Button(aPanel, aState, "selection-multi-plane", mVoxelIcons.tIcon.Layers, "Accumulate plane masks", "Collect masks across multiple planes before applying", State.MultiPlane, aCaption: "Plane masks")) { State.MultiPlane = !State.MultiPlane; State.Masks.Clear(); }
			
			if (State.MultiPlane)
			{
				if (mVoxelChrome.Button(aPanel, aState, "selection-mask-combine", State.Intersection ? mVoxelIcons.tIcon.Intersection : mVoxelIcons.tIcon.Union, "Combine plane masks", "Switch between the intersection and union of plane masks", aCaption: State.Intersection ? "Intersection" : "Union")) { State.Intersection = !State.Intersection; }
				aPanel.AddText($"{State.Masks.Count} planes, {mVoxelSelection.CombinedMask(State).Count} results");
				
				aPanel.AddListH(
					S => S with { MinSpacing = 4 },
					Row =>
					{
						if (mVoxelChrome.Button(Row, aState, "selection-mask-apply", mVoxelIcons.tIcon.Check, "Apply masks", "Apply plane masks | Enter", aEnabled: State.Masks.Count > 0)) { mVoxelSelection.ApplyPendingMasks(aState); }
						if (mVoxelChrome.Button(Row, aState, "selection-mask-clear", mVoxelIcons.tIcon.Close, "Discard masks", "Discard plane masks | Esc", aEnabled: State.Masks.Count > 0)) { State.Masks.Clear(); }
					}
				);
			}
			
			
		}

		aPanel.AddListH(
			S => S with { MinSpacing = 4 },
			Row =>
			{
				if (mVoxelChrome.Button(Row, aState, "selection-all", mVoxelIcons.tIcon.SelectAll, "Select all voxels", "Select all voxels | Ctrl+A", aCaption: "All")) { mVoxelSelection.SelectAll(aState); }
				if (mVoxelChrome.Button(Row, aState, "selection-release", mVoxelIcons.tIcon.Close, "Clear selection", "Clear selection | Ctrl+Shift+A", aCaption: "")) { mVoxelSelection.Release(aState); }
			}
		);
		
		aPanel.AddListH(
			S => S with { MinSpacing = 4 },
			Row =>
			{
				if (mVoxelChrome.Button(Row, aState, "selection-stamp", mVoxelIcons.tIcon.Stamp, "Stamp selection into the original voxel grid", "Stamp selection into the original voxel grid | Ctrl+C", aCaption: "Stamp")) { mVoxelSelection.Stamp(aState); }
				if (mVoxelChrome.Button(Row, aState, "selection-delete", mVoxelIcons.tIcon.Delete, "Delete selected voxels", "Delete selected voxels | Delete", aCaption: "")) { mVoxelSelection.Delete(aState); }
			}
		);
		
		
		if (mVoxelSelection.HasSelection(aState) && State.Tool == mVoxelSelection.tTool.Transform)
		{
			aPanel.AddText("Inside: move | Grips: scale");
			aPanel.AddText("Arcs: rotate | Ctrl+edge: shear");
			if (mVoxelChrome.Button(aPanel, aState, "selection-pivot-reset", mVoxelIcons.tIcon.Pivot, "Reset pivot", "Reset the pivot to the center of the selection")) { mVoxelSelection.ResetPivot(aState); }
		}

		for (var I = 0; I < State.Error.Length; I += 34) { aPanel.AddText(State.Error.Substring(I, Math.Min(34, State.Error.Length - I)), S => S with { Color = new(255, 128, 128) }); }

		void Mode(mRef.tRef<tUIPanel> Panel, tText Id, tText Text, mVoxelSelection.tTool Tool)
		{
			if (mVoxelChrome.Button(Panel, aState, "selection-tool-" + Id, Tool == mVoxelSelection.tTool.Select ? mVoxelIcons.tIcon.Select : mVoxelIcons.tIcon.Deselect, Text, Text + " voxels", State.Tool == Tool)) { mVoxelSelection.Tool(aState, Tool); }
		}
	}

}