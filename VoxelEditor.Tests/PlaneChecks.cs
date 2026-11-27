using System;
using System.Linq;
using static mV3;
using static mVoxelRenderer;
using static mVoxelPlaneEditing;

internal static class PlaneChecks
{
	internal static int Run()
	{
		var Checks = 0;
		void Check(bool Value, string Message) { if (!Value) { throw new Exception(Message); } Checks++; }
		
		foreach (var View in new[] { 0, 1, 2 })
		{
			var A = Axis(View);
			var U = View == 2 ? 1 : 0;
			var V = View == 0 ? 1 : 2;
			var Start = With(With(With(V3(), A, -1), U, -2), V, -2);
			var End = With(With(Start, U, 2), V, 2);
			
			foreach (var Shape in new[] { tShape.Brush, tShape.Line, tShape.Rectangle, tShape.Ellipse })
			foreach (var Filled in new[] { false, true })
			{
				var Points = mVoxelPlaneEditing.Points(View, -1, Start, End, Shape, 1, Filled, 8);
				Check(Points.Count > 0 && Points.All(P => Component(P, A) == -1 && P.IsInRange(V3(-4), V3(3))), "A shape left its selected plane or cube.");
				if (Shape == tShape.Line || Shape == tShape.Brush) { Check(Points.Count == 5 && Points.Contains(Start) && Points.Contains(End), "The line has gaps or misses endpoints."); }
				if (Shape == tShape.Rectangle) { Check(Points.Count == (Filled ? 25 : 16), "Rectangle rasterization differs."); }
			}
			
			var Clipped = mVoxelPlaneEditing.Points(View, -1, Start, With(With(End, U, 9), V, 9), tShape.Rectangle, 1, true, 8);
			Check(Clipped.Count == 36, "Shapes were not bounded without growing the cube.");
			var Grid = mVoxelSprite.Create(8);
			var Fill = Flood(Grid, View, Start);
			Check(Fill.Count == 64 && Fill.All(P => Component(P, A) == -1), "Flood fill spilled across planes.");
			foreach (var P in Fill.Where(P => Component(P, U) == 0)) { var I = P + V3(4); Grid[I.X, I.Y, I.Z] = RGB(4, 1, 2); }
			Check(Flood(Grid, View, Start).Count == 32, "Flood fill crossed a barrier.");
			Check(Flood(Grid, View, With(Start, A, 20)).Count == 0, "Out-of-range flood fill was accepted.");
		}
		
		Check(mVoxelPlaneRaster.Ghost(1, 0) && !mVoxelPlaneRaster.Ghost(0, 0) && !mVoxelPlaneRaster.Ghost(0, 1) && !mVoxelPlaneRaster.Ghost(1, 1), "The 25% pattern is not 0 1 / 0 0.");
		return Checks;
	}
}