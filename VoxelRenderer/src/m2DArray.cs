using static mStd;
using static mV2;

public static class m2DArray
{
	[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tV2 GetSize<tValue>(this tValue[,] a) => V2(a.GetLength(0), a.GetLength(1));

	[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tValue[,] CreateArray<tValue>(this tV2 aSize) => new tValue[aSize.X, aSize.Y];

	[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tValue[,] Map<tValue>(this tValue[,] a, tFunc<tValue, tValue> aF)
	{
		var Size = a.GetSize();
		var Res = Size.CreateArray<tValue>();

		for (var Y = 0; Y < Size.Y; Y += 1)
		{
			for (var X = 0; X < Size.X; X += 1)
			{
				Res[X, Y] = aF(a[X, Y]);
			}
		}

		return Res;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tValue[,] _Map<tValue>(this tValue[,] a, tFunc<tValue, tValue> aF)
	{
		var Size = a.GetSize();

		for (var Y = 0; Y < Size.Y; Y += 1)
		{
			for (var X = 0; X < Size.X; X += 1)
			{
				a[X, Y] = aF(a[X, Y]);
			}
		}

		return a;
	}
}