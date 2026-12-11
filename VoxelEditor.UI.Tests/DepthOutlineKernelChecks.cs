using System;
using System.Linq;
using static mM3x3;
using static mV2;
using static mV3;
using static mVoxelRenderer;

internal static class DepthOutlineKernelChecks
{
	internal static tInt32 Run()
	{
		var Checks = 0;
		var Canvas = CreateSprite(V2(41, 17));
		
		for (var X = 0; X < 41; X++)
		for (var Y = 0; Y < 17; Y++) { Canvas.Color[X, Y] = RGB(4, 4, 4); }
		
		tInt32 Coverage(tInt32 X, tInt32 Radius = 2048, tCamera Camera = default) => mDepthOutlines.Coverage256(Canvas, X, 8, 4, Radius, Camera);
		
		void SetGap(tInt16 Gap)
		{
			for (var X = 0; X < 41; X++)
			for (var Y = 0; Y < 17; Y++) { Canvas.Deep[X, Y] = X < 20 ? (tInt16)0 : Gap; }
		}

		Check(mDepthOutlines.Radius256(4, 1) == 256 && mDepthOutlines.Radius256(12, 1) == 768 && mDepthOutlines.Radius256(36, 1) == 2048, "Outline radius must grow with voxel zoom and stop at eight render pixels.");
		Check(mDepthOutlines.Radius256(400, 1) == 2048 && mDepthOutlines.Radius256(12, 3) == 256, "Outline radius ignored its cap or the coarse overview sampling step.");
		SetGap(16);
		Check(Enumerable.Range(9, 11).All(X => Coverage(X) == 256) && Coverage(8) is > 0 and < 256 && Coverage(7) == 0, "A deep step must have a thick foreground line within its radius.");
		Check(Enumerable.Range(20, 12).All(X => Coverage(X) == 0), "The line spilled onto the rear surface.");
		Check(Coverage(19, 256) == 256 && Coverage(18, 256) == 150 && Coverage(18, 384) == 256, "The nearest diagonal and axial samples must retain their distance weights.");
		Check(Coverage(17, 256) == 0 && Coverage(17, 384) == 68, "Fractional zoom must blend the outer line pixel without width jumps.");
		var Deep = Enumerable.Range(0, 20).Count(X => Coverage(X) > 0);
		SetGap(8);
		Check(Coverage(19, 256) == 256 && Coverage(18, 256) == 0, "A depth step must reach the nearest diagonal before it triggers the longer axial tap.");
		SetGap(12);
		Check(Coverage(18, 256) is > 0 and < 150, "A longer axial tap must fade in before reaching full strength.");
		SetGap(4);
		var Near = Enumerable.Range(0, 20).Count(X => Coverage(X) > 0);
		var NearAlpha = Coverage(19);
		Check(Near > 0 && Near < Deep && NearAlpha is > 0 and < 256 && Coverage(14) == 0, "A nearby rear object must make the line thinner and fainter.");
		SetGap(3);
		Check(Coverage(19) > 0 && Coverage(19) < NearAlpha, "Sub-voxel depth changes must fade continuously before reaching the low limit.");
		SetGap(2);
		Check(Enumerable.Range(0, 41).All(X => Coverage(X) == 0), "Raster-scale depth noise below the low limit must disappear.");

		for (var X = 0; X < Canvas.Size.X; X++)
		for (var Y = 0; Y < Canvas.Size.Y; Y++) { Canvas.Deep[X, Y] = (tInt16)(X * 2); }

		Check(Enumerable.Range(0, Canvas.Size.X).All(X => Coverage(X, 256) == 0), "The two-pixel axial tap outlined a continuous slope.");
		SetGap(0);
		Check(Enumerable.Range(0, 41).All(X => Coverage(X) == 0), "Flat interiors or the clipped canvas border acquired outlines.");
		Canvas.Color[20, 8] = default;
		Check(Coverage(18) == 256 && Coverage(19) == 0 && Coverage(20) == 0, "Silhouettes must use the center pixel's parity and leave empty background untouched.");
		Check(mDepthOutlines.Coverage256(Canvas, 18, 8, 4, 2048, default, V2(18, 8)) == 0, "The cursor overlay was darkened.");
		Check(mDepthOutlines.Darken(0xff808080, 0) == 0xff808080 && mDepthOutlines.Darken(0xff808080, 128) < 0xff808080 && mDepthOutlines.Darken(0xff808080, 128) > mDepthOutlines.Darken(0xff808080, 256), "Coverage must blend the shaded color without an alpha step.");

		for (var X = 0; X < Canvas.Size.X; X++)
		{
			for (var Y = 0; Y < Canvas.Size.Y; Y++)
			{
				var Foreground = X < 20 && ((X + Y) & 1) == 0;
				Canvas.Color[X, Y] = RGB(4, 4, 4).WithTransparency(Foreground);
				Canvas.Deep[X, Y] = Foreground ? (tInt16)0 : (tInt16)16;
			}
		}

		Check(Coverage(6) == 0, "Checkerboard holes must not outline the interior of a transparent surface.");
		Check(Coverage(18, 256) == 150, "The silhouette of a transparent surface must retain its axial sample.");
		Canvas.Deep[12, 9] = 24;
		Check(Coverage(11, 256) == 256, "An opaque pixel in a checkerboard hole must retain its own depth outline.");

		var (Inverse, Determinant) = M3x3(V3(3, 3, 0), V3(-2, 2, 3), V3(-4, 4, -3)).Inverse();
		var Camera = new tCamera { InvM = Inverse, Det = Determinant };

		for (var X = 0; X < Canvas.Size.X; X++)
		for (var Y = 0; Y < Canvas.Size.Y; Y++)
		{
			Canvas.Color[X, Y] = RGB(4, 4, 4);
			Canvas.Normal[X, Y] = (127, 0);
			Canvas.Deep[X, Y] = (tInt16)(X * 2 - Y + ((X + Y) % 3 == 0 ? 1 : 0));
		}

		Check(Enumerable.Range(0, Canvas.Size.X).All(X => Coverage(X, Camera: Camera) == 0), "A sloped wall with raster quantization attracted an outline.");
		
		for (var X = 20; X < Canvas.Size.X; X++)
		for (var Y = 0; Y < Canvas.Size.Y; Y++) { Canvas.Deep[X, Y] += 12; }

		Check(Coverage(19, 256, Camera) == 256 && Coverage(20, 256, Camera) == 0, "A depth step between parallel faces lost its foreground outline.");
		return Checks;
		void Check(tBool Value, tText Message) { if (!Value) { throw new Exception(Message); } Checks++; }
	}
}