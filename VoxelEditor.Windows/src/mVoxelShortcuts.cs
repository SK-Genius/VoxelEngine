using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mVoxelEditorWin;

internal static class mVoxelShortcuts
{
	internal static tBool IsConfirm(SDL.Event aEvent) =>
	(SDL.EventType)aEvent.Type == SDL.EventType.KeyDown
	&& aEvent.Key.Key is SDL.Keycode.Return or SDL.Keycode.KpEnter
	&& (aEvent.Key.Mod & (SDL.Keymod.Ctrl | SDL.Keymod.Shift | SDL.Keymod.Alt)) == 0;

	internal static tBool CanvasOwnsEnter(tWindowState aState, tUIId? aFocus) =>
	aState.WorkspaceTab == mVoxelWorkspace.tTab.Document
	&& aState.File.Dialog == mVoxelEditorFiles.tDialog.None
	&& !mVoxelEditorCommands.IsTextField(aFocus)
	&& (
		aState.Pointer.Kind != mVoxelPointer.tKind.None || aState.Procedural.Draft != null
		|| aState.MeshImport != null || aState.Selection.Masks.Count > 0
	);

	internal static void ConfirmCanvas(tWindowState aState)
	{
		if (aState.Pointer.Kind != mVoxelPointer.tKind.None)
		{
			mVoxelPointer.Up(aState, aState.Pointer.Button, true, 1);
		}
		else if (aState.Procedural.Draft != null) { mVoxelProcedural.Apply(aState); }
		else if (aState.MeshImport is { Job: null }) { mVoxelMeshImport.StartVoxelize(aState); }
		else if (aState.MeshImport == null) { mVoxelSelection.ApplyPendingMasks(aState); }
		
		aState.ClearTextFocus = true;
	}

	internal static void ConfirmField(tWindowState aState, tText aField)
	{
		if (aField.StartsWith("shape-value-", System.StringComparison.Ordinal) && aState.Procedural.Draft is { } Draft)
		{
			if (Draft.Error.Length == 0) { Draft.FieldEdit = null; aState.ClearTextFocus = true; }
			return;
		}
		
		if (aField.StartsWith("mesh-value-", System.StringComparison.Ordinal) && aState.MeshImport is { } Mesh)
		{
			mVoxelMeshImport.Numeric(aState, aField.StartsWith("mesh-value-rotate-", System.StringComparison.Ordinal));
			aState.ClearTextFocus = Mesh.Error.Length == 0;
			return;
		}
		
		if (IsPlanePosition(aField))
		{
			mVoxelLayers.Apply(aState);
			aState.ClearTextFocus = mVoxelLayers.State(aState).Error.Length == 0;
			return;
		}
		
		if (aField is "animation-fps" or "animation-reference" && aState.Animation != null)
		{
			aState.ClearTextFocus = mVoxelAnimationEditor.ApplyField(aState, aField);
			return;
		}
		
		if (aField is "reference-x" or "reference-y" or "reference-z")
		{
			mVoxelReferencesView.ApplyPosition(aState);
			aState.ClearTextFocus = true;
			return;
		}
		
		if (aState.Scene == null) { return; }

		switch (aField)
		{
			case "light-brightness": mVoxelSceneEditor.ApplyLight(aState);
			break;
			case "scene-floor-number": mVoxelSceneEditor.ApplyFloorNumber(aState);
			break;
			case "scene-base-height": mVoxelSceneEditor.ApplyBaseHeight(aState);
			break;
			case "scene-x" or "scene-y" or "scene-z": mVoxelSceneEditor.Place(aState, true);
			break;
			default: return;
		}
		
		aState.ClearTextFocus = aState.Scene.Error.Length == 0;
	}

	internal static void Cancel(tWindowState aState, tUIId? aTextFocus)
	{
		aState.ClearTextFocus = true;
		var ToolPress = aState.Chrome.ToolPress;
		aState.Chrome.ToolPress = null;

		if (aState.File.Dialog != mVoxelEditorFiles.tDialog.None) { mVoxelEditorFiles.Cancel(aState); }
		else if (aTextFocus is { } Field) { DiscardField(aState, Field.Value); }
		else if (ToolPress != null) { return; }
		else if (aState.Tools.AssignSlots) { aState.Tools.AssignSlots = false; }
		else if (aState.Procedural.DragId.Length > 0) { mVoxelProcedural.CancelDrag(aState); }
		else if (aState.Dock.DragId.Length > 0) { mVoxelAssetDock.CancelDrag(aState); }
		else if (aState.Pointer.Kind != mVoxelPointer.tKind.None || aState.Scene?.Dragging == true) { mVoxelPointer.Cancel(aState); }
		else if (aState.Procedural.Draft != null) { mVoxelProcedural.Cancel(aState); }
		else if (aState.MeshImport?.Job != null) { aState.MeshImport.Cancel!.Cancel(); }
		else if (aState.MeshImport != null) { mVoxelMeshImport.CancelImport(aState); }
		else if (aState.Selection.Masks.Count > 0) { aState.Selection.Masks.Clear(); }
		else if (aState.Scene != null) { mVoxelSceneEditor.Select(aState, -1); }
		else { mVoxelEditorFiles.CancelInteraction(aState, false); }
	}

