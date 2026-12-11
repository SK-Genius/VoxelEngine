using System;
using System.Collections.Generic;
using static mV2;
using static mV3;
using static mVoxelRenderer;

// Resolve edit targets from the source grid and the camera's discrete voxel pattern.
// This query creates no render buffers and needs no GPU pixel data.
public sealed class mVoxelSurfacePicker
{
	private readonly record struct tHit(tV3 Position, tInt32 Depth, tInt32 Order)
	{
		internal static readonly tHit Missing = new(default, tInt32.MaxValue, -1);
	}

	private readonly tColor[,,] Source;
	private readonly tCamera Camera;
	private readonly tSmoothingMode Mode;
	private readonly tInt32 Scale;
	private readonly tV3 Size;
	private readonly tV3 SourceHalf;
	private readonly tV2 FullSize;
	private readonly tSpritePlacement Placement;
	private readonly tV3 GridProjection;
	private readonly tV2 PatternOrigin;
	private readonly (tV2 Offset, tInt32 Depth)[] Pattern;
	private readonly Dictionary<tV3, tInt32> DepthPhases = new();
	private readonly tV3 DepthColumn;
	private readonly tV3 RayStep;
	private readonly tInt32 DepthStep;
	private readonly tV3 Modulus;
	private readonly tNat8 Materials;

	public mVoxelSurfacePicker(tColor[,,] aSource, tCamera aCamera, tV2 aCanvas, tV3 aCenter, tBool aSmoothing)
	{
		Source = aSource;
		Materials = MaterialMask(aSource);
		Camera = aCamera;
		Mode = aSmoothing ? CustomColors(aSource).SmoothMode : tSmoothingMode.Off;
		Scale = Mode == tSmoothingMode.Off ? 1 : SmoothingScale(Mode);
		var RawSize = aSource.GetSize();
		SourceHalf = RawSize >> 1;
		Size = mVoxelSmoothing.ScaledSize(RawSize, Mode);
		var ParityOffset = RawSize % 2 - V3(1);
		var PaddedSize = RawSize - ParityOffset + V3(SmoothingExpands(Mode) ? 2 : 0);
		FullSize = GetSpriteSize(PaddedSize, Camera.M);
		Placement = SpritePlacement(aCanvas, FullSize, -aCenter * Camera.M, Camera);
		GridProjection = (-(Size >> 1) + (Scale == 1 ? V3() : ParityOffset)) * Camera.M;
		var PatternSize = Camera.NormalPattern.GetSize();
		PatternOrigin = (FullSize * Scale - PatternSize) >> 1;
		var Taps = new List<(tV2 Offset, tInt32 Depth)>();

		for (var Y = 0; Y < PatternSize.Y; Y++)
		{
			for (var X = 0; X < PatternSize.X; X++)
			{
				if (Camera.NormalPattern[X, Y] != tAxis._)
				{
					Taps.Add((V2(X, Y), Camera.DeepPattern[X, Y]));
				}
			}
		}

		Pattern = Taps.ToArray();
		DepthColumn = V3(0, 0, 1) * Camera.InvM;
		var Divisor = Gcd(Gcd(DepthColumn.X, DepthColumn.Y), DepthColumn.Z);
		DepthStep = Math.Abs(Camera.Det) / Divisor;
		RayStep = DepthColumn * Math.Sign(Camera.Det) / Divisor;
		Modulus = V3(Math.Abs(Camera.Det));

		// For each possible depth residue, record which inverse-projected XY
		// numerators can be completed to an integer voxel position.
		for (var Depth = 0; Depth < DepthStep; Depth++)
		{
			DepthPhases.Add((-DepthColumn * Depth) % Modulus, Depth);
		}
	}

	public tBool TryPick(tV2 aPixel, out tV3 aPosition)
	{
		aPosition = default;
		
		if ((Materials & 3) == 0 || !aPixel.IsInRange(Placement.TargetMin, Placement.TargetMax - V2(1)))
		{
			return false;
		}

		// Trace uses the pattern origin of the full sprite.
		var Pixel = Placement.Sample(aPixel, Camera) + Placement.Clip;
		var Glass = (Materials & 2) != 0 && ((aPixel.X + aPixel.Y) & 1) == 0;
		var (Opaque, Transparent) = Scale == 1 ? Trace(Pixel, Glass) : TraceSmoothed(Pixel, Glass);
		var Hit = Transparent.Depth <= Opaque.Depth ? Transparent : Opaque;
		
		if (Hit.Order < 0)
		{
			return false;
		}

		aPosition = Hit.Position - SourceHalf;
		return true;
	}

