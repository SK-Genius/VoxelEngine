using System;
using static mV2;
using static mV3;

public static partial class mVoxelRenderer
{
	public enum tShadowMode
	{
		Off,
		Hard,
		Soft,
	}

	// Nine equal samples in the receiver's tangent plane, at one-voxel spacing.
	// aPosition already includes the existing normal bias for object surfaces.
	public static tInt32 SurfaceShadowOcclusion(
		tShadow aShadow,
		tV3 aLight,
		tV3 aPosition,
		tV3 aNormal,
		tInt32 aThreshold = 0
	)
	{
		if (aShadow.Mode == tShadowMode.Off || aShadow.Size == V2() || aLight.Abs().Max() == 0)
		{
			return 0;
		}
		
		var Axes = (aNormal.X != 0 ? 1 : 0) + (aNormal.Y != 0 ? 1 : 0) + (aNormal.Z != 0 ? 1 : 0);

		if (Axes <= 1)
		{
			var U = aNormal.X != 0 ? V3(0, 1, 0) : V3(1, 0, 0);
			var V = aNormal.Z != 0 ? V3(0, 1, 0) : V3(0, 0, 1);
			var Count = 0;

			for (var Y = -1; Y <= 1; Y += 1)
			{
				for (var X = -1; X <= 1; X += 1)
				{
					if (ShadowDistance(aShadow, aLight, aPosition + U * X + V * Y) < aThreshold)
					{
						Count += 1;
					}
				}
			}

			return Count;
		}

		var N = Unit(new(aNormal.X, aNormal.Y, aNormal.Z));
		var Reference = Math.Abs(N.Z) < .9 ? new tShadowVector(0, 0, 1) : new tShadowVector(0, 1, 0);
		var Tangent = Unit(Cross(Reference, N));
		var Bitangent = Unit(Cross(N, Tangent));
		var P = aPosition + aShadow.Origin;
		var Total = 0;

		for (var Y = -1; Y <= 1; Y += 1)
		{
			for (var X = -1; X <= 1; X += 1)
			{
				var Delta = Tangent * X + Bitangent * Y;
				var Sample = ProjectSurfaceShadow(aLight, new(P.X + Delta.X, P.Y + Delta.Y, P.Z + Delta.Z));
				var UV = V2(Sample.X, Sample.Y) + (aShadow.Size >> 1) + aShadow.Offset;
				
				if (!UV.IsInRange(V2(), aShadow.Size - V2(1)))
				{
					continue;
				}
				
				var Depth = aShadow.Deep[UV.X, UV.Y];
				
				if (Depth != tInt16.MaxValue && Depth - Sample.Z < aThreshold - 1e-5)
				{
					Total += 1;
				}
			}
		}

		return Total;
	}

	private readonly record struct tShadowVector(tReal64 X, tReal64 Y, tReal64 Z)
	{
		public static tShadowVector operator +(tShadowVector a, tShadowVector b) =>
		new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);

		public static tShadowVector operator *(tShadowVector a, tReal64 b) => new(a.X * b, a.Y * b, a.Z * b);
	}

	private static tReal64 Dot(tShadowVector a, tShadowVector b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

	private static tShadowVector Cross(tShadowVector a, tShadowVector b) =>
	new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

	private static tShadowVector Unit(tShadowVector a) => a * (1 / Math.Sqrt(Dot(a, a)));

	private static tInt32 SurfaceShadowFloor(tReal64 aValue)
	{
		// Match the GPU receiver-plane tolerance at fractional sample boundaries.
		var Nearest = Math.Round(aValue);
		return (tInt32)(Math.Abs(aValue - Nearest) < 1e-5 ? Nearest : Math.Floor(aValue));
	}

	private static (tInt32 X, tInt32 Y, tReal64 Z) ProjectSurfaceShadow(tV3 aLight, tShadowVector p)
	{
		var (Axis, Sign) = GetMainAxis(aLight);

		return Axis switch
		{
			tAxis.X => (
				-Sign * SurfaceShadowFloor(p.Z + aLight.Z * p.X / aLight.X),
				SurfaceShadowFloor(-p.Y + aLight.Y * p.X / aLight.X),
				-Sign * p.X
			),
			tAxis.Y => (
				-SurfaceShadowFloor(-p.X + aLight.X * p.Y / aLight.Y),
				Sign * SurfaceShadowFloor(p.Z + aLight.Z * p.Y / aLight.Y),
				-Sign * p.Y
			),
			_ => (
				-SurfaceShadowFloor(p.X + aLight.X * p.Z / aLight.Z),
				Sign * SurfaceShadowFloor(p.Y + aLight.Y * p.Z / aLight.Z),
				Sign * p.Z
			),
		};
	}
}