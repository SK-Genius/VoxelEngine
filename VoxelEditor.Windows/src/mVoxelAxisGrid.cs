using System;
using System.Collections.Immutable;
using System.Linq;
using ImGUI.SDL3;
using static mV2;
using static mV3;
using static mVoxelRenderer;

// View geometry only. The overlay shares the voxel projection and never
// changes renderer buffers, picking, selection or document history.
internal static class mVoxelAxisGrid
{
	internal static ImmutableArray<mUICommands.tDraw> Overlay(tInt32 aView, tCamera aCamera, tV2 aCanvas, tReal32 aZoom, tV2 aSize, tV3 aCenter, tInt32 aEdge, mVoxelMetrics.tMetrics aMetrics)
	=> Overlay(aView, aCamera, aCanvas, aZoom, aSize, aCenter, V3(aEdge), aMetrics);
	internal static ImmutableArray<mUICommands.tDraw> Overlay(tInt32 aView, tCamera aCamera, tV2 aCanvas, tReal32 aZoom, tV2 aSize, tV3 aCenter, tV3 aDimensions, mVoxelMetrics.tMetrics aMetrics, tV3? aColor = null)
	{
		if (aView is < 0 or > 2 || aCanvas.X <= 0 || aCanvas.Y <= 0 || aZoom <= 0) { return []; }
		var Lines = ImmutableArray.CreateBuilder<mUICommands.tDraw>();
		Axis(aCamera.M.X, true);
		Axis(aCamera.M.Y, false);
		return [new mUICommands.tDrawGroup(default, (aSize.X, aSize.Y), new("voxel-grid-" + aView), Lines.ToImmutable())];

		void Axis(tV3 Row, tBool Horizontal)
		{
			var Values = new[] { Row.X, Row.Y, Row.Z };
			if (Values.Count(V => V != 0) != 1) { return; }
			var AxisIndex = Array.FindIndex(Values, V => V != 0);
			var Center = AxisIndex == 0 ? aCenter.X : AxisIndex == 1 ? aCenter.Y : aCenter.Z;
			var Extent = Horizontal ? aSize.X : aSize.Y;
			var CanvasExtent = Horizontal ? aCanvas.X : aCanvas.Y;
			var Scale = (tReal64)Values[AxisIndex] * aZoom / aCamera.Step * (Horizontal ? 1 : -1);
			var ProjectionOrigin = ((tInt64)CanvasExtent * aCamera.Step / 2) / (tReal64)aCamera.Step;
			var Origin = (Extent - CanvasExtent * aZoom) / 2 + (Horizontal ? ProjectionOrigin + .5 : CanvasExtent - ProjectionOrigin - .5) * aZoom;
			// Voxel centers are integers relative to floor(edge/2). Count the
			// subdivisions from the first cell boundary of the current raster.
			var AxisSize = AxisIndex == 0 ? aDimensions.X : AxisIndex == 1 ? aDimensions.Y : aDimensions.Z;
			var FirstBoundary = -AxisSize / 2 - .5;
			var BoundaryOrigin = Origin + (FirstBoundary - Center) * Scale;
			var Low = Math.Min(-BoundaryOrigin / Scale, (Extent - BoundaryOrigin) / Scale);
			var High = Math.Max(-BoundaryOrigin / Scale, (Extent - BoundaryOrigin) / Scale);
			
			foreach (var Tier in new[] { 0, 1, 2 })
			{
				var Period = Tier == 0 ? 1 : Tier == 1 ? aMetrics.Substep : aMetrics.Meter;
				var Width = Tier + 1;
				if (Period <= 0 || Math.Abs(Scale) * Period < Width * 4) { continue; }
				var Alpha = Tier == 0 ? (tNat8)32 : Tier == 1 ? (tNat8)72 : (tNat8)112;
				
				for (var N = (tInt64)Math.Ceiling(Low / Period); N <= (tInt64)Math.Floor(High / Period); N++)
				{
					var Cell = N * Period;
					if (Tier < 2 && aMetrics.Meter > 0 && Cell % aMetrics.Meter == 0 || Tier == 0 && aMetrics.Substep > 0 && Cell % aMetrics.Substep == 0) { continue; }
					var Position = BoundaryOrigin + Cell * Scale;
					var Start = (tReal32)Math.Max(0, Position - Width / 2f);
					var End = (tReal32)Math.Min(Extent, Position + Width / 2f);
					if (End <= Start) { continue; }
					Lines.Add(new mUICommands.tFillRect(Horizontal ? (Start, 0) : (0, Start), Horizontal ? (End - Start, aSize.Y) : (aSize.X, End - Start), new((tNat8)(aColor?.X ?? 38), (tNat8)(aColor?.Y ?? 54), (tNat8)(aColor?.Z ?? 70), Alpha)));
				}
			}
		}
	}
}