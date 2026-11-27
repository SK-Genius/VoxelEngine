using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mVoxelEditorWin;

internal static class mVoxelShortcuts
{
	internal static tBool Global(tWindowState aState, mUIContext.tUIContext aContext, SDL.Event aEvent, tBool aTyping)
	{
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

		switch (aEvent.Key.Key)
		{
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
				aState.ShowAssets = !aState.ShowAssets;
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
				aState.Dock.Inspector = false;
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