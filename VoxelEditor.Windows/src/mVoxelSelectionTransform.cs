using System;
using System.Linq;
using System.Numerics;
using static mV2;
using static mVoxelEditing;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static partial class mVoxelSelection
{
	internal enum tHandleKind { None, Move, Scale, Rotate, Shear, Pivot }
	internal readonly record struct tHandle(tHandleKind Kind, tInt32 U = 0, tInt32 V = 0);
	internal sealed class tTransform
	{
		internal required tDocument Original;
		internal required tSnapshot Source;
		internal tDocument? Preview;
		internal tHandle Handle;
		internal tInt32 Pane;
		internal tInt32 U;
		internal tInt32 V;
		internal tInt32 LockedAxis = -1;
		internal Vector3 Min;
		internal Vector3 Max;
		internal Vector3 Pivot;
		internal Vector3 Start;
		internal Vector3 Anchor;
		internal Vector3 Translation;
		internal Vector3 Scale = Vector3.One;
		internal Matrix4x4 Linear = Matrix4x4.Identity;
		internal tReal32 Angle;
		internal tReal32 Factor;
		internal tInt32 ShearTarget;
		internal tInt32 ShearSource;
		internal tText Description = "";
		internal (Matrix4x4 Linear, Vector3 Translation, Vector3 Anchor)? LastPreview;
	}

	internal static Vector3 SnapPivot(Vector3 Value) => new(MathF.Round(Value.X, MidpointRounding.AwayFromZero), MathF.Round(Value.Y, MidpointRounding.AwayFromZero), MathF.Round(Value.Z, MidpointRounding.AwayFromZero));
	internal static Vector3 Vector(mV3.tV3 P) => new(P.X, P.Y, P.Z);
	internal static (tInt32 U, tInt32 V) PlaneAxes(tInt32 Pane) => Pane switch { 0 => (0, 1), 1 => (0, 2), _ => (1, 2) };

	internal static Vector2 ProjectHandle(Vector3 Point, tCamera Camera, tV2 Canvas, tReal32 Zoom, tV2 Size, mV3.tV3 Center)
	{
		Point -= Vector(Center);
		var X = Vector3.Dot(Point, Vector(Camera.M.X));
		var Y = Vector3.Dot(Point, Vector(Camera.M.Y));
		
		return new(
			(Size.X - Canvas.X * Zoom) / 2 + (Canvas.X / 2 + X / Camera.Step) * Zoom,
			(Size.Y - Canvas.Y * Zoom) / 2 + (Canvas.Y - 1 - (Canvas.Y / 2 + Y / Camera.Step)) * Zoom
		);
	}

	internal static Vector3 MouseWorld(tWindowState S, Vector3 Anchor)
	{
		var (U, V) = PlaneAxes(S.QuadView.Active);
		var Camera = S.Editor.RenderEnv.Camera;
		var Size = mVoxelQuadView.ContentSize(S.QuadView, S.QuadView.Active);
		var Origin = ProjectHandle(Anchor, Camera, S.Editor.Canvas.Size, S.DisplayZoom, Size, S.Editor.ViewCenter);
		var DX = (S.Selection.MouseLocal.X - Origin.X) * Camera.Step / S.DisplayZoom;
		var DY = -(S.Selection.MouseLocal.Y - Origin.Y) * Camera.Step / S.DisplayZoom;
		var X = Vector(Camera.M.X);
		var Y = Vector(Camera.M.Y);
		var Det = X[U] * Y[V] - X[V] * Y[U];
		var P = Anchor;
		P[U] += (DX * Y[V] - DY * X[V]) / Det;
		P[V] += (DY * X[U] - DX * Y[U]) / Det;
		return P;
	}

	internal static tHandle HitTransform(tWindowState S)
	{
		if (S.Selection.Transform is { } Drag) { return Drag.Handle; }
		if (S.Selection.Tool != tTool.Transform || !HasSelection(S) || !mVoxelQuadView.Fixed(S) || !S.Selection.MouseInside) { return default; }
		var M = Model(S);
		var B = M.Bounds()!.Value;
		var Min = Vector(B.Min) - new Vector3(.5f);
		var Max = Vector(B.Max) + new Vector3(.5f);
		var (U, V) = PlaneAxes(S.QuadView.Active);
		Vector2 Project(Vector3 P) => ProjectHandle(P, S.Editor.RenderEnv.Camera, S.Editor.Canvas.Size, S.DisplayZoom, mVoxelQuadView.ContentSize(S.QuadView, S.QuadView.Active), S.Editor.ViewCenter);
		var Mouse = S.Selection.MouseLocal;
		if (Vector2.Distance(Mouse, Project(SnapPivot(M.Pivot))) <= 6) { return new(tHandleKind.Pivot); }
		var Best = default(tHandle);
		var Distance = 9f;
		
		for (var Y = -1; Y <= 1; Y++)
		for (var X = -1; X <= 1; X++)
		{
			if (X == 0 && Y == 0) { continue; }
			var P = (Min + Max) / 2;
			P[U] = X < 0 ? Min[U] : X > 0 ? Max[U] : P[U];
			P[V] = Y < 0 ? Min[V] : Y > 0 ? Max[V] : P[V];
			var Screen = Project(P);
			var D = Vector2.Distance(Mouse, Screen);
			if (D < Distance) { Distance = D; Best = new(S.ControlDown && (X == 0 || Y == 0) ? tHandleKind.Shear : tHandleKind.Scale, X, Y); }
			if (X == 0 || Y == 0) { continue; }
			var Out = Screen - Project((Min + Max) / 2);
			if (Out.LengthSquared() < .001f) { continue; }
			D = Vector2.Distance(Mouse, Screen + Vector2.Normalize(Out) * 19);
			if (D < Distance) { Distance = D; Best = new(tHandleKind.Rotate, X, Y); }
		}
		
		if (Best.Kind != tHandleKind.None) { return Best; }
		var World = MouseWorld(S, SnapPivot(M.Pivot));
		return World[U] >= Min[U] && World[U] <= Max[U] && World[V] >= Min[V] && World[V] <= Max[V] && !S.ControlDown ? new(tHandleKind.Move) : default;
	}

	private static tBool BeginTransform(tWindowState S)
	{
		var Handle = HitTransform(S);
		
		if (Handle.Kind == tHandleKind.None)
		{
			// Ctrl keeps the existing selection gesture available away from grips.
			if (!S.ControlDown) { return false; }
			S.Selection.Tool = tTool.Select;
			var Begun = Begin(S);
			S.Selection.Tool = tTool.Transform;
			return Begun;
		}
		
		var M = Model(S);
		var Box = M.Bounds()!.Value;
		var (U, V) = PlaneAxes(S.QuadView.Active);
		var Pivot = SnapPivot(M.Pivot);
		
		S.Selection.Transform = new()
		{
			Original = M,
			Source = M.Capture(),
			Handle = Handle,
			Pane = S.QuadView.Active,
			U = U,
			V = V,
			Min = Vector(Box.Min) - new Vector3(.5f),
			Max = Vector(Box.Max) + new Vector3(.5f),
			Pivot = Pivot,
			Start = MouseWorld(S, Pivot),
		};
		
		S.Selection.Error = "";
		TransformMotion(S);
		return true;
	}

	private static void TransformMotion(tWindowState S)
	{
		var T = S.Selection.Transform!;
		if (!S.Selection.MouseInside) { return; }
		var Current = MouseWorld(S, T.Pivot);
		var Delta = Current - T.Start;
		var H = T.Handle;
		T.Linear = Matrix4x4.Identity;
		T.Translation = Vector3.Zero;
		T.Anchor = T.Pivot;
		
		if (H.Kind == tHandleKind.Move)
		{
			Delta = SnapPivot(Delta);
			if (T.LockedAxis < 0 && Delta.LengthSquared() > 0) { T.LockedAxis = MathF.Abs(Delta[T.U]) >= MathF.Abs(Delta[T.V]) ? T.U : T.V; }
			if (S.ShiftDown && T.LockedAxis >= 0) { Delta[T.LockedAxis == T.U ? T.V : T.U] = 0; }
			T.Translation = Delta;
			T.Description = $"Move: X {Delta.X:+0;-0;0}  Y {Delta.Y:+0;-0;0}  Z {Delta.Z:+0;-0;0}";
		}
		else if (H.Kind == tHandleKind.Pivot)
		{
			T.Anchor = SnapPivot(T.Pivot + Delta);
			T.Description = $"Pivot: {T.Anchor.X:0}, {T.Anchor.Y:0}, {T.Anchor.Z:0}";
		}
		else if (H.Kind == tHandleKind.Rotate)
		{
			T.Angle = (MathF.Atan2(Current[T.V] - T.Pivot[T.V], Current[T.U] - T.Pivot[T.U]) - MathF.Atan2(T.Start[T.V] - T.Pivot[T.V], T.Start[T.U] - T.Pivot[T.U])) * 180 / MathF.PI;
			T.Angle = (T.Angle + 540) % 360 - 180;
			if (S.ShiftDown) { T.Angle = MathF.Round(T.Angle / 15) * 15; }
			var Radians = T.Angle * MathF.PI / 180;
			T.Linear = Matrix4x4.CreateFromAxisAngle(T.Pane == 0 ? Vector3.UnitZ : T.Pane == 1 ? -Vector3.UnitY : Vector3.UnitX, Radians);
			T.Description = $"Rotate {"ZYX"[T.Pane]}: {(T.Pane == 1 ? -T.Angle : T.Angle):0.##} deg | Shift: 15 deg";
		}
		else
		{
			T.Anchor = (T.Min + T.Max) / 2;
			if (H.U != 0) { T.Anchor[T.U] = H.U < 0 ? T.Max[T.U] : T.Min[T.U]; }
			if (H.V != 0) { T.Anchor[T.V] = H.V < 0 ? T.Max[T.V] : T.Min[T.V]; }
			if (S.AltDown) { T.Anchor = T.Pivot; }
			
			if (H.Kind == tHandleKind.Scale)
			{
				var Factors = Vector3.One;
				
				tReal32 Factor(tInt32 Axis, tInt32 Side)
				{
					var Edge = Side < 0 ? T.Min[Axis] : T.Max[Axis];
					var Length = T.Max[Axis] - T.Min[Axis];
					var Distance = Edge - T.Anchor[Axis];
					if (MathF.Abs(Distance) < .001f) { return 1; }
					return MathF.Max(1 / Length, MathF.Round((1 + Delta[Axis] / Distance) * Length) / Length);
				}
				
				if (H.U != 0) { Factors[T.U] = Factor(T.U, H.U); }
				if (H.V != 0) { Factors[T.V] = Factor(T.V, H.V); }
				
				if (S.ShiftDown)
				{
					var F = H.U == 0 ? Factors[T.V] : H.V == 0 ? Factors[T.U] : MathF.Abs(Factors[T.U] - 1) >= MathF.Abs(Factors[T.V] - 1) ? Factors[T.U] : Factors[T.V];
					F = MathF.Max(F, MathF.Max(1 / (T.Max[T.U] - T.Min[T.U]), 1 / (T.Max[T.V] - T.Min[T.V])));
					Factors[T.U] = Factors[T.V] = F;
				}
				
				T.Scale = Factors;
				T.Linear = Matrix4x4.CreateScale(Factors);
				var Dimensions = (T.Max - T.Min) * Factors;
				T.Description = $"Scale: X {Factors.X:0.##}  Y {Factors.Y:0.##}  Z {Factors.Z:0.##} | Size: {Dimensions.X:0.##} x {Dimensions.Y:0.##} x {Dimensions.Z:0.##} voxels";
			}
			else
			{
				T.ShearSource = H.U == 0 ? T.V : T.U;
				T.ShearTarget = H.U == 0 ? T.U : T.V;
				var Axis = T.ShearSource;
				var Distance = (H.U == 0 ? H.V < 0 : H.U < 0) ? T.Min[Axis] - T.Anchor[Axis] : T.Max[Axis] - T.Anchor[Axis];
				T.Factor = MathF.Abs(Distance) < .001f ? 0 : Delta[T.ShearTarget] / Distance;
				if (S.ShiftDown) { T.Factor = MathF.Tan(Math.Clamp(MathF.Round(MathF.Atan(T.Factor) * 12 / MathF.PI), -5, 5) * MathF.PI / 12); }
				T.Linear = ShearMatrix(T.ShearTarget, T.ShearSource, T.Factor);
				T.Description = $"Shear {"XYZ"[T.ShearTarget]} by {"XYZ"[Axis]}: {MathF.Atan(T.Factor) * 180 / MathF.PI:0.##} deg | Shift: 15 deg | Alt: pivot";
			}
		}
		
		try
		{
			var Parameters = (T.Linear, T.Translation, T.Anchor);
			if (T.LastPreview == Parameters) { return; }
			T.LastPreview = Parameters;
			var Preview = new tDocument(T.Source);
			
			switch (H.Kind)
			{
				case tHandleKind.Pivot: Preview.Pivot = T.Anchor;
				break;
				case tHandleKind.Rotate: Preview.RotateShears(T.Pane == 0 ? tAxis.Z : T.Pane == 1 ? tAxis.Y : tAxis.X, T.Pane == 1 ? -T.Angle : T.Angle, T.Pivot);
				break;
				case tHandleKind.Shear: Preview.ShearVoxels(T.ShearTarget, T.ShearSource, T.Factor, T.Anchor);
				break;
				default: Preview.Transform(T.Linear, T.Translation, T.Anchor);
				break;
			}
			
			Preview.Pivot = SnapPivot(Preview.Pivot);
			T.Preview = Preview;
			SetPreview(S, Preview);
			S.Selection.Error = "";
		}
		catch (ArgumentException Error)
		{
			T.Preview = null;
			SetPreview(S, T.Original);
			S.Selection.Error = Error.Message;
		}
	}

	private static Matrix4x4 ShearMatrix(tInt32 Target, tInt32 Source, tReal32 Factor)
	{
		var M = Matrix4x4.Identity;
		if (Source == 0 && Target == 1) { M.M12 = Factor; }
		if (Source == 0 && Target == 2) { M.M13 = Factor; }
		if (Source == 1 && Target == 0) { M.M21 = Factor; }
		if (Source == 1 && Target == 2) { M.M23 = Factor; }
		if (Source == 2 && Target == 0) { M.M31 = Factor; }
		if (Source == 2 && Target == 1) { M.M32 = Factor; }
		return M;
	}

	private static void SetPreview(tWindowState S, tDocument Model)
	{
		S.Selection.Model = Model;
		S.Editor.TargetBlock = Model.Original;
		S.Editor.RenderEnv.SpriteBuffer.Clear();
		S.Editor.RenderEnv.SpriteClips.Clear();
		S.Editor.RenderEnv.ShadowBuffer.Clear();
	}

	private static void EndTransform(tWindowState S, tBool Apply)
	{
		var T = S.Selection.Transform!;
		S.Selection.Transform = null;
		SetPreview(S, T.Original);
		var Valid = Apply && S.Selection.Error.Length == 0 && T.Preview != null;
		S.Selection.Error = "";
		if (!Valid) { return; }
		if (T.Handle.Kind == tHandleKind.Pivot) { T.Original.Pivot = T.Preview!.Pivot; Changed(S); return; }
		var Snapshot = T.Preview!.Capture();
		Execute(S, M => { M.Restore(Snapshot); return new(tChange.Geometry, M.SelectedCount, M.Edge, M.Version); });
	}

	internal static void ResetPivot(tWindowState S)
	{
		if (!HasSelection(S)) { return; }
		mVoxelPointer.Cancel(S);
		var M = Model(S);
		var B = M.Bounds()!.Value;
		M.Pivot = SnapPivot((Vector(B.Min) + Vector(B.Max)) / 2);
		Changed(S);
	}

	internal static tText TransformHint(tWindowState S) => S.Selection.Transform is { } T ? T.Description : HitTransform(S).Kind switch
	{
		tHandleKind.Scale => "Scale | Shift: proportions | Alt: pivot",
		tHandleKind.Rotate => "Rotate | Shift: 15 degrees",
		tHandleKind.Shear => "Shear | Shift: 15 degrees | Alt: pivot",
		tHandleKind.Pivot => "Move pivot | Voxel grid",
		tHandleKind.Move => "Move selection | Shift: one axis",
		_ => "Corners/edges: scale | Outside corners: rotate | Ctrl+edge: shear",
	};
}