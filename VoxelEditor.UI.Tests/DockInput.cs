using System;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mV3;
using static mVoxelEditorWin;

internal static class DockInput
{
	internal static void Drag(
		tWindowState aState,
		mUIContext.tUIContext aContext,
		tText aId,
		Action aDraw,
		tV3? aWorld = null
	)
	{
		var Query = aState.Dock.Query;
		aState.ShowAssets = true;
		aState.Dock.Inspector = false;
		aState.Dock.Query = aId;
		aState.Dock.Scroll = 0;
		aDraw();
		aDraw();

		if (aWorld is { } Target)
		{
			for (var Attempt = 0; Attempt < 16; Attempt++)
			{
				var P =
				aState.Editor.Canvas.Size / 2
				+ ((Target - aState.Scene!.Center) * aState.Editor.RenderEnv.Camera.M).XY()
				/ aState.Editor.RenderEnv.Camera.Step;
				
				if (P.IsInRange(V2(4), aState.Editor.Canvas.Size - V2(5)))
				{
					break;
				}
				
				Update(aState, new mEvents.tMouseScroll(-1));
				aDraw();
			}
		}

		var Source = aContext
		.State.ElementRectsPrev[new("dock-image-" + aId)]
		.Intersect(aContext.State.ElementRectsPrev[new("dock-grid")]);
		
		var Pixel = aState.Editor.Canvas.Size / 2;
		
		if (aWorld is { } World)
		{
			Pixel +=
			((World - aState.Scene!.Center) * aState.Editor.RenderEnv.Camera.M).XY()
			/ aState.Editor.RenderEnv.Camera.Step;
		}
		
		var Destination = CanvasInput.At(aContext, aState, Pixel);
		
		SDL.RenderCoordinatesToWindow(
			aContext.Renderer,
			Source.Pos.X + Source.Size.X / 2,
			Source.Pos.Y + Source.Size.Y / 2,
			out var SX,
			out var SY
		);
		
		SDL.RenderCoordinatesToWindow(aContext.Renderer, Destination.X, Destination.Y, out var DX, out var DY);
		var Down = new SDL.Event { Type = (tNat32)SDL.EventType.MouseButtonDown };
		Down.Button.Button = 1;
		Down.Button.X = SX;
		Down.Button.Y = SY;
		var Move = new SDL.Event { Type = (tNat32)SDL.EventType.MouseMotion };
		Move.Motion.X = DX;
		Move.Motion.Y = DY;
		var Up = new SDL.Event { Type = (tNat32)SDL.EventType.MouseButtonUp };
		Up.Button.Button = 1;
		Up.Button.X = DX;
		Up.Button.Y = DY;
		aState.Events.Enqueue(Down);
		aState.Events.Enqueue(Move);
		aState.Events.Enqueue(Up);
		aDraw();
		aDraw();
		aState.Dock.Query = Query;
	}
}