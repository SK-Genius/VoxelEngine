using System.Diagnostics;
using static mMath;

public static class mV2
{
	[DebuggerDisplay("({X}, {Y})")]
	public struct tV2 : System.IEquatable<tV2>
	{
		public readonly tBool Equals(tV2 aOther) => this.X == aOther.X && this.Y == aOther.Y;

		public override readonly tBool Equals(System.Object? aOther) => aOther is tV2 Value && this.Equals(Value);

		public override readonly tInt32 GetHashCode() => System.HashCode.Combine(this.X, this.Y);

		public tInt32 X;
		public tInt32 Y;

		[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void Deconstruct(out tInt32 aX, out tInt32 aY)
		{
			aX = this.X;
			aY = this.Y;
		}

		[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static tV2 operator +(tV2 a1, tV2 a2) => V2(a1.X + a2.X, a1.Y + a2.Y);

		[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static tV2 operator -(tV2 a1, tV2 a2) => V2(a1.X - a2.X, a1.Y - a2.Y);

		[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static tV2 operator -(tV2 a) => V2(-a.X, -a.Y);

		[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static tV2 operator *(tV2 a1, tInt32 a2) => V2(a1.X * a2, a1.Y * a2);

		[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static tV2 operator *(tInt32 a1, tV2 a2) => a2 * a1;

		[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static tV2 operator *(tV2 a1, tV2 a2) => V2(a1.X * a2.X, a1.Y * a2.Y);

		[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static tV2 operator /(tV2 a1, tInt32 a2) => V2(Div(a1.X, a2), Div(a1.Y, a2));

		[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static tV2 operator >>(tV2 a1, tInt32 a2) => V2(a1.X >> a2, a1.Y >> a2);

		[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static tBool operator ==(tV2 a1, tV2 a2) => a1.X == a2.X & a1.Y == a2.Y;

		[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static tBool operator !=(tV2 a1, tV2 a2) => !(a1 == a2);

		[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
		public override tText ToString() => $"({this.X}, {this.Y})";
	}

	[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tV2 V2(tInt32 aX, tInt32 aY) => new tV2 { X = aX, Y = aY };

	[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tV2 V2(tInt32 a) => new tV2 { X = a, Y = a };

	[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tV2 V2() => V2(0);

	[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tBool IsInRange(this tV2 aPoint, tV2 aMin, tV2 aMax) =>
	(aPoint.X.IsInRange(aMin.X, aMax.X) && aPoint.Y.IsInRange(aMin.Y, aMax.Y));

	[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tInt32 Min(this tV2 a) => mMath.Min(a.X, a.Y);

	[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tInt32 Max(this tV2 a) => mMath.Max(a.X, a.Y);

	[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tV2 Min(tV2 a1, tV2 a2) => V2(mMath.Min(a1.X, a2.X), mMath.Min(a1.Y, a2.Y));

	[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tV2 Max(tV2 a1, tV2 a2) => V2(mMath.Max(a1.X, a2.X), mMath.Max(a1.Y, a2.Y));
}