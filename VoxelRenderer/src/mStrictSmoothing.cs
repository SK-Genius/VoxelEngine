using System.Collections.Generic;
using System.Linq;
using static mV3;
using static mVoxelRenderer;

// Conservative 3x smoothing clips complete three-axis diagonal layers.
// A local half-space or slab is recognized independently of material colors.
public static class mStrictSmoothing
{
	public readonly record struct tClip(tV3 Normal, tInt32 Min, tInt32 Max)
	{
		public tBool Contains(tV3 aDelta) { var D = (Normal * aDelta).Sum(); return D >= Min && D <= Max; }
	}

	private static readonly Dictionary<tInt32, tClip> cPlanes = Planes();

	// GPU control patterns, not voxel/image payload data.
	public static tInt32[] PlaneCommands() => cPlanes.SelectMany(P => new[] { P.Key, P.Value.Normal.Y, P.Value.Normal.Z, P.Value.Min, P.Value.Max }).ToArray();

	private static Dictionary<tInt32, tClip> Planes()
	{
		var Result = new Dictionary<tInt32, tClip>();
		
		for (var NY = -1; NY <= 1; NY += 2)
		for (var NZ = -1; NZ <= 1; NZ += 2)
		for (var Lo = -3; Lo <= 0; Lo++)
		for (var Hi = 0; Hi <= 3; Hi++)
		{
			var Mask = 0;
			
			for (var Z = -1; Z <= 1; Z++)
			for (var Y = -1; Y <= 1; Y++)
			for (var X = -1; X <= 1; X++)
			{
				var D = X + NY * Y + NZ * Z;
				if (D >= Lo && D <= Hi) { Mask |= 1 << ((Z + 1) * 9 + (Y + 1) * 3 + X + 1); }
			}
			
			if (Mask != 0x7ffffff) { Result.Add(Mask, new(V3(1, NY, NZ), Lo * 3 + 1, Hi * 3 - 1)); }
		}
		
		return Result;
	}

	public static tClip Clip(tColor[,,] aSource, tV3 aQ, tBool aInverse = false)
	{
		var Mask = 0;
		
		for (var Z = -1; Z <= 1; Z++)
		for (var Y = -1; Y <= 1; Y++)
		for (var X = -1; X <= 1; X++)
		{
			var P = aQ + V3(X, Y, Z);
			var Filled = P.IsInRange(V3(), aSource.GetSize() - V3(1)) && !aSource[P.X, P.Y, P.Z].IsEmpty();
			if (Filled != aInverse) { Mask |= 1 << ((Z + 1) * 9 + (Y + 1) * 3 + X + 1); }
		}
		
		return cPlanes.GetValueOrDefault(Mask);
	}
}