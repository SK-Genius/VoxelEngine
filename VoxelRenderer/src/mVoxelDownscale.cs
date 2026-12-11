using System;
using static mV3;
using static mVoxelRenderer;

public static class mVoxelDownscale
{
	public enum tMode
	{
		Shrink,
		Stay,
		Expand,
	}

	public static tInt32 DownscaledLength(tInt32 aLength, tInt32 aFactor)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(aLength);
		ArgumentOutOfRangeException.ThrowIfLessThan(aFactor, 1);
		return aLength / aFactor + (aLength % aFactor == 0 ? 0 : 1);
	}

	public static tColor[,,] Downscale(this tColor[,,] aSource, tInt32 aFactor, tMode aMode)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(aFactor, 1);
		var Volume = (Int128)aFactor * aFactor * aFactor;
		
		var Required = aMode switch
		{
			tMode.Shrink => Volume,
			tMode.Stay => Volume / 2 + 1,
			tMode.Expand => 1,
			_ => throw new ArgumentOutOfRangeException(nameof(aMode)),
		};

		if (aFactor == 1)
		{
			return CloneVoxels(aSource);
		}

		var SourceSize = aSource.GetSize();
		
		var TargetSize = V3(
			DownscaledLength(SourceSize.X, aFactor),
			DownscaledLength(SourceSize.Y, aFactor),
			DownscaledLength(SourceSize.Z, aFactor)
		);
		
		var Target = TargetSize.CreateArray<tColor>();
		CopyCustomColors(aSource, Target);

		if (Required > aSource.LongLength)
		{
			return Target;
		}

		var DefaultMaterial = RGB(4, 4, 4);
		var BoxSize = V3(aFactor);

		// Partial boxes keep the same occupancy threshold. Cells beyond the source are empty.
		for (var X = 0; X < TargetSize.X; X++)
		{
			for (var Y = 0; Y < TargetSize.Y; Y++)
			{
				for (var Z = 0; Z < TargetSize.Z; Z++)
				{
					var Start = V3(X, Y, Z) * aFactor;
					var End = Start + Min(BoxSize, SourceSize - Start);
					
					if (HasOccupancy(aSource, Start, End, (tInt64)Required))
					{
						Target[X, Y, Z] = DefaultMaterial;
					}
				}
			}
		}

		var Colors = CustomColors(aSource);
		tColor? InnerFallback = null;
		tColor? OuterFallback = null;

		for (var X = 0; X < TargetSize.X; X++)
		{
			for (var Y = 0; Y < TargetSize.Y; Y++)
			{
				for (var Z = 0; Z < TargetSize.Z; Z++)
				{
					if (Target[X, Y, Z].IsEmpty())
					{
						continue;
					}

					var Inner = IsInner(Target, TargetSize, X, Y, Z);
					var Start = V3(X, Y, Z) * aFactor;
					var End = Start + Min(BoxSize, SourceSize - Start);
					var Material = MixMaterial(aSource, SourceSize, Start, End, Colors, Inner);

					if (Material.IsEmpty())
					{
						ref var Fallback = ref (Inner ? ref InnerFallback : ref OuterFallback);
						Fallback ??= MixMaterial(aSource, SourceSize, V3(), SourceSize, Colors, Inner);
						Material = Fallback.Value;
					}

					Target[X, Y, Z] = Material.IsEmpty() ? DefaultMaterial : Material;
				}
			}
		}

		return Target;
	}

	private static tBool HasOccupancy(tColor[,,] aSource, tV3 aStart, tV3 aEnd, tInt64 aRequired)
	{
		var Occupied = 0L;
		
		for (var X = aStart.X; X < aEnd.X; X++)
		{
			for (var Y = aStart.Y; Y < aEnd.Y; Y++)
			{
				for (var Z = aStart.Z; Z < aEnd.Z; Z++)
				{
					if (!aSource[X, Y, Z].IsEmpty())
					{
						Occupied++;
						
						if (Occupied == aRequired)
						{
							return true;
						}
					}
				}
			}
		}

		return false;
	}

	private static tColor MixMaterial(tColor[,,] aSource, tV3 aSize, tV3 aStart, tV3 aEnd, tCustomColors aColors, tBool aInner)
	{
		var Red = 0.0;
		var Green = 0.0;
		var Blue = 0.0;
		var Count = 0L;
		var Transparent = 0L;

		for (var X = aStart.X; X < aEnd.X; X++)
		{
			for (var Y = aStart.Y; Y < aEnd.Y; Y++)
			{
				for (var Z = aStart.Z; Z < aEnd.Z; Z++)
				{
					var Color = aSource[X, Y, Z];
					
					if (Color.IsEmpty() || IsInner(aSource, aSize, X, Y, Z) != aInner)
					{
						continue;
					}

					var (R, G, B) = ToRGB(ResolveColor(Color, aColors));
					Red += R;
					Green += G;
					Blue += B;
					Count++;
					
					if (Color.IsTransparent())
					{
						Transparent++;
					}
				}
			}
		}

		if (Count == 0)
		{
			return default;
		}

		// The palette is a uniform RGB grid with 63 between levels on each axis.
		var PaletteDivisor = Count * 63.0;
		
		return RGBA(
			(tNat8)Math.Round(Red / PaletteDivisor, MidpointRounding.AwayFromZero),
			(tNat8)Math.Round(Green / PaletteDivisor, MidpointRounding.AwayFromZero),
			(tNat8)Math.Round(Blue / PaletteDivisor, MidpointRounding.AwayFromZero),
			Transparent > Count / 2
		);
	}

	private static tBool IsInner(tColor[,,] aVoxels, tV3 aSize, tInt32 aX, tInt32 aY, tInt32 aZ) =>
	aX > 0 && aX + 1 < aSize.X && aY > 0 && aY + 1 < aSize.Y && aZ > 0 && aZ + 1 < aSize.Z
	&& !aVoxels[aX - 1, aY, aZ].IsEmpty() && !aVoxels[aX + 1, aY, aZ].IsEmpty()
	&& !aVoxels[aX, aY - 1, aZ].IsEmpty() && !aVoxels[aX, aY + 1, aZ].IsEmpty()
	&& !aVoxels[aX, aY, aZ - 1].IsEmpty() && !aVoxels[aX, aY, aZ + 1].IsEmpty();
}