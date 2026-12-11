using System;
using System.Threading.Tasks;
using static mV2;

public static class mPixelUpscale
{
	public enum tFilter { Block, Hq3x, Bilinear, Bicubic }

	public static tBool Applies(tFilter aFilter, tV2 aSource, tV2 aDraw) =>
	aFilter != tFilter.Block && aDraw != aSource && aDraw.X >= aSource.X && aDraw.Y >= aSource.Y;

	// Data for the GPU HQ3x kernel. The input image stays on the GPU.
	public static tInt32[] Hq3xWeightCommands() => mHq3x.WeightCommands();

	public static void Draw(
		tInt32[] aSource,
		tV2 aSourceSize,
		tV2 aOrigin,
		tV2 aSpan,
		tInt32[] aTarget,
		tV2 aTargetSize,
		tV2 aOffset,
		tV2 aDraw,
		tFilter aFilter,
		tBool aFlipY,
		ref tInt32[] aHqBuffer
	)
	{
		if (!Applies(aFilter, aSpan, aDraw)) { aFilter = tFilter.Block; }
		var Source = aSource;
		var SourceSize = aSourceSize;
		var Origin = aOrigin;
		var Span = aSpan;

		if (aFilter == tFilter.Hq3x)
		{
			Span *= 3;
			var Count = checked(Span.X * Span.Y);
			if (aHqBuffer.Length < Count) { aHqBuffer = new tInt32[Count]; }
			mHq3x.Upscale(aSource, aSourceSize, aOrigin, aSpan, aHqBuffer);
			Source = aHqBuffer;
			SourceSize = Span;
			Origin = V2();
		}

		Parallel.For(
			0,
			aDraw.Y,
			Y =>
			{
				var Row = (Y + aOffset.Y) * aTargetSize.X + aOffset.X;

				for (var X = 0; X < aDraw.X; X++)
				{
					if (aFilter == tFilter.Block)
					{
						var U = X * Span.X / aDraw.X;
						var V = Y * Span.Y / aDraw.Y;
						if (aFlipY) { V = Span.Y - 1 - V; }
						aTarget[Row + X] = Source[(Origin.Y + V) * SourceSize.X + Origin.X + U];
						continue;
					}

					var P = V2(X, aFlipY ? aDraw.Y - 1 - Y : Y);
					
					aTarget[Row + X] = aFilter == tFilter.Hq3x ? Area(Source, Span, aDraw, P)
					: Interpolate(Source, SourceSize.X, Origin, Span, aDraw, P, aFilter == tFilter.Bicubic);
				}
			}
		);
	}

	// Coordinates and weights use eight fractional bits on both renderers.
	private static (tInt32 Base, tInt32 Fraction) Coordinate(tInt32 aPixel, tInt32 aSource, tInt32 aTarget)
	{
		var Numerator = (2 * aPixel + 1) * aSource;
		var Denominator = 2 * aTarget;
		var Fixed = Numerator % Denominator * 256 / Denominator - 128;
		return (Numerator / Denominator + (Fixed >> 8), Fixed & 255);
	}

	private static tInt32 CubicOuter(tInt32 aT) => -(aT * (256 - aT) * (256 - aT) + 65536) / 131072;
	private static tInt32 CubicInner(tInt32 aT) => 256 - ((1280 - 3 * aT) * aT * aT + 65536) / 131072;

	private static void Weights(tInt32 aT, tBool aCubic, Span<tInt32> aWeights)
	{
		if (aCubic)
		{
			aWeights[0] = CubicOuter(aT);
			aWeights[2] = CubicInner(256 - aT);
			aWeights[3] = CubicOuter(256 - aT);
			aWeights[1] = 256 - aWeights[0] - aWeights[2] - aWeights[3];
		}
		else
		{
			aWeights[0] = 256 - aT;
			aWeights[1] = aT;
		}
	}

