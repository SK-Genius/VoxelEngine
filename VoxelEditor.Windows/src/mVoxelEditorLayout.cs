using System;
using ImGUI;
using ImGUI.SDL3;
using static mV2;
using static mVoxelEditorWin;

// Every canvas consumer uses this geometry, including input and overlays.
internal static class mVoxelEditorLayout
{
	internal const tInt32 RailWidth = 46;
	internal const tInt32 PanelTabsHeight = 40;
	internal sealed class tState
	{
		internal tBool Compact;
		internal tBool PanelExpanded;
		internal tV2 Size;
	}

	internal static tInt32 Left(tWindowState S) => S.Layout.Compact ? RailWidth : cSidebarWidth;
	internal static tInt32 Right(tWindowState S) => S.Layout.Compact ? S.Layout.PanelExpanded ? cAssetDockWidth + RailWidth : RailWidth : cAssetDockWidth;
	internal static tV2 Origin(tWindowState S) => V2(Left(S), cTabHeight);
	internal static tV2 Viewport(tWindowState S) => V2(Math.Max(1, S.Layout.Size.X - Left(S) - Right(S)), Math.Max(1, S.Layout.Size.Y - cTabHeight - mVoxelChrome.StatusHeight - mVoxelAnimationEditor.Height(S)));
	internal static tInt32 ContentTop(tWindowState S) => cTabHeight + (S.Layout.Compact ? 0 : PanelTabsHeight);
	internal static tInt32 ContentHeight(tWindowState S) => Math.Max(1, S.Layout.Size.Y - ContentTop(S) - mVoxelChrome.StatusHeight);
	internal static tInt32 ContentX(tWindowState S) => S.Layout.Size.X - Right(S);

	internal static void Toggle(tWindowState S)
	{
		mVoxelPointer.Cancel(S);
		mVoxelAssetDock.CancelDrag(S);
		mVoxelProcedural.CancelDrag(S);
		S.Layout.Compact = !S.Layout.Compact;
		S.Layout.PanelExpanded = false;
		S.ClearTextFocus = true;
		S.SidebarScroll = 0;
	}

	// Positioned panes share modal input gating and focus propagation.
	internal static void Pane(mRef.tRef<tUIPanel> Root, tWindowState S, tText Id, tReal32 X, tReal32 Y, tReal32 Width, tReal32 Height, Action<mRef.tRef<tUIPanel>> Draw)
	{
		var Parent = Root.RequireOpenPanel();
		using var Panel = new mRef.tRef<tUIPanel>(Parent with { Draw = new((X, Y), (Width, Height), new(Id), [new mUICommands.tFillRect(default, (Width, Height), new(24, 30, 37))]), Input = S.File.Dialog == mVoxelEditorFiles.tDialog.None ? Parent.Input : mUIInput.tSnapshot.Empty, AutomationRequests = S.File.Dialog == mVoxelEditorFiles.tDialog.None ? Parent.AutomationRequests : [], IsRoot = false, Size = default });
		Draw(Panel);
		var Done = Panel.RequireOpenPanel();
		Root.Set(mUI.AddElementDraw(Parent with { State = Done.State, AutomationRequests = S.File.Dialog == mVoxelEditorFiles.tDialog.None ? Done.AutomationRequests : Parent.AutomationRequests, FocusOrderCurrent = Done.FocusOrderCurrent }, Done.Draw));
	}
}