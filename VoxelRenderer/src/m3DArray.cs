using static mV3;

public static class m3DArray
{
	[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tV3 GetSize<tValue>(this tValue[,,] a) => V3(a.GetLength(0), a.GetLength(1), a.GetLength(2));

	[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tValue[,,] CreateArray<tValue>(this tV3 aSize) => new tValue[aSize.X, aSize.Y, aSize.Z];
}