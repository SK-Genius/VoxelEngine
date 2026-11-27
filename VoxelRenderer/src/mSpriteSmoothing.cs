using System;
using static mV2;
using static mV3;
using static mVoxelRenderer;

public static class mSpriteSmoothing
{
	public const tInt32 cRgb = 1 << 24;

	public static tInt32 Encode(tV3 aRgb) => cRgb | (aRgb.X << 16) | (aRgb.Y << 8) | aRgb.Z;

	public static tV3 Decode(tInt32 aRgb) => V3((aRgb >> 16) & 255, (aRgb >> 8) & 255, aRgb & 255);

	public static tColor NearestColor(tV3 aRgb, tBool aTransparent = false) =>
	RGB(
		(tNat8)Math.Clamp((aRgb.X + 31) / 63, 0, 4),
		(tNat8)Math.Clamp((aRgb.Y + 31) / 63, 0, 4),
		(tNat8)Math.Clamp((aRgb.Z + 31) / 63, 0, 4)
	)
	.WithTransparency(aTransparent);

	public static tV3 PixelRgb(tSprite aSprite, tInt32 aX, tInt32 aY, tCustomColors? aColors = null)
	{
		if (aSprite.ColorMix is { } Mix && Mix[aX, aY] != 0)
		{
			var Value = Mix[aX, aY];
			var Count = (tInt32)((Value >> 44) & 15);
			var First = ToRGB(aColors?.First ?? RGB(4, 4, 4));
			var Second = ToRGB(aColors?.Second ?? RGB(0, 0, 0));

			return (
				V3((tInt32)(Value & 4095), (tInt32)((Value >> 12) & 4095), (tInt32)((Value >> 24) & 4095))
				+ First * (tInt32)((Value >> 36) & 15)
				+ Second * (tInt32)((Value >> 40) & 15)
			) / Count;
		}

		if (aSprite.Rgb is { Length: > 0 } && aSprite.Rgb[aX, aY] != 0)
		{
			return Decode(aSprite.Rgb[aX, aY]);
		}
		
		return ToRGB(aColors == null ? aSprite.Color[aX, aY] : ResolveColor(aSprite.Color[aX, aY], aColors));
	}

	public static tSprite Crop(tSprite aSprite, tV2 aOffset, tV2 aSize)
	{
		var Result = CreateSprite(aSize);
		Result.IsTransparent = aSprite.IsTransparent;
		
		if (aSprite.ColorMix != null)
		{
			Result.ColorMix = new tInt64[aSize.X, aSize.Y];
		}

		for (var X = 0; X < aSize.X; X++)
		{
			for (var Y = 0; Y < aSize.Y; Y++)
			{
				var U = X + aOffset.X;
				var V = Y + aOffset.Y;
				Result.Color[X, Y] = aSprite.Color[U, V];
				Result.Deep[X, Y] = aSprite.Deep[U, V];
				Result.Normal[X, Y] = aSprite.Normal[U, V];
				Result.PosBits[X, Y] = aSprite.PosBits[U, V];
				Result.Rgb[X, Y] = aSprite.Rgb[U, V];
				
				if (Result.ColorMix != null)
				{
					Result.ColorMix[X, Y] = aSprite.ColorMix![U, V];
				}
			}
		}

		if (aSprite.Transparent is { } Transparent)
		{
			Result.Transparent = new(Crop(Transparent.Sprite, aOffset, aSize));
		}
		
		return Result;
	}

	private static (tInt8 U, tInt8 V)[,] BlurNormals(tSprite aSprite, tCamera aCamera)
	{
		var Result = ((tInt8 U, tInt8 V)[,])aSprite.Normal.Clone();

		for (var X = 0; X < aSprite.Size.X; X++)
		{
			for (var Y = 0; Y < aSprite.Size.Y; Y++)
			{
				if (aSprite.Color[X, Y].IsEmpty())
				{
					continue;
				}
				
				var Normal = V3();
				var Uniform = true;

				for (var U = Math.Max(0, X - 1); U <= Math.Min(aSprite.Size.X - 1, X + 1); U++)
				{
					for (var V = Math.Max(0, Y - 1); V <= Math.Min(aSprite.Size.Y - 1, Y + 1); V++)
					{
						if (aSprite.Color[U, V].IsEmpty())
						{
							continue;
						}
						
						var Sample = aSprite.Normal[U, V];
						Uniform &= Sample == aSprite.Normal[X, Y];
						var Weight = (U == X ? 2 : 1) * (V == Y ? 2 : 1);
						Normal += GetNormal3D(Sample, aCamera) * Weight;
					}
				}

				// Normalize the 1-2-1 / 2-4-2 / 1-2-1 weighted mean direction.
				if (Uniform || Normal == V3())
				{
					continue;
				}
				
				var Length = Math.Sqrt(
					(tReal64)Normal.X * Normal.X + (tReal64)Normal.Y * Normal.Y + (tReal64)Normal.Z * Normal.Z
				);
				
				Result[X, Y] = (
					(tInt8)Math.Round(Normal.X * 127 / Length),
					(tInt8)Math.Round(-Normal.Y * 127 / Length)
				);
			}
		}

		return Result;
	}