	private static tBool IsPlanePosition(tText aField) => aField is "layer-value-0" or "layer-value-1" or "layer-value-2";

	private static void DiscardField(tWindowState aState, tText aField)
	{
		if (aField.StartsWith("shape-value-", System.StringComparison.Ordinal))
		{
			mVoxelProcedural.DiscardField(aState, aField["shape-value-".Length..]);
		}
		else if (aState.MeshImport is { } Mesh && aField.StartsWith("mesh-value-", System.StringComparison.Ordinal))
		{
			var Rotate = aField.StartsWith("mesh-value-rotate-", System.StringComparison.Ordinal);
			System.Array.Fill(Rotate ? Mesh.Rotate : Mesh.Scale, Rotate ? "0" : "1");
			Mesh.Error = "";
		}
		else if (IsPlanePosition(aField))
		{
			mVoxelLayers.Sync(aState);
			mVoxelLayers.State(aState).Error = "";
		}
		else if (aState.Animation is { } Animation && aField is "animation-fps" or "animation-reference")
		{
			mVoxelAnimationEditor.DiscardField(Animation, aField);
		}
		else if (aField is "reference-x" or "reference-y" or "reference-z") { mVoxelReferencesView.Sync(aState); }
		else if (aState.Scene is { } Scene)
		{
			switch (aField)
			{
				case "scene-floor-number": Scene.FloorNumberText = mVoxelSceneEditor.FloorNumber(Scene).ToString();
				break;
				case "scene-base-height": Scene.BaseHeightText = Scene.BaseHeight.ToString();
				break;
				case "light-brightness" or "scene-x" or "scene-y" or "scene-z":
				mVoxelSceneEditor.Select(aState, Scene.Selected, aKeepSelection: true);
				break;
				default: return;
			}
			
			Scene.Error = "";
		}
	}

