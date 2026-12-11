using System;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using ImGUI;
using ImGUI.SDL3;
using static mV2;
using static mV3;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class mVoxelShapeGizmo
{
	internal sealed record tDrag(tV3 Min, tV3 Size, Vector3 Start, Vector3 Center, tInt32 U, tInt32 V, tInt32 H, tInt32 K);
	internal static Vector3 Min(mVoxelProcedural.tDraft D) => new(D.Min.X - .5f, D.Min.Y - .5f, D.Min.Z - .5f);
	internal static Vector3 Size(mVoxelProcedural.tDraft D) => new(D.Size.X, D.Size.Y, D.Size.Z);
	internal static (tInt32 H, tInt32 K, tBool Hit) Hit(tWindowState S)
	{
		if (S.Procedural.Draft is not { } D || !mVoxelQuadView.Fixed(S) || !S.Selection.MouseInside) { return default; }
		var (U, V) = mVoxelSelection.PlaneAxes(S.QuadView.Active);
		var Lo = Min(D);
		var Hi = Lo + Size(D);
		var C = (Lo + Hi) / 2;
		Vector2 Project(Vector3 P) => mVoxelSelection.ProjectHandle(P, S.Editor.RenderEnv.Camera, S.Editor.Canvas.Size, S.DisplayZoom, mVoxelQuadView.ContentSize(S.QuadView, S.QuadView.Active), S.Editor.ViewCenter);
		
		for (var Y = -1; Y <= 1; Y++)
		for (var X = -1; X <= 1; X++)
		{
			if (X == 0 && Y == 0) { continue; }
			var P = C;
			P[U] = X < 0 ? Lo[U] : X > 0 ? Hi[U] : C[U];
			P[V] = Y < 0 ? Lo[V] : Y > 0 ? Hi[V] : C[V];
			if (Vector2.Distance(Project(P), S.Selection.MouseLocal) < 10) { return (X, Y, true); }
		}
		
		var World = mVoxelSelection.MouseWorld(S, C);
		return World[U] >= Lo[U] && World[U] <= Hi[U] && World[V] >= Lo[V] && World[V] <= Hi[V] ? (0, 0, true) : default;
	}
	internal static tBool Begin(tWindowState S)
	{
		var HitValue = Hit(S);
		if (!HitValue.Hit) { return false; }
		var D = S.Procedural.Draft!;
		var (U, V) = mVoxelSelection.PlaneAxes(S.QuadView.Active);
		var C = Min(D) + Size(D) / 2;
		D.Drag = new(D.Min, D.Size, mVoxelSelection.MouseWorld(S, C), C, U, V, HitValue.H, HitValue.K);
		return true;
	}
	internal static void Motion(tWindowState S)
	{
		if (S.Procedural.Draft is not { Drag: { } Drag } D || !S.Selection.MouseInside) { return; }
		var Delta = mVoxelSelection.MouseWorld(S, Drag.Center) - Drag.Start;
		var MinValue = new Vector3(Drag.Min.X, Drag.Min.Y, Drag.Min.Z);
		var SizeValue = new Vector3(Drag.Size.X, Drag.Size.Y, Drag.Size.Z);
		var Edge = S.Editor.TargetBlock.GetLength(0);
		var Lo = -Edge / 2;
		var Hi = Edge - Edge / 2;
		
		if (Drag.H == 0 && Drag.K == 0)
		{
			MinValue[Drag.U] = Math.Clamp(MinValue[Drag.U] + MathF.Round(Delta[Drag.U]), Lo, Hi - SizeValue[Drag.U]);
			MinValue[Drag.V] = Math.Clamp(MinValue[Drag.V] + MathF.Round(Delta[Drag.V]), Lo, Hi - SizeValue[Drag.V]);
		}
		else
		{
			Resize(Drag.U, Drag.H);
			Resize(Drag.V, Drag.K);
		}
		
		var NewMin = V3((tInt32)MinValue.X, (tInt32)MinValue.Y, (tInt32)MinValue.Z);
		var NewSize = V3((tInt32)SizeValue.X, (tInt32)SizeValue.Y, (tInt32)SizeValue.Z);
		if (D.Min == NewMin && D.Size == NewSize) { return; }
		D.Min = NewMin;
		D.Size = NewSize;
		mVoxelProcedural.Rebuild(S);
		
		void Resize(tInt32 Axis, tInt32 Side)
		{
			var Change = MathF.Round(Delta[Axis]);
			if (Side == 0) { return; }
			var Max = MinValue[Axis] + SizeValue[Axis];
			
			if (Side < 0) { MinValue[Axis] = Math.Clamp(MinValue[Axis] + Change, Lo, Max - 1); }
			else { Max = Math.Clamp(Max + Change, MinValue[Axis] + 1, Hi); }
			
			SizeValue[Axis] = Max - MinValue[Axis];
		}
	}
	internal static void End(tWindowState S, tBool Commit)
	{
		if (S.Procedural.Draft is not { Drag: { } Drag } D) { return; }
		D.Drag = null;
		if (!Commit) { D.Min = Drag.Min; D.Size = Drag.Size; mVoxelProcedural.Rebuild(S); }
	}
	internal static ImmutableArray<mUICommands.tDraw> Overlay(tWindowState S, tCamera Camera, tV2 Canvas, tReal32 Zoom, tV2 View, tV3 Center, tInt32 Pane)
	{
		if (S.Procedural.Draft is not { } D) { return []; }
		var Draws = ImmutableArray.CreateBuilder<mUICommands.tDraw>();
		Vector2 Project(Vector3 P) => mVoxelSelection.ProjectHandle(P, Camera, Canvas, Zoom, View, Center);
		var Lo = Min(D);
		var Hi = Lo + Size(D);
		var C = (Lo + Hi) / 2;
		var Color = new tUIColor(255, 195, 65);
		var Corners = Enumerable.Range(0, 8).Select(I => Project(new((I & 1) == 0 ? Lo.X : Hi.X, (I & 2) == 0 ? Lo.Y : Hi.Y, (I & 4) == 0 ? Lo.Z : Hi.Z))).ToArray();
		
		for (var I = 0; I < 8; I++)
		for (var B = 1; B <= 4; B *= 2) { if ((I & B) == 0) { Draws.Add(new mUICommands.tDrawLine((Corners[I].X, Corners[I].Y), (Corners[I | B].X, Corners[I | B].Y), Color)); } }
		
		if (Pane is >= 0 and < 3)
		{
			var (U, V) = mVoxelSelection.PlaneAxes(Pane);
			
			for (var Y = -1; Y <= 1; Y++)
			for (var X = -1; X <= 1; X++)
			{
				if (X == 0 && Y == 0) { continue; }
				var P = C;
				P[U] = X < 0 ? Lo[U] : X > 0 ? Hi[U] : C[U];
				P[V] = Y < 0 ? Lo[V] : Y > 0 ? Hi[V] : C[V];
				var Q = Project(P);
				Draws.Add(new mUICommands.tFillRect((Q.X - 5, Q.Y - 5), (10, 10), new(20, 35, 45)));
				Draws.Add(new mUICommands.tDrawStrokeRect((Q.X - 4, Q.Y - 4), (8, 8), Color));
			}
		}
		
		return Draws.ToImmutable();
	}
}