	// Reduce each material layer independently. Empty samples never enter averages.
	public static tSprite Reduce(
		tSprite aHigh,
		tCamera aCamera,
		tV2 aSize,
		tV2 aFull,
		tV2 aClip,
		tV3 aSourceSize,
		tColor[,,]? aSource = null,
		tInt32 aScale = 3
	)
	{
		if (aScale is not (2 or 3)) { throw new ArgumentOutOfRangeException(nameof(aScale)); }
		var Result = CreateSprite(aSize)._Clear();
		Result.IsTransparent = aHigh.IsTransparent;
		Result.ColorMix = new tInt64[aSize.X, aSize.Y];

		for (var X = 0; X < aSize.X; X += 1)
		{
			for (var Y = 0; Y < aSize.Y; Y += 1)
			{
				var Count = 0;
				tInt64 R = 0;
				tInt64 G = 0;
				tInt64 B = 0;
				tInt64 First = 0;
				tInt64 Second = 0;
				tInt64 Depth = 0;
				var Normal = V3();
				var Representative = default(tColor);

				for (var DY = 0; DY < aScale; DY += 1)
				{
					for (var DX = 0; DX < aScale; DX += 1)
					{
						var U = X * aScale + DX;
						var V = Y * aScale + DY;
						var Color = aHigh.Color[U, V];
						
						if (Color.IsEmpty())
						{
							continue;
						}
						
						Count += 1;
						Depth += aHigh.Deep[U, V];
						Normal += GetNormal3D(aHigh.Normal[U, V], aCamera);
						Representative = Color;

						if ((Color.Value & 127) == cCustomColor1)
						{
							First += 1;
						}
						else if ((Color.Value & 127) == cCustomColor2)
						{
							Second += 1;
						}
						else
						{
							var C = ToRGB(Color);
							R += C.X;
							G += C.Y;
							B += C.Z;
						}
					}
				}

				if (Count * 2 <= aScale * aScale)
				{
					continue;
				}
				
				Result.Color[X, Y] = Representative;
				
				Result.ColorMix[X, Y] =
				R | (G << 12) | (B << 24) | (First << 36) | (Second << 40) | ((tInt64)Count << 44);
				
				Result.Deep[X, Y] = (tInt16)
				Math.Clamp(
					(tInt32)Math.Round((Depth / (tReal64)Count - aCamera.DepthOffset) / aScale + aCamera.DepthOffset),
					tInt16.MinValue,
					tInt16.MaxValue - 1
				);
				
				var Length = Math.Sqrt(
					(tReal64)Normal.X * Normal.X + (tReal64)Normal.Y * Normal.Y + (tReal64)Normal.Z * Normal.Z
				);
				
				Result.Normal[X, Y] =
				Length == 0
				? default
				: ((tInt8)Math.Round(Normal.X * 127 / Length), (tInt8)Math.Round(-Normal.Y * 127 / Length));
				
				// Position bits encode an original voxel, never an averaged bit field.
				var Pixel = V2((X * aCamera.Step + aClip.X) - aFull.X / 2, (Y * aCamera.Step + aClip.Y) - aFull.Y / 2);
				var P = V3(Pixel, Result.Deep[X, Y] - aCamera.DepthOffset) * aCamera.InvM / aCamera.Det;
				P = mV3.Max(-aSourceSize / 2, mV3.Min(aSourceSize - V3(1) - aSourceSize / 2, P));

				if (aSource != null)
				{
					var Closest = P;
					var Distance = tInt32.MaxValue;

					for (var DX = -1; DX <= 1; DX++)
					{
						for (var DY = -1; DY <= 1; DY++)
						{
							for (var DZ = -1; DZ <= 1; DZ++)
							{
								var Candidate = P + V3(DX, DY, DZ);
								var Index = Candidate + aSourceSize / 2;
								
								if (
									Index.X < 0
									|| Index.Y < 0
									|| Index.Z < 0
									|| Index.X >= aSourceSize.X
									|| Index.Y >= aSourceSize.Y
									|| Index.Z >= aSourceSize.Z
									|| aSource[Index.X, Index.Y, Index.Z].IsEmpty()
								)
								{
									continue;
								}
								
								var D = DX * DX + DY * DY + DZ * DZ;
								
								if (D < Distance)
								{
									Closest = Candidate;
									Distance = D;
								}
							}
						}
					}

					P = Closest;
				}

				Result.PosBits[X, Y] = (tNat8)(((P.X & 3) << 4) | ((P.Y & 3) << 2) | (P.Z & 3));
			}
		}

		if (aHigh.Transparent is { } Transparent)
		{
			Result.Transparent = new(Reduce(Transparent.Sprite, aCamera, aSize, aFull, aClip, aSourceSize, aSource, aScale));
		}
		
		Result.Normal = BlurNormals(Result, aCamera);
		return Result;
	}
}