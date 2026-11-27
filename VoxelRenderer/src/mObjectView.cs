using System;
using static mM3x3;
using static mV2;
using static mV3;
using static mVoxelRenderer;

// A sprite keeps the depth units of its chosen perspective. Only its depth
// origin changes when it joins the scene; no depth scale is applied.
public readonly record struct tObjectView(tCamera Scene, tCamera Local, tInt32 Cosine, tInt32 Sine)
{
	public tInt32 DepthOffset => Scene.DepthOffset - Local.DepthOffset;

	private static tV3 Apply(tV3 aP, tM3x3 aM, tInt32 aDivisor = 1)
	{
		tInt32 Axis(tV3 R)
		{
			var N = (tInt64)R.X * aP.X + (tInt64)R.Y * aP.Y + (tInt64)R.Z * aP.Z;
			var Q = N / aDivisor;
			return checked((tInt32)(Q - (N % aDivisor != 0 && (N < 0) != (aDivisor < 0) ? 1 : 0)));
		}
		
		return V3(Axis(aM.X), Axis(aM.Y), Axis(aM.Z));
	}

	public const tInt32 RotationScale = 16384;
	public tV3 ToWorld(tV3 aP) => Apply(aP, M3x3(V3(Cosine, -Sine, 0), V3(Sine, Cosine, 0), V3(0, 0, RotationScale)), RotationScale);

	public (tInt8 U, tInt8 V) Normal((tInt8 U, tInt8 V) aNormal)
	{
		var N = ToWorld(GetNormal3D(aNormal, Local));
		var Length = Math.Sqrt((tReal64)N.X * N.X + (tReal64)N.Y * N.Y + (tReal64)N.Z * N.Z);
		return Length == 0 ? default : ((tInt8)Math.Round(N.X * 127 / Length), (tInt8)Math.Round(-N.Y * 127 / Length));
	}

	public (tV3 Min, tV3 Max) Bounds(tV3 aMin, tV3 aMax, tV3 aCenter)
	{
		var Min = V3(tInt32.MaxValue);
		var Max = V3(tInt32.MinValue);
		
		for (var I = 0; I < 8; I++)
		{
			var P = aCenter + ToWorld(V3((I & 1) == 0 ? aMin.X : aMax.X, (I & 2) == 0 ? aMin.Y : aMax.Y, (I & 4) == 0 ? aMin.Z : aMax.Z) - aCenter);
			Min = mV3.Min(Min, P);
			Max = mV3.Max(Max, P);
		}
		
		return (Min, Max);
	}

	public tV2 ShadowSize(tV3 aSize, tV3 aLight)
	{
		var Box = Bounds(-aSize / 2 - V3(1), aSize / 2 + V3(1), V3());
		return GetShadowSize(Box.Max - Box.Min + V3(3), aLight);
	}

	public void Resolve(tSprite aSprite, tV2 aFullSize, tV2 aClip)
	{
		for (var X = 0; X < aSprite.Size.X; X++)
		{
			for (var Y = 0; Y < aSprite.Size.Y; Y++)
			{
				if (aSprite.Color[X, Y].IsEmpty()) { continue; }
				var P = V3(V2(X, Y) * Local.Step + aClip - aFullSize / 2, aSprite.Deep[X, Y] - Local.DepthOffset) * Local.InvM / Local.Det;
				var Bits = aSprite.PosBits[X, Y];
				tInt32 Correct(tInt32 V, tInt32 B) => (V & 3) == B ? V : ((V + 1) & 3) == B ? V + 1 : ((V - 1) & 3) == B ? V - 1 : V + 2;
				P = ToWorld(V3(Correct(P.X, (Bits >> 4) & 3), Correct(P.Y, (Bits >> 2) & 3), Correct(P.Z, Bits & 3)));
				aSprite.PosBits[X, Y] = (tNat8)(((P.X & 3) << 4) | ((P.Y & 3) << 2) | (P.Z & 3));
				aSprite.Deep[X, Y] = (tInt16)Math.Clamp(aSprite.Deep[X, Y] + DepthOffset, tInt16.MinValue, tInt16.MaxValue - 1);
				aSprite.Normal[X, Y] = Normal(aSprite.Normal[X, Y]);
			}
		}
		
		if (aSprite.Transparent is { } Layer) { Resolve(Layer.Sprite, aFullSize, aClip); }
	}
}

public static partial class mVoxelRenderer
{
	public static tObjectView? ObjectView(tRenderEnv aEnv, tReal32 aYaw)
	{
		var Steps = 4 * aEnv.Matrixes.GetLength(0);
		var Turn = (tInt32)Math.Round(aYaw * Steps / 360f);
		var Angle = -Turn * 2 * Math.PI / Steps;
		var Camera = aEnv.Camera;
		Camera.PixelStep = 1;
		Camera.PixelSamples = 1;
		return Turn % Steps == 0 ? null : new(Camera, CameraAt(aEnv, aEnv.Dir + Turn), (tInt32)Math.Round(Math.Cos(Angle) * tObjectView.RotationScale), (tInt32)Math.Round(Math.Sin(Angle) * tObjectView.RotationScale));
	}

	public static tCamera CameraAt(tRenderEnv aEnv, tInt32 aDirection)
	{
		var Quarter = aEnv.Matrixes.GetLength(0);
		var Dir = (aDirection % (4 * Quarter) + 4 * Quarter) % (4 * Quarter);
		var M = aEnv.Matrixes[Dir % Quarter, aEnv.Angle];
		for (var I = Dir; I >= Quarter; I -= Quarter) { M *= cRotRight; }
		var (Inverse, Determinant) = M.Inverse();
		
		return new()
		{
			M = M,
			InvM = Inverse,
			Det = Determinant,
			DepthOffset = M.Z.Abs().Sum() / (2 * aEnv.PatternScale),
			PixelStep = 1,
			NormalPattern = aEnv.NormalPatterns[Dir % Quarter, aEnv.Angle],
			DeepPattern = aEnv.DeepPatterns[Dir % Quarter, aEnv.Angle],
		};
	}
}