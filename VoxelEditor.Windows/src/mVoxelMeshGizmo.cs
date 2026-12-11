using System;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using ImGUI;
using ImGUI.SDL3;
using static mV2;
using static mV3;
using static mVoxelRenderer;
using static mVoxelEditorWin;

internal static partial class mVoxelMeshGizmo
{
	internal static (tInt32 H, tInt32 K, tBool Rotate, tBool Hit) Hit(tWindowState S)
	{
		if (S.MeshImport is not { Job: null } M || !mVoxelQuadView.Fixed(S) || !S.Selection.MouseInside) { return default; }
		var (U, V) = mVoxelSelection.PlaneAxes(S.QuadView.Active);
		var Center = (M.Min + M.Max) / 2;
		Vector2 Project(Vector3 P) => mVoxelSelection.ProjectHandle(P, S.Editor.RenderEnv.Camera, S.Editor.Canvas.Size, S.DisplayZoom, mVoxelQuadView.ContentSize(S.QuadView, S.QuadView.Active), S.Editor.ViewCenter);
		var Mouse = S.Selection.MouseLocal;
		var Best = (H: 0, K: 0, Rotate: false, Hit: false);
		var Distance = 9f;
		
		for (var Y = -1; Y <= 1; Y++)
		for (var X = -1; X <= 1; X++)
		{
			if (X == 0 && Y == 0) { continue; }
			var P = Center;
			P[U] = X < 0 ? M.Min[U] : X > 0 ? M.Max[U] : P[U];
			P[V] = Y < 0 ? M.Min[V] : Y > 0 ? M.Max[V] : P[V];
			var Screen = Project(P);
			var D = Vector2.Distance(Mouse, Screen);
			if (D < Distance) { Distance = D; Best = (X, Y, false, true); }
			if (X == 0 || Y == 0) { continue; }
			var Out = Screen - Project(Center);
			if (Out.LengthSquared() < .001f) { continue; }
			D = Vector2.Distance(Mouse, Screen + Vector2.Normalize(Out) * 19);
			if (D < Distance) { Distance = D; Best = (X, Y, true, true); }
		}
		
		if (Best.Hit) { return Best; }
		var World = mVoxelSelection.MouseWorld(S, Center);
		return World[U] >= M.Min[U] && World[U] <= M.Max[U] && World[V] >= M.Min[V] && World[V] <= M.Max[V] ? (0, 0, false, true) : default;
	}
	internal static tBool Begin(tWindowState S)
	{
		var H = Hit(S);
		if (!H.Hit) { return false; }
		var M = S.MeshImport!;
		var (U, V) = mVoxelSelection.PlaneAxes(S.QuadView.Active);
		var Pivot = (M.Min + M.Max) / 2;
		M.Drag = new() { Before = M.Matrix, Pane = S.QuadView.Active, U = U, V = V, H = H.H, K = H.K, Rotate = H.Rotate, Start = mVoxelSelection.MouseWorld(S, Pivot), Min = M.Min, Max = M.Max, Pivot = Pivot };
		return true;
	}
	internal static void Motion(tWindowState S)
	{
		if (S.MeshImport is not { Drag: { } D } M || !S.Selection.MouseInside) { return; }
		var P = mVoxelSelection.MouseWorld(S, D.Pivot);
		var Delta = P - D.Start;
		var Anchor = D.Pivot;
		var Linear = Matrix4x4.Identity;
		var Move = Vector3.Zero;
		
		if (D.Rotate)
		{
			var Angle = MathF.Atan2(P[D.V] - Anchor[D.V], P[D.U] - Anchor[D.U]) - MathF.Atan2(D.Start[D.V] - Anchor[D.V], D.Start[D.U] - Anchor[D.U]);
			if (S.ShiftDown) { Angle = MathF.Round(Angle * 12 / MathF.PI) * MathF.PI / 12; }
			Linear = Matrix4x4.CreateFromAxisAngle(D.Pane == 0 ? Vector3.UnitZ : D.Pane == 1 ? -Vector3.UnitY : Vector3.UnitX, Angle);
		}
		else if (D.H == 0 && D.K == 0)
		{
			Move = Delta;
			if (S.ShiftDown) { Move[MathF.Abs(Delta[D.U]) >= MathF.Abs(Delta[D.V]) ? D.V : D.U] = 0; }
		}
		else
		{
			if (!S.AltDown) { if (D.H != 0) { Anchor[D.U] = D.H < 0 ? D.Max[D.U] : D.Min[D.U]; } if (D.K != 0) { Anchor[D.V] = D.K < 0 ? D.Max[D.V] : D.Min[D.V]; } }
			var Factors = Vector3.One;
			
			tReal32 Factor(tInt32 Axis, tInt32 Side)
			{
				var Distance = (Side < 0 ? D.Min[Axis] : D.Max[Axis]) - Anchor[Axis];
				return MathF.Abs(Distance) < .00001f ? 1 : Math.Clamp(1 + Delta[Axis] / Distance, .01f, 100);
			}
			
			if (D.H != 0) { Factors[D.U] = Factor(D.U, D.H); } if (D.K != 0) { Factors[D.V] = Factor(D.V, D.K); }
			if (S.ShiftDown) { var F = D.H == 0 ? Factors[D.V] : D.K == 0 ? Factors[D.U] : MathF.Abs(Factors[D.U] - 1) >= MathF.Abs(Factors[D.V] - 1) ? Factors[D.U] : Factors[D.V]; Factors[D.U] = Factors[D.V] = F; }
			Linear = Matrix4x4.CreateScale(Factors);
		}
		
		M.Transform(D.Before * Matrix4x4.CreateTranslation(-Anchor) * Linear * Matrix4x4.CreateTranslation(Anchor + Move));
	}
	internal static ImmutableArray<mUICommands.tDraw> Overlay(tWindowState S, tCamera Camera, tV2 Canvas, tReal32 Zoom, tV2 Size, tV3 Center, tInt32 Pane)
	{
		if (S.MeshImport is not { } M) { return []; }
		var Draws = ImmutableArray.CreateBuilder<mUICommands.tDraw>();
		Vector2 Project(Vector3 P) => mVoxelSelection.ProjectHandle(P, Camera, Canvas, Zoom, Size, Center);
		void Line(Vector2 A, Vector2 B, tUIColor Color) { Draws.Add(new mUICommands.tDrawLine((A.X, A.Y), (B.X, B.Y), Color)); }
		var Color = M.Fits ? new tUIColor(30, 130, 205, 230) : new tUIColor(235, 80, 60, 230);
		Matrix4x4.Invert(M.Matrix, out var Inverse);
		var Direction = V3(0, 0, 1) * Camera.InvM;
		var Ray = Vector3.TransformNormal(new Vector3(Direction.X, Direction.Y, Direction.Z), Inverse);
		var Step = Math.Max(1, (M.Edges.Length + 99999) / 100000);
		
		for (var I = 0; I < M.Edges.Length; I += Step)
		{
			var E = M.Edges[I];
			if (!E.Feature && Math.Sign(Vector3.Dot(E.Normal, Ray)) == Math.Sign(Vector3.Dot(E.Other, Ray))) { continue; }
			Line(Project(Vector3.Transform(E.A, M.Matrix)), Project(Vector3.Transform(E.B, M.Matrix)), Color);
		}
		
		var Corners = Enumerable.Range(0, 8).Select(I => Project(new((I & 1) == 0 ? M.Min.X : M.Max.X, (I & 2) == 0 ? M.Min.Y : M.Max.Y, (I & 4) == 0 ? M.Min.Z : M.Max.Z))).ToArray();
		
		for (var I = 0; I < 8; I++)
		for (var B = 1; B <= 4; B *= 2) { if ((I & B) == 0) { Line(Corners[I], Corners[I | B], new(100, 170, 190, 130)); } }
		
		if (Pane >= 0 && Pane < 3 && M.Job == null)
		{
			var (U, V) = mVoxelSelection.PlaneAxes(Pane);
			var C = (M.Min + M.Max) / 2;
			var Hover = Pane == S.QuadView.Active ? Hit(S) : default;
			
			for (var Y = -1; Y <= 1; Y++)
			for (var X = -1; X <= 1; X++)
			{
				if (X == 0 && Y == 0) { continue; }
				var P = C;
				P[U] = X < 0 ? M.Min[U] : X > 0 ? M.Max[U] : P[U];
				P[V] = Y < 0 ? M.Min[V] : Y > 0 ? M.Max[V] : P[V];
				var Q = Project(P);
				var Active = Hover.Hit && Hover.H == X && Hover.K == Y;
				Draws.Add(new mUICommands.tFillRect((Q.X - 4, Q.Y - 4), (9, 9), new(10, 25, 35)));
				Draws.Add(new mUICommands.tDrawStrokeRect((Q.X - 3, Q.Y - 3), (7, 7), Active ? new(255, 220, 100) : Color));
				if (X == 0 || Y == 0) { continue; }
				var Angle = MathF.Atan2(Q.Y - Project(C).Y, Q.X - Project(C).X);
				for (var I = -4; I < 4; I++) { var A = Angle + I * .08f; var B = Angle + (I + 1) * .08f; Line(Q + new Vector2(MathF.Cos(A), MathF.Sin(A)) * 19, Q + new Vector2(MathF.Cos(B), MathF.Sin(B)) * 19, Color); }
			}
		}
		
		return Draws.ToImmutable();
	}
}