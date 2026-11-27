using System;
using System.Collections.Immutable;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mVoxelEditorWin;

internal static class mVoxelCursor
{
	internal sealed class tState
	{
		internal tBool Hidden;
		internal tBool Visible;
		internal tText Label = "";
	}

	internal static void Restore(tWindowState S)
	{
		if (S.Cursor.Hidden) { SDL.ShowCursor(); S.Cursor.Hidden = false; }
		S.Cursor.Visible = false;
	}

	internal static tBool OverCanvas(tWindowState S, (tReal32 X, tReal32 Y) Mouse)
	{
		if (S.WorkspaceTab != mVoxelWorkspace.tTab.Document || S.File.Dialog != mVoxelEditorFiles.tDialog.None) { return false; }
		var Extent = mVoxelQuadView.Enabled(S) ? S.QuadView.Extent : S.ViewportSize;
		if (Mouse.X < cSidebarWidth || Mouse.Y < cTabHeight || Mouse.X >= cSidebarWidth + Extent.X || Mouse.Y >= cTabHeight + Extent.Y) { return false; }
		if (!mVoxelQuadView.Enabled(S)) { return true; }
		
		for (var I = 0; I < 4; I++)
		{
			var (P, Size) = mVoxelQuadView.Bounds(S.QuadView, I);
			if (Mouse.X >= cSidebarWidth + P.X && Mouse.X < cSidebarWidth + P.X + Size.X && Mouse.Y >= cTabHeight + P.Y + mVoxelQuadView.Header && Mouse.Y < cTabHeight + P.Y + Size.Y) { return true; }
		}
		
		return false;
	}

	// The test preview only draws the same cursor into a hidden SDL target.
	// It never hides or replaces the user's desktop cursor.
	internal static void Draw(mRef.tRef<tUIPanel> RootRef, tWindowState S, mUIContext.tUIContext Context, tBool Preview = false)
	{
		var Root = RootRef.RequireOpenPanel();
		var Mouse = Root.Input.Mouse;
		var Owned = SDL.GetMouseFocus() == Context.Window && SDL.GetKeyboardFocus() == Context.Window;
		var Visible = OverCanvas(S, Mouse) && (Owned || Preview);
		
		if (!Preview)
		{
			if (!Visible) { Restore(S); return; }
			if (!S.Cursor.Hidden && !SDL.HideCursor()) { return; }
			S.Cursor.Hidden = true;
		}
		
		if (!Visible) { S.Cursor.Visible = false; return; }
		S.Cursor.Visible = true;
		S.Cursor.Label = mVoxelMouseTools.Name(S);
		var Draws = ImmutableArray.CreateBuilder<mUICommands.tDraw>();
		
		// A high-contrast crosshair marks the exact hit point. The offset badge
		// uses the very same symbol as the active tool button.
		foreach (var (X, Y, W, H) in new[] { (0, 8, 7, 3), (12, 8, 7, 3), (8, 0, 3, 7), (8, 12, 3, 7) })
		{
			Draws.Add(new mUICommands.tFillRect((X, Y), (W, H), new(10, 15, 20)));
			Draws.Add(new mUICommands.tFillRect((X + 1, Y + 1), (Math.Max(1, W - 2), Math.Max(1, H - 2)), new(245, 250, 255)));
		}
		
		Draws.Add(new mUICommands.tFillRect((21, 21), (26, 26), new(22, 39, 52, 245)));
		Draws.Add(new mUICommands.tDrawStrokeRect((21, 21), (26, 26), new(70, 173, 231)));
		Draws.Add(new mUICommands.tDrawTexture((24, 24), (20, 20), S.Icons.Texture(Context.Renderer, mVoxelMouseTools.Icon(S))));
		RootRef.Set(mUI.AddElementDraw(Root, new mUICommands.tDrawGroup((Mouse.X - 9, Mouse.Y - 9), (48, 48), new("canvas-cursor"), Draws.ToImmutable(), AutomationChildren: mUIAutomationShared.tChildren.Hidden)));
	}
}