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
		if (Mouse.X < mVoxelEditorLayout.Left(S) || Mouse.Y < cTabHeight || Mouse.X >= mVoxelEditorLayout.Left(S) + Extent.X || Mouse.Y >= cTabHeight + Extent.Y) { return false; }
		if (!mVoxelQuadView.Enabled(S)) { return true; }
		
		for (var I = 0; I < 4; I++)
		{
			var (P, Size) = mVoxelQuadView.Bounds(S.QuadView, I);
			if (Mouse.X >= mVoxelEditorLayout.Left(S) + P.X && Mouse.X < mVoxelEditorLayout.Left(S) + P.X + Size.X && Mouse.Y >= cTabHeight + P.Y + mVoxelQuadView.Header && Mouse.Y < cTabHeight + P.Y + Size.Y) { return true; }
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
		S.Cursor.Label = S.Procedural.Draft != null ? "Transform shape" : mVoxelMouseTools.Name(S);
		
		if (PaintOutline(S, Mouse) is { } Outline)
		{
			Root = mUI.AddElementDraw(Root, Outline);
		}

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
		Draws.Add(new mUICommands.tDrawTexture((24, 24), (20, 20), S.Icons.Texture(Context.Renderer, S.Procedural.Draft != null ? mVoxelIcons.tIcon.Scale3 : mVoxelMouseTools.Icon(S))));
		RootRef.Set(mUI.AddElementDraw(Root, new mUICommands.tDrawGroup((Mouse.X - 9, Mouse.Y - 9), (48, 48), new("canvas-cursor"), Draws.ToImmutable(), AutomationChildren: mUIAutomationShared.tChildren.Hidden)));
	}

	internal static mUICommands.tDrawGroup? PaintOutline(tWindowState aState, (tReal32 X, tReal32 Y) aMouse)
	{
		if (!mVoxelSurfacePaint.Active(aState))
		{
			return null;
		}
		
		var Origin = mV2.V2(mVoxelEditorLayout.Left(aState), cTabHeight);
		var Size = aState.ViewportSize;
		
		if (mVoxelQuadView.Enabled(aState))
		{
			var Quad = aState.QuadView;
			Origin += mVoxelQuadView.Bounds(Quad, Quad.Active).Position + mV2.V2(0, mVoxelQuadView.Header);
			Size = mVoxelQuadView.ContentSize(Quad, Quad.Active);
		}

		var X = aMouse.X - Origin.X;
		var Y = aMouse.Y - Origin.Y;
		
		if (X < 0 || Y < 0 || X >= Size.X || Y >= Size.Y)
		{
			return null;
		}

		var Stroke = aState.Pointer.PaintStroke;
		var Diameter = Stroke?.Diameter ?? aState.MouseTools.PaintDiameter;
		var Round = Stroke?.Round ?? aState.MouseTools.RoundPaint;
		var Alignment = Diameter % 2 == 0 ? 0f : .5f;
		var Center = (X: MathF.Floor(X) + Alignment, Y: MathF.Floor(Y) + Alignment);
		var Radius = Diameter * .5f;
		var Draws = ImmutableArray.CreateBuilder<mUICommands.tDraw>();
		Outline(Radius + 1, new(10, 15, 20));
		Outline(Radius, new(245, 250, 255));
		return new((Origin.X, Origin.Y), (Size.X, Size.Y), new("surface-paint-cursor"), Draws.ToImmutable(), AutomationChildren: mUIAutomationShared.tChildren.Hidden);

		void Outline(tReal32 aRadius, tUIColor aColor)
		{
			if (!Round)
			{
				Draws.Add(new mUICommands.tDrawStrokeRect((Center.X - aRadius, Center.Y - aRadius), (2 * aRadius, 2 * aRadius), aColor));
				return;
			}

			const tInt32 Segments = 32;
			var Previous = (Center.X + aRadius, Center.Y);
			
			for (var I = 1; I <= Segments; I++)
			{
				var Angle = I * MathF.Tau / Segments;
				var Next = (Center.X + aRadius * MathF.Cos(Angle), Center.Y + aRadius * MathF.Sin(Angle));
				Draws.Add(new mUICommands.tDrawLine(Previous, Next, aColor));
				Previous = Next;
			}
		}
	}
}