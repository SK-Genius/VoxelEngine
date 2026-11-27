using System;
using System.Linq;
using static mV2;
using static mVoxelRenderer;

internal static class DepthOutlineKernelChecks
{
	internal static tInt32 Run()
	{
		var Checks = 0;
		var Canvas = CreateSprite(V2(41, 17));
		
		for (var X = 0; X < 41; X++)
		for (var Y = 0; Y < 17; Y++) { Canvas.Color[X, Y] = RGB(4, 4, 4); }
		
		tInt32 Coverage(tInt32 X, tInt32 Radius = 2048) => mDepthOutlines.Coverage256(Canvas, X, 8, 4, Radius);
		
		void SetGap(tInt16 Gap)
		{
			for (var X = 0; X < 41; X++)
			for (var Y = 0; Y < 17; Y++) { Canvas.Deep[X, Y] = X < 20 ? (tInt16)0 : Gap; }
		}

		Check(mDepthOutlines.Radius256(4, 1) == 256 && mDepthOutlines.Radius256(12, 1) == 768 && mDepthOutlines.Radius256(36, 1) == 2048, "Outline radius must grow with voxel zoom and stop at eight render pixels.");
		Check(mDepthOutlines.Radius256(400, 1) == 2048 && mDepthOutlines.Radius256(12, 3) == 256, "Outline radius ignored its cap or the coarse overview sampling step.");
		SetGap(8);
		Check(Enumerable.Range(12, 8).All(X => Coverage(X) == 256) && Coverage(11) == 0, "A deep step must have a thick foreground line within its radius.");
		Check(Enumerable.Range(20, 12).All(X => Coverage(X) == 0), "The line spilled onto the rear surface.");
		Check(Coverage(19, 256) == 256 && Coverage(18, 256) == 0 && Coverage(18, 384) == 128, "Fractional zoom must blend the outer line pixel without width jumps.");
		var Deep = Enumerable.Range(0, 20).Count(X => Coverage(X) > 0);
		SetGap(4);
		var Near = Enumerable.Range(0, 20).Count(X => Coverage(X) > 0);
		var NearAlpha = Coverage(19);
		Check(Near > 0 && Near < Deep && NearAlpha is > 0 and < 256 && Coverage(16) == 0, "A nearby rear object must make the line thinner and fainter.");
		SetGap(3);
		Check(Coverage(19) > 0 && Coverage(19) < NearAlpha, "Sub-voxel depth changes must fade continuously before reaching the low limit.");
		SetGap(2);
		Check(Enumerable.Range(0, 41).All(X => Coverage(X) == 0), "Raster-scale depth noise below the low limit must disappear.");
		SetGap(0);
		Check(Enumerable.Range(0, 41).All(X => Coverage(X) == 0), "Flat interiors or the clipped canvas border acquired outlines.");
		Canvas.Color[20, 8] = default;
		Check(Coverage(19) == 256 && Coverage(20) == 0, "Silhouettes must be strong while empty background pixels remain untouched.");
		Check(mDepthOutlines.Coverage256(Canvas, 19, 8, 4, 2048, V2(19, 8)) == 0, "The cursor overlay was darkened.");
		Check(mDepthOutlines.Darken(0xff808080, 0) == 0xff808080 && mDepthOutlines.Darken(0xff808080, 128) < 0xff808080 && mDepthOutlines.Darken(0xff808080, 128) > mDepthOutlines.Darken(0xff808080, 256), "Coverage must blend the shaded color without an alpha step.");
		return Checks;
		void Check(tBool Value, tText Message) { if (!Value) { throw new Exception(Message); } Checks++; }
	}
}