	private static tInt32 Interpolate(tInt32[] aSource, tInt32 aWidth, tV2 aOrigin, tV2 aSpan, tV2 aDraw, tV2 aP, tBool aCubic)
	{
		var (X, U) = Coordinate(aP.X, aSpan.X, aDraw.X);
		var (Y, V) = Coordinate(aP.Y, aSpan.Y, aDraw.Y);
		var Offset = aCubic ? -1 : 0;
		var Taps = aCubic ? 4 : 2;
		Span<tInt32> Horizontal = stackalloc tInt32[4];
		Span<tInt32> Vertical = stackalloc tInt32[4];
		Weights(U, aCubic, Horizontal);
		Weights(V, aCubic, Vertical);
		var Sum = new tColorSum();

		for (var J = 0; J < Taps; J++)
		{
			var Row = (aOrigin.Y + Math.Clamp(Y + J + Offset, 0, aSpan.Y - 1)) * aWidth + aOrigin.X;
			
			for (var I = 0; I < Taps; I++)
			{
				var Column = Math.Clamp(X + I + Offset, 0, aSpan.X - 1);
				Sum.Add(aSource[Row + Column], Horizontal[I] * Vertical[J]);
			}
		}

		return Sum.Color(65536);
	}

	// The output pixel covers an exact area of the 3x image. Per-axis weights
	// are normalized before multiplication to bound the integer accumulator.
	private static (tInt32 First, tInt32 Last) AreaRange(tInt32 aPixel, tInt32 aSource, tInt32 aTarget) =>
	aSource <= aTarget ? (Nearest(aPixel, aSource, aTarget), Nearest(aPixel, aSource, aTarget))
	: (aPixel * aSource / aTarget, ((aPixel + 1) * aSource - 1) / aTarget);

	private static tInt32 Nearest(tInt32 aPixel, tInt32 aSource, tInt32 aTarget) =>
	(2 * aPixel + 1) * aSource / (2 * aTarget);

	private static tInt32 AreaWeight(tInt32 aSample, tInt32 aPixel, tInt32 aSource, tInt32 aTarget, tInt32 aFirst, tInt32 aLast)
	{
		if (aFirst == aLast) { return 256; }
		var Start = aPixel * aSource;
		var Previous = Math.Max(0, aSample * aTarget - Start);
		var Next = Math.Min(aSource, (aSample + 1) * aTarget - Start);
		return Next * 256 / aSource - Previous * 256 / aSource;
	}

	private static tInt32 Area(tInt32[] aSource, tV2 aSpan, tV2 aDraw, tV2 aP)
	{
		var (Left, Right) = AreaRange(aP.X, aSpan.X, aDraw.X);
		var (Top, Bottom) = AreaRange(aP.Y, aSpan.Y, aDraw.Y);
		if (Left == Right && Top == Bottom) { return aSource[Top * aSpan.X + Left]; }
		var Sum = new tColorSum();

		for (var Y = Top; Y <= Bottom; Y++)
		{
			var Weight = AreaWeight(Y, aP.Y, aSpan.Y, aDraw.Y, Top, Bottom);
			for (var X = Left; X <= Right; X++) { Sum.Add(aSource[Y * aSpan.X + X], Weight * AreaWeight(X, aP.X, aSpan.X, aDraw.X, Left, Right)); }
		}

		return Sum.Color(65536);
	}

	private struct tColorSum
	{
		private tInt32 Alpha;
		private tInt32 Red;
		private tInt32 Green;
		private tInt32 Blue;

		internal void Add(tInt32 aColor, tInt32 aWeight)
		{
			Alpha += ((aColor >> 24) & 255) * aWeight;
			Red += ((aColor >> 16) & 255) * aWeight;
			Green += ((aColor >> 8) & 255) * aWeight;
			Blue += (aColor & 255) * aWeight;
		}

		internal readonly tInt32 Color(tInt32 aTotal)
		{
			tInt32 Channel(tInt32 aSum) => Math.Clamp((aSum + aTotal / 2) / aTotal, 0, 255);
			return Channel(Alpha) << 24 | Channel(Red) << 16 | Channel(Green) << 8 | Channel(Blue);
		}
	}
}