using System;
using System.Collections.Generic;
using static mV3;
using static mVoxelRenderer;

// Integer, bounded 2D operations on a single voxel plane. No UI or renderer.
public static class mVoxelPlaneEditing
{
	public enum tShape { Brush, Line, Rectangle, Ellipse, Fill }
	public static tInt32 Axis(tInt32 aView) => aView switch { 0 => 2, 1 => 1, 2 => 0, _ => throw new ArgumentOutOfRangeException(nameof(aView)) };
	public static tInt32 Component(tV3 aPoint, tInt32 aAxis) => aAxis == 0 ? aPoint.X : aAxis == 1 ? aPoint.Y : aPoint.Z;
	public static tV3 With(tV3 aPoint, tInt32 aAxis, tInt32 aValue) => aAxis == 0 ? V3(aValue, aPoint.Y, aPoint.Z) : aAxis == 1 ? V3(aPoint.X, aValue, aPoint.Z) : V3(aPoint.X, aPoint.Y, aValue);
	public static HashSet<tV3> Points(tInt32 aView, tInt32 aPlane, tV3 aStart, tV3 aEnd, tShape aShape, tInt32 aWidth, tBool aFilled, tInt32 aEdge)
	{
		mVoxelSprite.ValidateSize(V3(aEdge));
		var Axis = mVoxelPlaneEditing.Axis(aView);
		if (!Enum.IsDefined(aShape) || aShape == tShape.Fill || aWidth < 1 || aWidth > 33 || aWidth % 2 == 0) { throw new ArgumentException("Invalid plane drawing tool."); }
		if (aStart.Abs().Max() > 16384 || aEnd.Abs().Max() > 16384) { throw new ArgumentException("Drawing coordinates exceed the supported range."); }
		var U = aView == 2 ? 1 : 0;
		var V = aView == 0 ? 1 : 2;
		var X0 = Component(aStart, U);
		var Y0 = Component(aStart, V);
		var X1 = Component(aEnd, U);
		var Y1 = Component(aEnd, V);
		var Result = new HashSet<tV3>();
		var Low = -aEdge / 2;
		var High = aEdge - aEdge / 2 - 1;
		if (aPlane < Low || aPlane > High) { return Result; }
		
		void Add(tInt32 X, tInt32 Y)
		{
			if (X < Low || X > High || Y < Low || Y > High) { return; }
			Result.Add(With(With(With(V3(), Axis, aPlane), U, X), V, Y));
		}
		
		if (aShape is tShape.Brush or tShape.Line)
		{
			var DX = Math.Abs(X1 - X0);
			var DY = -Math.Abs(Y1 - Y0);
			var SX = X0 < X1 ? 1 : -1;
			var SY = Y0 < Y1 ? 1 : -1;
			var Error = DX + DY;
			var Radius = (aWidth - 1) / 2;
			
			while (true)
			{
				for (var Y = -Radius; Y <= Radius; Y++) for (var X = -Radius; X <= Radius; X++) { if (X * X + Y * Y <= Radius * Radius) { Add(X0 + X, Y0 + Y); } }
				if (X0 == X1 && Y0 == Y1) { break; }
				var Twice = 2 * Error;
				if (Twice >= DY) { Error += DY; X0 += SX; }
				if (Twice <= DX) { Error += DX; Y0 += SY; }
			}
			
			return Result;
		}
		
		var Left = Math.Min(X0, X1);
		var Right = Math.Max(X0, X1);
		var Bottom = Math.Min(Y0, Y1);
		var Top = Math.Max(Y0, Y1);
		
		bool Ellipse(int X, int Y)
		{
			var RX = (Right - Left + 1) / 2.0;
			var RY = (Top - Bottom + 1) / 2.0;
			var PX = (X - (Left + Right) / 2.0) / RX;
			var PY = (Y - (Bottom + Top) / 2.0) / RY;
			return PX * PX + PY * PY <= 1.0000001;
		}
		
		for (var Y = Math.Max(Low, Bottom); Y <= Math.Min(High, Top); Y++)
		for (var X = Math.Max(Low, Left); X <= Math.Min(High, Right); X++)
		{
			if (aShape == tShape.Rectangle ? aFilled || X == Left || X == Right || Y == Bottom || Y == Top : Ellipse(X, Y) && (aFilled || !Ellipse(X - 1, Y) || !Ellipse(X + 1, Y) || !Ellipse(X, Y - 1) || !Ellipse(X, Y + 1))) { Add(X, Y); }
		}
		
		return Result;
	}
	public static HashSet<tV3> Flood(tColor[,,] aGrid, tInt32 aView, tV3 aStart)
	{
		mVoxelSprite.ValidateSize(aGrid.GetSize());
		var Axis = mVoxelPlaneEditing.Axis(aView);
		var Edge = aGrid.GetLength(0);
		var Result = new HashSet<tV3>();
		var Queue = new Queue<tV3>();
		var Start = aStart + V3(Edge / 2);
		if (!Start.IsInRange(V3(), V3(Edge - 1))) { return Result; }
		var Target = aGrid[Start.X, Start.Y, Start.Z];
		Queue.Enqueue(aStart);
		Result.Add(aStart);
		var U = aView == 2 ? V3(0, 1, 0) : V3(1, 0, 0);
		var V = aView == 0 ? V3(0, 1, 0) : V3(0, 0, 1);
		var Directions = new[] { U, -U, V, -V };
		
		while (Queue.TryDequeue(out var P))
		{
			foreach (var D in Directions)
			{
				var Next = P + D;
				var I = Next + V3(Edge / 2);
				if (I.IsInRange(V3(), V3(Edge - 1)) && aGrid[I.X, I.Y, I.Z] == Target && Result.Add(Next)) { Queue.Enqueue(Next); }
			}
		}
		
		return Result;
	}
}