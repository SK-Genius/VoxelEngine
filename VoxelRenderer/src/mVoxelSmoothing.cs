using System;
using static mV3;
using static mVoxelRenderer;

public static class mVoxelSmoothing
{
	// Scale2 uses the lattice through source centres and their midpoints. Its
	// end centres are 2*(N-1) apart; expansion reserves an empty source-cell halo.
	public static tV3 ScaledSize(tV3 aSize, tSmoothingMode aMode)
	{
		if (aMode == tSmoothingMode.Off) { return aSize; }
		if (!Enum.IsDefined(aMode)) { throw new ArgumentOutOfRangeException(nameof(aMode)); }
		var Scale = SmoothingScale(aMode);
		if (aSize.X == 0 || aSize.Y == 0 || aSize.Z == 0) { return aSize * Scale; }
		var Cells = aSize + V3(SmoothingExpands(aMode) ? 2 : 0);
		return Cells * Scale - V3(Scale == 2 ? 1 : 0);
	}

	public static tColor[,,] ScaleSmooth(this tColor[,,] aSource, tSmoothingMode aMode)
	{
		if (aMode == tSmoothingMode.Shrink3) { return aSource.Scale3Shrink(); }
		if (aMode == tSmoothingMode.Off) { return CloneVoxels(aSource); }
		var Scale = SmoothingScale(aMode);
		var Halo = SmoothingExpands(aMode) ? 1 : 0;
		var Cells = aSource.GetSize() + V3(Halo * 2);
		var Size = ScaledSize(aSource.GetSize(), aMode);
		var Result = Size.CreateArray<tColor>();
		
		for (var Z = 0; Z < Cells.Z; Z++)
		for (var Y = 0; Y < Cells.Y; Y++)
		for (var X = 0; X < Cells.X; X++)
		{
			var Q = V3(X, Y, Z) - V3(Halo);
			var Clip = aMode == tSmoothingMode.Expand3 && Cell(aSource, Q).IsEmpty() ? mStrictSmoothing.Clip(aSource, Q, true) : default;
			
			for (var DZ = 0; DZ < Scale; DZ++)
			for (var DY = 0; DY < Scale; DY++)
			for (var DX = 0; DX < Scale; DX++)
			{
				var P = V3(X * Scale + DX, Y * Scale + DY, Z * Scale + DZ);
				if (P.X >= Size.X || P.Y >= Size.Y || P.Z >= Size.Z) { continue; }
				var Delta = V3(DX, DY, DZ) - V3(Scale == 3 ? 1 : 0);
				Result[P.X, P.Y, P.Z] = Sample(aSource, Q, Delta, aMode, Clip, out _);
			}
		}
		
		CopyCustomColors(aSource, Result);
		return Result;
	}

	private static tColor Cell(tColor[,,] aSource, tV3 aP) =>
	aP.X < 0 || aP.Y < 0 || aP.Z < 0 || aP.X >= aSource.GetLength(0) || aP.Y >= aSource.GetLength(1) || aP.Z >= aSource.GetLength(2)
	? default : aSource[aP.X, aP.Y, aP.Z];

	// Resolve the material donor of a subvoxel that already survived smoothing.
	public static tV3 SourcePosition(tColor[,,] aSource, tV3 aScaledIndex, tSmoothingMode aMode)
	{
		var Scale = SmoothingScale(aMode);
		var Q = aScaledIndex / Scale - V3(SmoothingExpands(aMode) ? 1 : 0);
		if (aMode == tSmoothingMode.Shrink3) { return Q; }
		var Delta = aScaledIndex % Scale - V3(Scale == 3 ? 1 : 0);
		Sample(aSource, Q, Delta, aMode, default, out var Position, true);
		return Position;
	}

