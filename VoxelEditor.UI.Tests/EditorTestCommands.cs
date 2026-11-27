using System;
using System.IO;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using static mVoxelEditorWin;

// Semantic test commands for operations whose duplicate document buttons were
// removed. Global controls are exercised through their actual Settings UI;
// document/storage tests can still invoke the underlying editor commands.
internal static class EditorTestCommands
{
	internal static tText AssetDirectory(tText aFile) =>
	mVoxelLibrary.ChildLibraries(mVoxelEditorFiles.FindAssetsDirectory()).First(Directory => File.Exists(Path.Combine(Directory, aFile)));

	internal static tBool TryInvoke(tWindowState aState, mUIContext.tUIContext aContext, tText aId, Action aDraw)
	{
		var Kind = mVoxelDisplaySettings.Document(aState);
		
		tText? Global = aId switch
		{
			"zoom-mode" => "settings-zoom",
			"scene-shadows" => "settings-shadow-" + (mVoxelRenderer.tShadowMode)(((tInt32)aState.Settings.Profile(Kind).ShadowMode + 1) % 3),
			_ when aId.StartsWith("view-pattern-") => "settings-pattern-" + aId["view-pattern-".Length..],
			_ => null,
		};
		
		if (Global != null)
		{
			if (aState.File.Dialog != mVoxelEditorFiles.tDialog.None) { aDraw();return true; }
			aState.Settings.DisplayContext = Kind;
			var Workspace = aState.WorkspaceTab;
			aState.WorkspaceTab = mVoxelWorkspace.tTab.Settings;
			aDraw();
			aContext.QueueUIAutomationRequest(new(new(Global), mUIAutomationShared.tAction.Invoke, null));
			aDraw();
			aState.WorkspaceTab = Workspace;
			aDraw();
			aDraw();
			return true;
		}
		
		if (aState.File.Dialog != mVoxelEditorFiles.tDialog.None && aId is "file-new" or "file-open" or "file-open-scene" or "renderer-toggle" or "dock-toggle" or "scene-asset" or "scene-fit" or "view-fit" or "camera-left" or "camera-right" or "camera-up" or "camera-down" or "zoom-in" or "zoom-out") { aDraw();return true; }
		
		switch (aId)
		{
			case "file-new":mVoxelEditorFiles.Request(aState, aContext, mVoxelEditorFiles.tAction.New);
			break;
			case "file-open":mVoxelEditorFiles.Request(aState, aContext, mVoxelEditorFiles.tAction.Open);
			break;
			case "file-open-scene":mVoxelEditorFiles.Request(aState, aContext, mVoxelEditorFiles.tAction.OpenScene);
			break;
			case "renderer-toggle":ToggleRenderer(aState);
			break;
			case "dock-toggle":aState.ShowAssets = !aState.ShowAssets;
			mVoxelAssetDock.CancelDrag(aState);
			break;
			case "scene-asset":mVoxelEditorFiles.SelectAsset(aState);
			break;
			case "scene-fit" or "view-fit":mVoxelNavigation.Frame(aState, true);
			break;
			case "camera-left":aState.Editor.RenderEnv.Dir--;
			break;
			case "camera-right":aState.Editor.RenderEnv.Dir++;
			break;
			case "camera-up":aState.Editor.RenderEnv.Angle--;
			break;
			case "camera-down":aState.Editor.RenderEnv.Angle++;
			break;
			case "zoom-in":Update(aState, new mEvents.tMouseScroll(1));
			break;
			case "zoom-out":Update(aState, new mEvents.tMouseScroll(-1));
			break;
			default:return false;
		}
		
		aDraw();
		aDraw();
		return true;
	}
}