	internal static tBool Global(tWindowState aState, mUIContext.tUIContext aContext, SDL.Event aEvent, tBool aTyping)
	{
		if ((SDL.EventType)aEvent.Type == SDL.EventType.KeyDown && aEvent.Key.Key == SDL.Keycode.F11 && !aTyping && aState.WorkspaceTab == mVoxelWorkspace.tTab.Document)
		{
			if (!aEvent.Key.Repeat) { mVoxelEditorLayout.Toggle(aState); }
			return true;
		}

		if ((SDL.EventType)aEvent.Type != SDL.EventType.KeyDown || (aEvent.Key.Mod & SDL.Keymod.Ctrl) == 0)
		{
			return false;
		}
		
		var Shift = (aEvent.Key.Mod & SDL.Keymod.Shift) != 0;
		
		if (!aTyping && aEvent.Key.Key == SDL.Keycode.Q && (aEvent.Key.Mod & SDL.Keymod.Alt) != 0)
		{
			if (!aEvent.Key.Repeat && aState.WorkspaceTab == mVoxelWorkspace.tTab.Document) { mVoxelQuadView.Toggle(aState); }
			return true;
		}
		
		if (aTyping && aEvent.Key.Key is not (SDL.Keycode.S or SDL.Keycode.F or SDL.Keycode.F4 or SDL.Keycode.Tab))
		{
			return false;
		}
		
		if (
			aEvent.Key.Repeat
			&& aEvent.Key.Key is SDL.Keycode.S or SDL.Keycode.F4 or SDL.Keycode.F or SDL.Keycode.Z or SDL.Keycode.Tab or SDL.Keycode.G or SDL.Keycode.N or SDL.Keycode.O or SDL.Keycode.I or SDL.Keycode.C or SDL.Keycode.V
		)
		{
			return true;
		}

		if (!aTyping && aState.Procedural.Draft != null && aEvent.Key.Key is SDL.Keycode.A or SDL.Keycode.C or SDL.Keycode.V or SDL.Keycode.T)
		{
			mVoxelProcedural.Apply(aState);
			if (aState.Procedural.Draft != null) { return true; }
		}

		switch (aEvent.Key.Key)
		{
			case SDL.Keycode.T:
			if (!aEvent.Key.Repeat && aState.WorkspaceTab == mVoxelWorkspace.tTab.Document && mVoxelSelection.HasSelection(aState)) { mVoxelSelection.Tool(aState, mVoxelSelection.tTool.Transform); }
			return true;
			case SDL.Keycode.A:
			if (mVoxelEditorCommands.IsVoxelItem(aState) && aState.WorkspaceTab == mVoxelWorkspace.tTab.Document)
			{
				if (Shift) { mVoxelSelection.Release(aState); } else { mVoxelSelection.SelectAll(aState); }
			}
			
			return true;
			case SDL.Keycode.C:
			if (aState.WorkspaceTab == mVoxelWorkspace.tTab.Document)
			{
				if (aState.Scene != null) { mVoxelSceneEditor.CopySelection(aState); }
				else { mVoxelSelection.Stamp(aState); }
			}

			return true;
			case SDL.Keycode.V:
			if (aState.WorkspaceTab == mVoxelWorkspace.tTab.Document) { mVoxelSceneEditor.Paste(aState); }
			return true;
			case SDL.Keycode.N:
			mVoxelEditorFiles.Request(aState, aContext, mVoxelEditorFiles.tAction.New);
			return true;
			case SDL.Keycode.O:
			mVoxelEditorFiles.Request(aState, aContext, Shift ? mVoxelEditorFiles.tAction.OpenScene : mVoxelEditorFiles.tAction.Open);
			return true;
			case SDL.Keycode.I:
			if (aState.WorkspaceTab == mVoxelWorkspace.tTab.Document && aState.Scene != null)
			{
				mVoxelPanels.Select(aState, aState.Panels.Active == mVoxelPanels.tPanel.Assets ? mVoxelPanels.tPanel.Properties : mVoxelPanels.tPanel.Assets);
				mVoxelAssetDock.CancelDrag(aState);
			}
			
			return true;
			case SDL.Keycode.G:
			if (aState.WorkspaceTab == mVoxelWorkspace.tTab.Document && aState.Scene != null)
			{
				if (Shift) { mVoxelSceneEditor.Ungroup(aState); }
				else { mVoxelSceneEditor.BeginGroup(aState); }
			}
			
			return true;
			case SDL.Keycode.S:
			if (Shift)
			{
				mVoxelEditorFiles.SaveAll(aState, aContext);
			}
			else if (aState.ActiveDocument >= 0)
			{
				mVoxelEditorFiles.Save(aState, aContext);
			}

			return true;
			case SDL.Keycode.F4:
			if (aState.WorkspaceTab == mVoxelWorkspace.tTab.Document)
			{
				mVoxelEditorFiles.Request(aState, aContext, mVoxelEditorFiles.tAction.CloseTab);
			}
			
			return true;
			case SDL.Keycode.F:
			if (aState.WorkspaceTab == mVoxelWorkspace.tTab.Document && aState.Scene != null)
			{
				aState.ShowAssets = true;
				mVoxelPanels.Select(aState, mVoxelPanels.tPanel.Assets);
				aState.RequestedFocus = new("dock-filter");
			}
			else if (mVoxelReferencesView.Available(aState)) { mVoxelReferencesView.Open(aState); }
			else
			{
				mVoxelWorkspace.Show(aState, mVoxelWorkspace.tTab.Library);
				aState.RequestedFocus = new("library-item-filter");
			}

			return true;
			case SDL.Keycode.Z:
			if (aState.WorkspaceTab == mVoxelWorkspace.tTab.Document)
			{
				mVoxelHistory.Step(aState, Shift);
			}
			
			return true;
			case SDL.Keycode.Tab:
			mVoxelWorkspace.Cycle(aState, Shift ? -1 : 1);
			return true;
			default:
			return false;
		}
	}

	internal static void ApplyFocus(mRef.tRef<tUIPanel> aRoot, tWindowState aState)
	{
		var Panel = aRoot.RequireOpenPanel();

		if (aState.RequestedFocus is { } Focus && Panel.FocusOrderCurrent.Contains(Focus))
		{
			aRoot.Set(Panel with { State = Panel.State with { Focus = Focus } });
			aState.RequestedFocus = null;
		}
		else if (aState.ClearTextFocus)
		{
			aRoot.Set(Panel with { State = Panel.State with { Focus = null } });
		}
	}
}