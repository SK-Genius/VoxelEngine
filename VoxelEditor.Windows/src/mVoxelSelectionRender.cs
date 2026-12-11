using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using ImGUI.SDL3;
using static mV2;
using static mV3;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static partial class mVoxelSelection
{
	internal static tBool[]? PrepareSoftware(tWindowState aState)
	{
		ref var Editor = ref aState.Editor;
		if (!HasSelection(aState) && !IsSelecting(aState)) { mVoxelEditor.Render(ref Editor); return null; }
		var Mouse = Editor.MousePos;
		var Mode = Editor.EditMode;
		Editor.MousePos = V2(-1);
		Editor.EditMode = mVoxelEditor.tEditMode.Pick;
		
		try { mVoxelEditor.Render(ref Editor); }
		finally { Editor.MousePos = Mouse; Editor.EditMode = Mode; }
		
		if (!HasSelection(aState)) { return null; }
		var Selected = Editor;
		Selected.TargetBlock = Model(aState).Selected;
		Selected.Canvas = CreateSprite(Editor.Canvas.Size);
		Selected.MousePos = V2(-1);
		Selected.EditMode = mVoxelEditor.tEditMode.Pick;
		mVoxelEditor.Render(ref Selected);
		var Mask = new tBool[Editor.Canvas.Size.X * Editor.Canvas.Size.Y];
		
		for (var Y = 0; Y < Editor.Canvas.Size.Y; Y++)
		for (var X = 0; X < Editor.Canvas.Size.X; X++)
		{
			if (Selected.Canvas.Color[X, Y].IsEmpty()) { continue; }
			Mask[Y * Editor.Canvas.Size.X + X] = true;
			Editor.Canvas.Color[X, Y] = Selected.Canvas.Color[X, Y];
			Editor.Canvas.Deep[X, Y] = Selected.Canvas.Deep[X, Y];
			Editor.Canvas.Normal[X, Y] = Selected.Canvas.Normal[X, Y];
			Editor.Canvas.PosBits[X, Y] = Selected.Canvas.PosBits[X, Y];
		}
		
		for (var Y = 0; Y < Editor.Shadow.Size.Y; Y++)
		for (var X = 0; X < Editor.Shadow.Size.X; X++) { Editor.Shadow.Deep[X, Y] = Math.Min(Editor.Shadow.Deep[X, Y], Selected.Shadow.Deep[X, Y]); }
		
		return Mask;
	}

	internal static void Presentation(tWindowState aState, tBool[]? aSelected)
	{
		if (aSelected == null && !IsSelecting(aState)) { return; }
		var Canvas = aState.Editor.Canvas;
		
		if (aSelected != null && aState.Editor.DebugRenderMode == tDebugRenderMode.None)
		{
			for (var I = 0; I < aState.Pixels.Length; I++)
			{
				if (Canvas.Color[I % Canvas.Size.X, I / Canvas.Size.X].IsEmpty()) { continue; }
				var Color = (tNat32)aState.Pixels[I];
				var R = (tInt32)((Color >> 16) & 255);
				var G = (tInt32)((Color >> 8) & 255);
				var B = (tInt32)(Color & 255);
				
				if (aSelected[I]) { R = (R * 3 + 64) / 4; G = (G * 3 + 200) / 4; B = (B * 3 + 255) / 4; }
				else { R = (R + 765) / 4; G = (G + 765) / 4; B = (B + 765) / 4; }
				
				aState.Pixels[I] = unchecked((tInt32)(0xff000000u | (tNat32)(R << 16 | G << 8 | B)));
			}
		}
		
		var Mouse = aState.Editor.MousePos;
		
		if (Mouse.IsInRange(V2(5), Canvas.Size - V2(6)))
		{
			for (var D = -5; D <= 5; D++)
			{
				aState.Pixels[Mouse.Y * Canvas.Size.X + Mouse.X + D] = unchecked((tInt32)0xfffc00fc);
				aState.Pixels[(Mouse.Y + D) * Canvas.Size.X + Mouse.X] = unchecked((tInt32)0xfffc00fc);
			}
		}
	}

	internal static ImmutableArray<mUICommands.tDraw> Overlay(tWindowState aState, tCamera aCamera, tV2 aCanvas, tReal32 aZoom, tV2 aSize, tV3 aCenter, tInt32 aPane = -1)
	{
		if (aState.Procedural.Draft != null) { return []; }
		var Commands = ImmutableArray.CreateBuilder<mUICommands.tDraw>();
		
		(tReal32 X, tReal32 Y) Project(Vector3 Point)
		{
			Point -= new Vector3(aCenter.X, aCenter.Y, aCenter.Z);
			var X = Point.X * aCamera.M.X.X + Point.Y * aCamera.M.X.Y + Point.Z * aCamera.M.X.Z;
			var Y = Point.X * aCamera.M.Y.X + Point.Y * aCamera.M.Y.Y + Point.Z * aCamera.M.Y.Z;
			
			return (
				(aSize.X - aCanvas.X * aZoom) / 2 + (aCanvas.X / 2 + X / aCamera.Step) * aZoom,
				(aSize.Y - aCanvas.Y * aZoom) / 2 + (aCanvas.Y - 1 - (aCanvas.Y / 2 + Y / aCamera.Step)) * aZoom
			);
		}
		
		if (HasSelection(aState) && aState.Selection.Tool == tTool.Transform)
		{
			Commands.AddRange(TransformOverlay(aState, aCamera, aCanvas, aZoom, aSize, aCenter, aPane));
		}
		else if (HasSelection(aState) && IsSelecting(aState))
		{
			var Model = aState.Selection.Model!;
			var Bounds = Model.Bounds()!.Value;
			var Min = Bounds.Min;
			var Max = Bounds.Max;
			var Box = new List<(tReal32 X, tReal32 Y)>();
			
			for (var I = 0; I < 8; I++)
			{
				var P = new Vector3((I & 1) == 0 ? Min.X - .5f : Max.X + .5f, (I & 2) == 0 ? Min.Y - .5f : Max.Y + .5f, (I & 4) == 0 ? Min.Z - .5f : Max.Z + .5f);
				if (aState.Selection.Stroke is { } Stroke && aState.Selection.Tool is tTool.Move or tTool.Scale or tTool.Shear) { P = Vector3.Transform(P - Model.Pivot, Stroke.Linear) + Model.Pivot + Stroke.Translation; }
				Box.Add(Project(P));
			}
			
			var X = Box.Min(P => P.X);
			var Y = Box.Min(P => P.Y);
			var W = Box.Max(P => P.X) - X;
			var H = Box.Max(P => P.Y) - Y;
			Commands.Add(new mUICommands.tDrawStrokeRect((X, Y), (W, H), new(32, 180, 235)));
			foreach (var P in new[] { (X, Y), (X + W, Y), (X, Y + H), (X + W, Y + H) }) { Commands.Add(new mUICommands.tFillRect((P.Item1 - 2, P.Item2 - 2), (5, 5), new(32, 180, 235))); }
		}
		
		if (aState.Selection.Stroke is { Operation: tTool.Select or tTool.Deselect } Draft)
		{
			var Start = Project(new(Draft.Start.X, Draft.Start.Y, Draft.Start.Z));
			var End = Project(new(Draft.Current.X, Draft.Current.Y, Draft.Current.Z));
			var X = MathF.Min(Start.X, End.X);
			var Y = MathF.Min(Start.Y, End.Y);
			var W = MathF.Max(1, MathF.Abs(End.X - Start.X));
			var H = MathF.Max(1, MathF.Abs(End.Y - Start.Y));
			
			if (aState.Selection.Shape == mVoxelEditing.tShape.Rectangle) { Commands.Add(new mUICommands.tDrawStrokeRect((X, Y), (W, H), new(255, 192, 64))); }
			else
			{
				if (aState.Selection.Shape == mVoxelEditing.tShape.Brush && Number(aState.Selection.Radius, out var Radius))
				{
					W = H = Radius * aCamera.M.X.Abs().Max() / aCamera.Step * aZoom * 2;
					X = End.X - W / 2;
					Y = End.Y - H / 2;
				}
				
				for (var I = 0; I < 96; I++)
				{
					var A = MathF.PI * 2 * I / 96;
					Commands.Add(new mUICommands.tFillRect((X + W / 2 + MathF.Cos(A) * W / 2, Y + H / 2 + MathF.Sin(A) * H / 2), (2, 2), new(255, 192, 64)));
				}
			}
		}
		
		return Commands.ToImmutable();
	}
}