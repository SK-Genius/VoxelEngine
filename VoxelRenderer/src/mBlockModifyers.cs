using static mVoxelRenderer;

public static class mBlockModifier
{
	[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tColor[,,] Scale3Smooth(this tColor[,,] a)
	=> a.Scale3Shrink();

	[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tColor[,,] Scale3Shrink(this tColor[,,] a)
	{
		var Size = a.GetSize();
		var Result = (Size * 3).CreateArray<tColor>();

		tBool Filled(tInt32 aX, tInt32 aY, tInt32 aZ) =>
		aX >= 0 && aX < Size.X && aY >= 0 && aY < Size.Y && aZ >= 0 && aZ < Size.Z && !a[aX, aY, aZ].IsEmpty();

		for (var Z = 0; Z < Size.Z; Z += 1)
		{
			for (var Y = 0; Y < Size.Y; Y += 1)
			{
				for (var X = 0; X < Size.X; X += 1)
				{
					var Color = a[X, Y, Z];
					var Empty = Color.IsEmpty();
					if (Empty) { continue; }
					var Clip = mStrictSmoothing.Clip(a, mV3.V3(X, Y, Z));
					var Left = Filled(X - 1, Y, Z);
					var Right = Filled(X + 1, Y, Z);
					var Front = Filled(X, Y - 1, Z);
					var Back = Filled(X, Y + 1, Z);
					var Bottom = Filled(X, Y, Z - 1);
					var Top = Filled(X, Y, Z + 1);
					
					// Faces use their direct axis neighbour. Edges and corners accept
					// either all corresponding axis neighbours or their matching diagonal.
					// Corners also accept a supported edge and its complementary face.
					for (var DZ = -1; DZ <= 1; DZ++)
					{
						var SupportedZ = DZ == 0 || (DZ < 0 ? Bottom : Top);

						for (var DY = -1; DY <= 1; DY++)
						{
							var SupportedY = DY == 0 || (DY < 0 ? Front : Back);

							for (var DX = -1; DX <= 1; DX++)
							{
								var SupportedX = DX == 0 || (DX < 0 ? Left : Right);
								if (!Clip.Contains(mV3.V3(DX, DY, DZ))) { continue; }

								var IsDiagonal = (DX != 0 ? 1 : 0) + (DY != 0 ? 1 : 0) + (DZ != 0 ? 1 : 0) >= 2;
								
								var Supported =
								SupportedX && SupportedY && SupportedZ
								|| IsDiagonal && Filled(X + DX, Y + DY, Z + DZ);

								if (!Supported && DX != 0 && DY != 0 && DZ != 0)
								{
									// Edges supported by both axis neighbours are covered above.
									Supported =
									SupportedZ && Filled(X + DX, Y + DY, Z)
									|| SupportedY && Filled(X + DX, Y, Z + DZ)
									|| SupportedX && Filled(X, Y + DY, Z + DZ);
								}

								if (!Supported)
								{
									continue;
								}
								
								Result[3 * X + 1 + DX, 3 * Y + 1 + DY, 3 * Z + 1 + DZ] = Color;
							}
						}
					}
				}
			}
		}

		var Colors = CustomColors(a);
		CustomColors(Result).First = Colors.First;
		CustomColors(Result).Second = Colors.Second;
		CustomColors(Result).SmoothMode = Colors.SmoothMode;
		return Result;
	}
}