	internal static tColor SampleScaledColor(tColor[,,] aSource, tV3 aScaledIndex, tSmoothingMode aMode)
	{
		var Scale = SmoothingScale(aMode);
		var Q = aScaledIndex / Scale - V3(SmoothingExpands(aMode) ? 1 : 0);
		var Delta = aScaledIndex % Scale - V3(Scale == 3 ? 1 : 0);
		var Center = Cell(aSource, Q);

		if (aMode == tSmoothingMode.Shrink3)
		{
			return !Center.IsEmpty() && mStrictSmoothing.Clip(aSource, Q).Contains(Delta)
			? ShrinkSample(aSource, Q, Delta, out _)
			: default;
		}

		var Clip = aMode == tSmoothingMode.Expand3 && Center.IsEmpty() ? mStrictSmoothing.Clip(aSource, Q, true) : default;
		return Sample(aSource, Q, Delta, aMode, Clip, out _);
	}

	private static tColor Sample(tColor[,,] aSource, tV3 aQ, tV3 aDelta, tSmoothingMode aMode, mStrictSmoothing.tClip aClip, out tV3 aPosition, tBool aReferenceOnly = false)
	{
		aPosition = aQ;
		var Center = Cell(aSource, aQ);
		
		if (aMode == tSmoothingMode.Stay3)
		{
			// A one-subvoxel L1 dilation restores exactly 2/3 of thickness
			// for all 26 signed axis/edge/corner planes, even a one-cell slab.
			var StayColor = ShrinkSample(aSource, aQ, aDelta, out var StayPosition);
			
			for (var Axis = 0; Axis < 3; Axis++)
			for (var Sign = -1; Sign <= 1; Sign += 2)
			{
				var D = aDelta + (Axis == 0 ? V3(Sign, 0, 0) : Axis == 1 ? V3(0, Sign, 0) : V3(0, 0, Sign));
				var Shift = V3(D.X < -1 ? -1 : D.X > 1 ? 1 : 0, D.Y < -1 ? -1 : D.Y > 1 ? 1 : 0, D.Z < -1 ? -1 : D.Z > 1 ? 1 : 0);
				var C = ShrinkSample(aSource, aQ + Shift, D - Shift * 3, out var Position);
				if (!C.IsEmpty() && (StayColor.IsEmpty() || C.Value < StayColor.Value)) { StayColor = C; StayPosition = Position; }
			}
			
			if (Center.IsEmpty()) { aPosition = StayPosition; }
			return StayColor.IsEmpty() ? default : !Center.IsEmpty() ? Center : StayColor;
		}
		
		if (aMode == tSmoothingMode.Expand3)
		{
			if (!Center.IsEmpty()) { return Center; }
			// Exact binary dual of Scale3Shrink. Outside the source is empty
			// material, hence filled in the complemented occupancy field.
			tBool Empty(tV3 P) => Cell(aSource, P).IsEmpty();
			var X = aDelta.X == 0 || Empty(aQ + V3(aDelta.X, 0, 0));
			var Y = aDelta.Y == 0 || Empty(aQ + V3(0, aDelta.Y, 0));
			var Z = aDelta.Z == 0 || Empty(aQ + V3(0, 0, aDelta.Z));
			var Axes = (aDelta.X != 0 ? 1 : 0) + (aDelta.Y != 0 ? 1 : 0) + (aDelta.Z != 0 ? 1 : 0);
			
			var Removed = X && Y && Z || Axes >= 2 && Empty(aQ + aDelta)
			|| Axes == 3 && (
				Z && Empty(aQ + V3(aDelta.X, aDelta.Y, 0))
				|| Y && Empty(aQ + V3(aDelta.X, 0, aDelta.Z)) || X && Empty(aQ + V3(0, aDelta.Y, aDelta.Z))
			);
			
			if (!aReferenceOnly && Removed && aClip.Contains(aDelta)) { return default; }
		}

		Span<tColor> Colors = stackalloc tColor[8];
		var Mask = 0;
		
		for (var I = 0; I < 8; I++)
		{
			var DX = (I & 1) == 0 ? 0 : aDelta.X;
			var DY = (I & 2) == 0 ? 0 : aDelta.Y;
			var DZ = (I & 4) == 0 ? 0 : aDelta.Z;
			Colors[I] = Cell(aSource, aQ + V3(DX, DY, DZ));
			
			if (!Colors[I].IsEmpty()) { Mask |= 1 << I; }
		}
		
		if (!aReferenceOnly && aMode is tSmoothingMode.Shrink2 or tSmoothingMode.Expand2)
		{
			var Test = aMode == tSmoothingMode.Expand2 ? Mask ^ 255 : Mask;
			
			// The midpoint belongs to the hull of the occupied cube vertices
			// iff an opposite pair or either alternating tetrahedron supports it.
			var Inside = (Test & 129) == 129 || (Test & 66) == 66 || (Test & 36) == 36 || (Test & 24) == 24
			|| (Test & 105) == 105 || (Test & 150) == 150;
			
			if (Inside == (aMode == tSmoothingMode.Expand2)) { return default; }
		}
		
		// A deterministic material vote never changes geometric occupancy.
		var Best = default(tColor);
		var BestWeight = 0;
		
		for (var I = 0; I < 8; I++)
		{
			if (Colors[I].IsEmpty()) { continue; }
			var Total = 0;
			for (var J = 0; J < 8; J++) { if (Colors[I] == Colors[J]) { Total++; } }
			
			if (Total > BestWeight || Total == BestWeight && Colors[I].Value < Best.Value)
			{
				Best = Colors[I];
				BestWeight = Total;
				aPosition = aQ + V3((I & 1) == 0 ? 0 : aDelta.X, (I & 2) == 0 ? 0 : aDelta.Y, (I & 4) == 0 ? 0 : aDelta.Z);
			}
		}
		
		if (Best.IsEmpty() && aMode == tSmoothingMode.Expand3)
		{
			var Distance = tInt32.MaxValue;
			
			for (var Z = -1; Z <= 1; Z++)
			for (var Y = -1; Y <= 1; Y++)
			for (var X = -1; X <= 1; X++)
			{
				var C = Cell(aSource, aQ + V3(X, Y, Z));
				var D = X * X + Y * Y + Z * Z;
				if (!C.IsEmpty() && (D < Distance || D == Distance && C.Value < Best.Value)) { Best = C; Distance = D; aPosition = aQ + V3(X, Y, Z); }
			}
		}
		
		return Best;
	}

