using System;
using static mV2;

internal static class mHq3x
{
	private const tInt32 cAboveRight = 1;
	private const tInt32 cBelowLeft = 2;
	private const tInt32 cLeftAbove = 4;
	private static readonly tInt32[] cWeights = CreateWeights();

	internal static tInt32[] WeightCommands() => (tInt32[])cWeights.Clone();

	// RGBA interpolation uses the same integer coefficients on both renderers.
	// Each byte holds one of the weights for centre, diagonal, left and above.
	private static tInt32 Weights(tInt32 aCenter, tInt32 aDiagonal = 0, tInt32 aLeft = 0, tInt32 aAbove = 0) =>
	aCenter | aDiagonal << 8 | aLeft << 16 | aAbove << 24;

	private sealed record tRule(tInt32 Difference, tInt32 Weights, params tInt32[] Patterns);

	// HQ3x pattern rules adapted from FFmpeg's libavfilter/vf_hqx.c.
	// Copyright (c) 2014 Clément Bœsch. See VoxelRenderer/HQ3x-LICENSE.txt.
	// A pattern stores a mask in the high byte and the required bits in the low byte.
	private static tInt32[] CreateWeights()
	{
		tRule[] Corner =
		[
			new(cBelowLeft, Weights(12, 0, 0, 4), 0xdb49, 0xef6d),
			new(cAboveRight, Weights(12, 0, 4), 0xbf37, 0xdb13),
			new(cLeftAbove, Weights(16), 0x0b0b, 0xfe4a, 0xfe1a),
			new(cLeftAbove, Weights(12, 4), 0x6f2a, 0x5b0a, 0xbf3a, 0xdf5a, 0x9f8a, 0xcf8a, 0xef4e, 0x3f0e, 0xfb5a, 0xbb8a, 0x7f5a, 0xaf8a, 0xeb8a),
			new(0, Weights(12, 0, 0, 4), 0x4b09, 0x8b89, 0x1f19, 0x3b19),
			new(0, Weights(12, 0, 4), 0x1b03, 0x4f43, 0x8b83, 0x6b43),
			new(0, Weights(0, 0, 8, 8), 0x7e2a, 0xefab, 0xbf8f, 0x7e0e),
			new(0, Weights(2, 0, 7, 7), 0x4f4b, 0x9f1b, 0x2f0b, 0xbe0a, 0xee0a, 0x7e0a, 0xeb4b, 0x3b1b),
			new(0, Weights(12, 4), 0x0b08, 0xf968, 0xf362, 0x6d6c, 0x6766, 0x3d3c, 0x3736, 0xf9f8, 0xdddc, 0xf3f2, 0xd7d6, 0xdd1c, 0xd716, 0x0b02),
		];

		tRule[] Edge =
		[
			new(cAboveRight, Weights(16), 0xfede, 0x9e16, 0xda12, 0x1716, 0x5b12, 0xbb12),
			new(cLeftAbove, Weights(16), 0x0f0b, 0x5e0a, 0xfb7b, 0x3b0b, 0xbe0a, 0x7a0a),
			new(0, Weights(4, 0, 0, 12), 0xbf8f, 0x7e0e, 0xbf37, 0xdb13),
			new(0, Weights(12, 0, 0, 4), 0x0200, 0x7c28, 0xeda9, 0xf5b4, 0xd990),
			new(0, Weights(14, 0, 0, 2), 0x4f4b, 0xfb7b, 0xfe7e, 0x9f1b, 0x2f0b, 0xbe0a, 0x7e0a, 0xfb4b, 0xfbdb, 0xfede, 0xfe56, 0x5756, 0x9716, 0x3f1e, 0xdb12, 0xbb12),
		];

		var Table = new tInt32[256 * 8 * 2];

		for (var Difference = 0; Difference < 8; Difference++)
		for (var Pattern = 0; Pattern < 256; Pattern++)
		{
			var Index = (Difference * 256 + Pattern) * 2;
			Table[Index] = Match(Corner, Difference, Pattern, Weights(8, 0, 4, 4));
			Table[Index + 1] = Match(Edge, Difference, Pattern, Weights(16));
		}

		return Table;
	}

	private static tInt32 Match(tRule[] aRules, tInt32 aDifference, tInt32 aPattern, tInt32 aDefault)
	{
		foreach (var Rule in aRules)
		{
			if ((aDifference & Rule.Difference) != Rule.Difference) { continue; }
			
			foreach (var Test in Rule.Patterns)
			{
				if ((aPattern & (Test >> 8)) == (Test & 255)) { return Rule.Weights; }
			}
		}

		return aDefault;
	}

	private static tInt32 Yuv(tInt32 aRgb)
	{
		var Green = (aRgb >> 8) & 255;
		var RedDelta = ((aRgb >> 16) & 255) - Green;
		var BlueDelta = (aRgb & 255) - Green;
		var Y = (1000 * Green + 299 * RedDelta + 114 * BlueDelta) / 1000;
		var U = (-169 * RedDelta + 500 * BlueDelta) / 1000 + 128;
		var V = (500 * RedDelta - 81 * BlueDelta) / 1000 + 128;
		return Y << 16 | U << 8 | V;
	}

