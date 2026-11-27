using System;

public static class mMath
{
	[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tInt8 Sign(this tInt8 a) => (tInt8)Math.Sign(a);

	[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tInt8 Sign(this tInt32 a) => (tInt8)Math.Sign(a);

	[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tNat32 Abs(this tInt32 a) => (tNat32)Math.Abs(a);

	[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tInt32 IAbs(this tInt32 a) => Math.Abs(a);

	[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tNat16 FastSqrt(tNat32 a)
	{
		var Result = (tNat16)0;
		var NewBit = (tNat16)0x8000;

		while (NewBit > 0)
		{
			var NewResult = (tNat16)(Result | NewBit);
			var Test = (tNat32)(NewResult * NewResult);

			if (Test <= a)
			{
				Result = NewResult;
			}

			NewBit >>= 1;
		}

		return Result;
	}

	[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tInt32 Min(tInt32 a1, tInt32 a2) => Math.Min(a1, a2);

	[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tInt32 Max(tInt32 a1, tInt32 a2) => Math.Max(a1, a2);

	[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tInt16 Min(tInt16 a1, tInt16 a2) => Math.Min(a1, a2);

	[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tInt32 Clamp(this tInt32 a, tInt32 aMin, tInt32 aMax) => Math.Clamp(a, aMin, aMax);

	public static tInt32 Div(tInt32 a1, tInt32 a2) => (a1 - (a1 % a2 + a2) % a2) / a2;

	public static tInt32 Mod(tInt32 a1, tInt32 a2) => (a1 % a2 + a2) % a2;

	[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tBool IsInRange(this tInt32 a, tInt32 aMin, tInt32 aMax) => aMin <= a & a <= aMax;
}