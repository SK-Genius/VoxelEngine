using System;
using static mV2;
using static mV3;
using static mVoxelRenderer;

// Screen-resolution layer presentation. The GPU implements the same mapping
// directly from the two original voxel sources; no derived source is uploaded.
public static class mVoxelPlaneRaster
{
	public static tInt32 C(tV3 aPoint, tInt32 aAxis) => aAxis == 0 ? aPoint.X : aAxis == 1 ? aPoint.Y : aPoint.Z;
	public static tInt32 RowAxis(tV3 aRow) => aRow.X != 0 ? 0 : aRow.Y != 0 ? 1 : 2;
	public static tV3 Cell(tCamera aCamera, tV2 aCanvas, tReal64 aX, tReal64 aY, tV3 aCenter, tInt32 aAxis, tInt32 aPlane)
	{
		var U = RowAxis(aCamera.M.X);
		var V = RowAxis(aCamera.M.Y);
		var X = (tInt32)Math.Floor((aX * aCamera.Step - (aCanvas.X * aCamera.Step / 2)) / C(aCamera.M.X, U) + .5) + C(aCenter, U);
		var Y = (tInt32)Math.Floor((aY * aCamera.Step - (aCanvas.Y * aCamera.Step / 2)) / C(aCamera.M.Y, V) + .5) + C(aCenter, V);
		return V3(U == 0 ? X : V == 0 ? Y : aPlane, U == 1 ? X : V == 1 ? Y : aPlane, U == 2 ? X : V == 2 ? Y : aPlane);
	}
	public static tBool Ghost(tInt32 aScreenX, tInt32 aScreenY) => (aScreenX & 1) == 1 && (aScreenY & 1) == 0;
	public static tColor Sample(tColor[,,] aOriginal, tColor[,,]? aSelected, tV3 aPoint)
	{
		var I = aPoint + aOriginal.GetSize() / 2;
		if (!I.IsInRange(V3(), aOriginal.GetSize() - V3(1))) { return default; }
		return aSelected != null && !aSelected[I.X, I.Y, I.Z].IsEmpty() ? aSelected[I.X, I.Y, I.Z] : aOriginal[I.X, I.Y, I.Z];
	}
	public static tInt32 Pixel(tColor[,,] aOriginal, tColor[,,]? aSelected, tCamera aCamera, tV2 aCanvas, tReal64 aZoom, tV2 aView, tV2 aOutput, tV2 aOrigin, tV3 aCenter, tInt32 aAxis, tInt32 aPlane, tInt32 aX, tInt32 aY, tInt32 aBackground = -1)
	{
		var X = ((aX + .5) * aView.X / aOutput.X - (aView.X - aCanvas.X * aZoom) / 2) / aZoom - .5;
		var Y = ((aY + .5) * aView.Y / aOutput.Y - (aView.Y - aCanvas.Y * aZoom) / 2) / aZoom - .5;
		var P = Cell(aCamera, aCanvas, X, Y, aCenter, aAxis, aPlane);
		var U = RowAxis(aCamera.M.X);
		var V = RowAxis(aCamera.M.Y);
		var EdgeSize = aOriginal.GetLength(0);
		if (C(P, U) < -EdgeSize / 2 || C(P, U) >= EdgeSize - EdgeSize / 2 || C(P, V) < -EdgeSize / 2 || C(P, V) >= EdgeSize - EdgeSize / 2) { return aBackground; }
		var Color = Sample(aOriginal, aSelected, P);
		
		if (Color.IsEmpty() && Ghost(aOrigin.X + aX, aOrigin.Y + aOutput.Y - 1 - aY))
		{
			var Edge = aOriginal.GetLength(0);
			var Sign = Math.Sign(C(aCamera.M.Z, aAxis));
			
			for (var N = 0; N < Edge; N++)
			{
				var D = Sign < 0 ? Edge - 1 - N : N;
				var Q = aAxis == 0 ? V3(D - Edge / 2, P.Y, P.Z) : aAxis == 1 ? V3(P.X, D - Edge / 2, P.Z) : V3(P.X, P.Y, D - Edge / 2);
				if (C(Q, aAxis) == aPlane) { continue; }
				Color = Sample(aOriginal, aSelected, Q);
				if (!Color.IsEmpty()) { break; }
			}
		}
		
		if (Color.IsEmpty()) { return aBackground; }
		var Value = Color.Value & 127;
		var Colors = CustomColors(aOriginal);
		Value = Value == 126 ? Colors.First.Value : Value == 127 ? Colors.Second.Value : Value;
		var Index = Value - 1;
		return unchecked((tInt32)0xff000000) | ((Index / 25 % 5) * 63 << 16) | ((Index / 5 % 5) * 63 << 8) | ((Index % 5) * 63);
	}
}