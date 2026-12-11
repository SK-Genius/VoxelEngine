using System;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using ImGUI;
using ImGUI.SDL3;
using static mV2;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static partial class mVoxelSelection
{
	internal static ImmutableArray<mUICommands.tDraw> TransformOverlay(tWindowState S, tCamera Camera, tV2 Canvas, tReal32 Zoom, tV2 Size, mV3.tV3 Center, tInt32 Pane)
	{
		var Draws = ImmutableArray.CreateBuilder<mUICommands.tDraw>();
		var M = Model(S);
		var B = M.Bounds()!.Value;
		var T = S.Selection.Transform;
		var Min = T?.Min ?? Vector(B.Min) - new Vector3(.5f);
		var Max = T?.Max ?? Vector(B.Max) + new Vector3(.5f);
		var Color = S.Selection.Error.Length == 0 ? new tUIColor(32, 180, 235) : new tUIColor(255, 100, 80);
		Vector2 Project(Vector3 P) => ProjectHandle(P, Camera, Canvas, Zoom, Size, Center);
		Vector3 Transformed(Vector3 P) => T == null || T.Handle.Kind == tHandleKind.Pivot ? P : Vector3.Transform(P - T.Anchor, T.Linear) + T.Anchor + T.Translation;
		
		void Line(Vector2 A, Vector2 B, tUIColor C, tBool Dashed = false)
		{
			var Steps = Math.Clamp((tInt32)Vector2.Distance(A, B), 1, 2000);
			
			for (var I = 0; I <= Steps; I++)
			{
				if (Dashed && I % 6 >= 3) { continue; }
				var P = Vector2.Lerp(A, B, (tReal32)I / Steps);
				if (P.X < 0 || P.Y < 0 || P.X >= Size.X || P.Y >= Size.Y) { continue; }
				Draws.Add(new mUICommands.tFillRect((P.X, P.Y), (1.5f, 1.5f), C));
			}
		}
		
		var Corners = Enumerable.Range(0, 8).Select(I => Project(Transformed(new((I & 1) == 0 ? Min.X : Max.X, (I & 2) == 0 ? Min.Y : Max.Y, (I & 4) == 0 ? Min.Z : Max.Z)))).ToArray();
		
		for (var I = 0; I < 8; I++)
		for (var Bit = 1; Bit <= 4; Bit *= 2) { if ((I & Bit) == 0) { Line(Corners[I], Corners[I | Bit], Color); } }
		
		if (T != null)
		{
			var Actual = Enumerable.Range(0, 8).Select(I => Project(new((I & 1) == 0 ? B.Min.X - .5f : B.Max.X + .5f, (I & 2) == 0 ? B.Min.Y - .5f : B.Max.Y + .5f, (I & 4) == 0 ? B.Min.Z - .5f : B.Max.Z + .5f))).ToArray();
			
			for (var I = 0; I < 8; I++)
			for (var Bit = 1; Bit <= 4; Bit *= 2) { if ((I & Bit) == 0) { Line(Actual[I], Actual[I | Bit], new(140, 155, 165), true); } }
		}
		
		if (Pane >= 0 && Pane < 3)
		{
			var (U, V) = PlaneAxes(Pane);
			var Hover = Pane == S.QuadView.Active ? HitTransform(S) : default;
			
			for (var Y = -1; Y <= 1; Y++)
			for (var X = -1; X <= 1; X++)
			{
				if (X == 0 && Y == 0) { continue; }
				var P = (Min + Max) / 2;
				P[U] = X < 0 ? Min[U] : X > 0 ? Max[U] : P[U];
				P[V] = Y < 0 ? Min[V] : Y > 0 ? Max[V] : P[V];
				var Screen = Project(Transformed(P));
				var Active = Hover.U == X && Hover.V == Y && Hover.Kind is tHandleKind.Scale or tHandleKind.Shear;
				Draws.Add(new mUICommands.tFillRect((Screen.X - 4, Screen.Y - 4), (9, 9), new(10, 25, 35)));
				Draws.Add(new mUICommands.tDrawStrokeRect((Screen.X - 3, Screen.Y - 3), (7, 7), Active ? new(255, 220, 100) : Color));
				if (X == 0 || Y == 0) { continue; }
				var Out = Screen - Project(Transformed((Min + Max) / 2));
				var Angle = MathF.Atan2(Out.Y, Out.X);
				
				for (var I = -4; I < 4; I++)
				{
					var A = Angle + I * .08f;
					var D = Angle + (I + 1) * .08f;
					Line(Screen + new Vector2(MathF.Cos(A), MathF.Sin(A)) * 19, Screen + new Vector2(MathF.Cos(D), MathF.Sin(D)) * 19, Hover.Kind == tHandleKind.Rotate && Hover.U == X && Hover.V == Y ? new(255, 220, 100) : Color);
				}
			}
			
			var Pivot = Project(SnapPivot(M.Pivot));
			var PivotColor = Hover.Kind == tHandleKind.Pivot ? new tUIColor(255, 220, 100) : Color;
			Line(Pivot - new Vector2(6, 0), Pivot + new Vector2(6, 0), PivotColor);
			Line(Pivot - new Vector2(0, 6), Pivot + new Vector2(0, 6), PivotColor);
			Draws.Add(new mUICommands.tDrawStrokeRect((Pivot.X - 3, Pivot.Y - 3), (7, 7), PivotColor));
		}
		
		return Draws.ToImmutable();
	}
}