	private static tColor ShrinkSample(tColor[,,] aSource, tV3 aQ, tV3 aDelta, out tV3 aPosition)
	{
		aPosition = aQ;
		var C = Cell(aSource, aQ);
		var A = Cell(aSource, aQ + V3(aDelta.X, 0, 0));
		var B = Cell(aSource, aQ + V3(0, aDelta.Y, 0));
		var D = Cell(aSource, aQ + V3(0, 0, aDelta.Z));
		var X = aDelta.X == 0 || !A.IsEmpty();
		var Y = aDelta.Y == 0 || !B.IsEmpty();
		var Z = aDelta.Z == 0 || !D.IsEmpty();
		var Axes = (aDelta.X != 0 ? 1 : 0) + (aDelta.Y != 0 ? 1 : 0) + (aDelta.Z != 0 ? 1 : 0);
		
		if (C.IsEmpty())
		{
			if (Axes != 3 || !X || !Y || !Z) { return default; }
			if (A == B || A == D) { aPosition = aQ + V3(aDelta.X, 0, 0); return A; }
			if (B == D) { aPosition = aQ + V3(0, aDelta.Y, 0); return B; }
			return default;
		}
		
		var Supported = X && Y && Z || Axes >= 2 && !Cell(aSource, aQ + aDelta).IsEmpty()
		|| Axes == 3 && (
			Z && !Cell(aSource, aQ + V3(aDelta.X, aDelta.Y, 0)).IsEmpty()
			|| Y && !Cell(aSource, aQ + V3(aDelta.X, 0, aDelta.Z)).IsEmpty() || X && !Cell(aSource, aQ + V3(0, aDelta.Y, aDelta.Z)).IsEmpty()
		);
		
		return Supported ? C : default;
	}
}