	private static tBool Different(tInt32 a, tInt32 b) =>
	Math.Abs((a >> 16) - (b >> 16)) > 48 || Math.Abs(((a >> 8) & 255) - ((b >> 8) & 255)) > 7 || Math.Abs((a & 255) - (b & 255)) > 6;

	internal static void Upscale(tInt32[] aSource, tV2 aSize, tV2 aOrigin, tV2 aSpan, tInt32[] aTarget)
	{
		var Width = aSpan.X * 3;
		
		System.Threading.Tasks.Parallel.For(
			0,
			aSpan.Y,
			Y =>
			{
				Span<tInt32> Pixels = stackalloc tInt32[9];
				Span<tInt32> Yuvs = stackalloc tInt32[9];
				Span<tInt32> Block = stackalloc tInt32[9];

				for (var X = 0; X < aSpan.X; X++)
				{
					for (var I = 0; I < 9; I++)
					{
						var U = aOrigin.X + Math.Clamp(X + I % 3 - 1, 0, aSpan.X - 1);
						var V = aOrigin.Y + Math.Clamp(Y + I / 3 - 1, 0, aSpan.Y - 1);
						Pixels[I] = aSource[V * aSize.X + U];
						Yuvs[I] = Yuv(Pixels[I]);
					}

					BuildBlock(Pixels, Yuvs, Block);
					for (var I = 0; I < 3; I++) { Block.Slice(I * 3, 3).CopyTo(aTarget.AsSpan((Y * 3 + I) * Width + X * 3, 3)); }
				}
			}
		);
	}

	private static void BuildBlock(ReadOnlySpan<tInt32> aPixels, ReadOnlySpan<tInt32> aYuvs, Span<tInt32> aBlock)
	{
		ReadOnlySpan<tInt32> Orders = [0, 1, 2, 3, 4, 5, 6, 7, 8, 2, 5, 8, 1, 4, 7, 0, 3, 6, 8, 7, 6, 5, 4, 3, 2, 1, 0, 6, 3, 0, 7, 4, 1, 8, 5, 2];
		aBlock[4] = aPixels[4];
		var Pattern = 0;
		
		for (var I = 0; I < 9; I++)
		{
			if (Different(aYuvs[I], aYuvs[4])) { Pattern |= 1 << I; }
		}

		if (
			Pattern == 0 && aPixels[0] == aPixels[4] && aPixels[1] == aPixels[4] && aPixels[2] == aPixels[4]
			&& aPixels[3] == aPixels[4] && aPixels[5] == aPixels[4] && aPixels[6] == aPixels[4] && aPixels[7] == aPixels[4] && aPixels[8] == aPixels[4]
		)
		{
			aBlock.Fill(aPixels[4]);
			return;
		}

		for (var Rotation = 0; Rotation < 4; Rotation++)
		{
			var Order = Orders.Slice(Rotation * 9, 9);
			var Mask = 0;
			for (var I = 0; I < 9; I++) { Mask |= ((Pattern >> Order[I]) & 1) << (I > 4 ? I - 1 : I); }
			
			var Neighbours = (Different(aYuvs[Order[1]], aYuvs[Order[5]]) ? cAboveRight : 0)
			| (Different(aYuvs[Order[7]], aYuvs[Order[3]]) ? cBelowLeft : 0)
			| (Different(aYuvs[Order[3]], aYuvs[Order[1]]) ? cLeftAbove : 0);
			
			var Index = (Neighbours * 256 + Mask) * 2;
			aBlock[Order[0]] = Blend(aPixels[4], aPixels[Order[0]], aPixels[Order[3]], aPixels[Order[1]], cWeights[Index]);
			aBlock[Order[1]] = Blend(aPixels[4], aPixels[Order[0]], aPixels[Order[3]], aPixels[Order[1]], cWeights[Index + 1]);
		}
	}

	private static tInt32 Blend(tInt32 aCenter, tInt32 aDiagonal, tInt32 aLeft, tInt32 aAbove, tInt32 aWeights)
	{
		var CenterWeight = aWeights & 255;
		var DiagonalWeight = (aWeights >> 8) & 255;
		var LeftWeight = (aWeights >> 16) & 255;
		var AboveWeight = (aWeights >> 24) & 255;
		var Low = ((aCenter & 0x00ff00ff) * CenterWeight + (aDiagonal & 0x00ff00ff) * DiagonalWeight + (aLeft & 0x00ff00ff) * LeftWeight + (aAbove & 0x00ff00ff) * AboveWeight) >> 4;
		var High = (((aCenter >> 8) & 0x00ff00ff) * CenterWeight + ((aDiagonal >> 8) & 0x00ff00ff) * DiagonalWeight + ((aLeft >> 8) & 0x00ff00ff) * LeftWeight + ((aAbove >> 8) & 0x00ff00ff) * AboveWeight) << 4;
		return (Low & 0x00ff00ff) | (High & unchecked((tInt32)0xff00ff00));
	}
}