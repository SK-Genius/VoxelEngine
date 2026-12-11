using System;
using static mV2;
using static mV3;
using static mVoxelRenderer;

// Presentation only: neither depth, picking nor the voxel source is modified.
public static class mDepthOutlines
{
	public static tInt32 Threshold(tCamera aCamera) => Math.Max(1, (tInt32)MathF.Round(aCamera.M.Z.Abs().Max() * aCamera.SampleSpacing));

	// Fixed-point pixels keep coverage and blending identical on CPU and GPU.
	public static tInt32 Radius256(tInt32 aScale, tInt32 aStep) => Math.Clamp(aScale * 64 / Math.Max(1, aStep), 256, 2048);

	public static tInt32 Coverage256(tSprite aSprite, tInt32 aX, tInt32 aY, tInt32 aThreshold, tInt32 aRadius256, tCamera aCamera, tV2? aCursor = null)
	{
		// The software editor draws its cursor into the canvas before shading.
		if (
			aCursor is { } Cursor && Cursor.IsInRange(V2(5), aSprite.Size - V2(6))
			&& (aX == Cursor.X && Math.Abs(aY - Cursor.Y) <= 5 || aY == Cursor.Y && Math.Abs(aX - Cursor.X) <= 5)
		)
		{
			return 0;
		}
		
		var Depth = aSprite.Deep[aX, aY];
		if (aThreshold <= 0 || Depth == tInt16.MaxValue || aSprite.Color[aX, aY].IsEmpty()) { return 0; }
		var Radius = Math.Clamp(aRadius256, 256, 2048);
		var Limit = (Radius + 255) / 256;
		var Coverage = 0;
		var Normal = aSprite.Normal[aX, aY];
		
		var Plane = Normal switch
		{
			(127 or -127, 0) => aCamera.InvM.X,
			(0, 127 or -127) => aCamera.InvM.Y,
			(0, 0) => aCamera.InvM.Z,
			_ => V3(),
		};

		if (Plane.Z < 0) { Plane = -Plane; }
		var Projected = aCamera.SampleOffset(V2(aX, aY));

		for (var Y = -Limit; Y <= Limit; Y++)
		{
			for (var X = -Limit; X <= Limit; X++)
			{
				// Rotate the sampling grid onto the center pixel's checkerboard parity.
				var Distance = (tInt32)Math.Sqrt((X * X + Y * Y) * 65536);
				var U = aX + X + Y;
				var V = aY + X - Y;
				if (Distance == 0 || Distance >= Radius + 256 || U < 0 || V < 0 || U >= aSprite.Size.X || V >= aSprite.Size.Y) { continue; }
				
				var OtherDepth = aSprite.Deep[U, V];
				var Strength = 256;

				if (!aSprite.Color[U, V].IsEmpty() && OtherDepth != tInt16.MaxValue)
				{
					var Delta = OtherDepth - Depth;

					// Subtract the depth change of a continuous axis-aligned face
					// at the two sample locations before testing for a depth step.
					if (Plane.Z != 0 && Normal == aSprite.Normal[U, V])
					{
						var Offset = aCamera.SampleOffset(V2(U, V)) - Projected;
						var Slope = Plane.X * Offset.X + Plane.Y * Offset.Y;
						Delta += (Slope + Math.Sign(Slope) * (Plane.Z / 2)) / Plane.Z;
					}

					var Tolerance = Math.Abs(X) + Math.Abs(Y) == 1 ? aThreshold : aThreshold * 2;
					Strength = Math.Clamp((Delta * 2 - Tolerance) * 256 / (Tolerance * 3), 0, 256);
				}
				
				var Width = Radius * Strength / 256;
				var Amount = Strength * Math.Clamp(Width + 256 - Distance, 0, 256) / 256;
				Coverage = Math.Max(Coverage, Amount);
				if (Coverage == 256) { return Coverage; }
			}
		}

		return Coverage;
	}

	public static tNat32 Darken(tNat32 aColor, tInt32 aCoverage256)
	{
		var Factor = (tNat32)(256 - 160 * Math.Clamp(aCoverage256, 0, 256) / 256);
		
		return 0xff000000u | ((((aColor >> 16) & 255) * Factor >> 8) << 16)
		| ((((aColor >> 8) & 255) * Factor >> 8) << 8) | ((aColor & 255) * Factor >> 8);
	}
}