	private (tHit Opaque, tHit Transparent) Trace(tV2 aPixel, tBool aGlass)
	{
		var Opaque = tHit.Missing;
		var Transparent = tHit.Missing;
		var Projected = aPixel - PatternOrigin - GridProjection.XY();

		foreach (var (Offset, PatternDepth) in Pattern)
		{
			var Numerator = V3(Projected - Offset, 0) * Camera.InvM;
			
			if (!DepthPhases.TryGetValue(Numerator % Modulus, out var Phase))
			{
				continue;
			}

			var Origin = (Numerator + DepthColumn * Phase) / Camera.Det;
			var First = tInt32.MinValue;
			var Last = tInt32.MaxValue;

			if (
				!Clip(Origin.X, RayStep.X, Size.X, ref First, ref Last)
				|| !Clip(Origin.Y, RayStep.Y, Size.Y, ref First, ref Last)
				|| !Clip(Origin.Z, RayStep.Z, Size.Z, ref First, ref Last)
			)
			{
				continue;
			}

			var P = Origin + RayStep * First;
			var Depth = Phase + First * DepthStep + GridProjection.Z + PatternDepth;

			for (var I = First; I <= Last; I++, P += RayStep, Depth += DepthStep)
			{
				var Limit = Scale == 1 ? Math.Min(Opaque.Depth, Transparent.Depth)
				: !aGlass ? Opaque.Depth
				: (Materials & 1) == 0 ? Transparent.Depth
				: Math.Max(Opaque.Depth, Transparent.Depth);
				
				if (Depth > Limit)
				{
					break;
				}

				var Color = Scale == 1 ? Source[P.X, P.Y, P.Z] : mVoxelSmoothing.SampleScaledColor(Source, P, Mode);
				
				if (Color.IsEmpty() || !aGlass && Color.IsTransparent())
				{
					continue;
				}

				ref var Best = ref (Color.IsTransparent() ? ref Transparent : ref Opaque);
				var Order = (P.Z * Size.Y + P.Y) * Size.X + P.X;

				if (Depth < Best.Depth || Depth == Best.Depth && Order > Best.Order)
				{
					Best = new(P, Depth, Order);
				}
			}
		}

		return (Opaque, Transparent);
	}

	private (tHit Opaque, tHit Transparent) TraceSmoothed(tV2 aPixel, tBool aGlass)
	{
		Span<tHit> Opaque = stackalloc tHit[9];
		Span<tHit> Transparent = stackalloc tHit[9];
		var OpaqueCount = 0;
		var TransparentCount = 0;

		for (var Y = 0; Y < Scale; Y++)
		{
			for (var X = 0; X < Scale; X++)
			{
				var (Solid, Glass) = Trace(aPixel * Scale + V2(X, Y), aGlass);
				
				if (Solid.Order >= 0)
				{
					Opaque[OpaqueCount++] = Solid;
				}

				if (Glass.Order >= 0)
				{
					Transparent[TransparentCount++] = Glass;
				}
			}
		}

		return (Reduce(Opaque[..OpaqueCount], aPixel), Reduce(Transparent[..TransparentCount], aPixel));
	}

	private tHit Reduce(ReadOnlySpan<tHit> aSamples, tV2 aPixel)
	{
		if (aSamples.Length * 2 <= Scale * Scale)
		{
			return tHit.Missing;
		}

		var Sum = 0;
		
		foreach (var Sample in aSamples)
		{
			Sum += Sample.Depth;
		}

		var Offset = Camera.DepthOffset;
		var Depth = (tInt32)Math.Round((Sum / (tReal64)aSamples.Length - Offset) / Scale + Offset);
		var Projected = V3(aPixel - FullSize / 2, Depth - Offset);
		var Estimated = Projected * Camera.InvM / Camera.Det + SourceHalf;
		var Distance = tInt32.MaxValue;
		var Best = tHit.Missing;

		foreach (var Sample in aSamples)
		{
			var P = mVoxelSmoothing.SourcePosition(Source, Sample.Position, Mode);
			var D = (P - Estimated).Length2();
			
			if (D < Distance)
			{
				Distance = D;
				Best = new(P, Depth, Sample.Order);
			}
		}

		return Best;
	}

	private static tBool Clip(tInt32 aOrigin, tInt32 aStep, tInt32 aLength, ref tInt32 aFirst, ref tInt32 aLast)
	{
		if (aStep == 0)
		{
			return aOrigin >= 0 && aOrigin < aLength;
		}

		if (aStep < 0)
		{
			aOrigin = aLength - 1 - aOrigin;
			aStep = -aStep;
		}

		aFirst = Math.Max(aFirst, -mMath.Div(aOrigin, aStep));
		aLast = Math.Min(aLast, mMath.Div(aLength - 1 - aOrigin, aStep));
		return aFirst <= aLast;
	}

	private static tInt32 Gcd(tInt32 a, tInt32 b)
	{
		while (b != 0)
		{
			(a, b) = (b, a % b);
		}

		return Math.Abs(a);
	}
}