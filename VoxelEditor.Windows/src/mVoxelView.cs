using System;
using System.Numerics;
using static mPointLighting;
using static mV3;
using static mVoxelRenderer;

internal static class mVoxelView
{
	// Reference for the light controls: the default isometric view of Patterns4.
	private static readonly (Vector3 Right, Vector3 Up, Vector3 Depth) cLightBasis =
	Basis(new(1, 1, 0), new(-2, 2, 3), -1);

	internal static void Apply(ref tRenderEnv aEnvironment)
	{
		aEnvironment.Dir = aEnvironment.Matrixes.GetLength(0) / 2;
		// The lower angle indices look down from +Z; larger indices look up from -Z.
		aEnvironment.Angle = (aEnvironment.Matrixes.GetLength(1) - 1) / 3;
		aEnvironment._SetLightDirection(mVoxelEnvironment.tSceneLighting.Default.Direction)._Update();
	}

	internal static tV3 LightForCamera(tCamera aCamera, tV3 aLight)
	{
		if (aLight == V3() || aCamera.Det == 0) { return aLight; }
		var M = aCamera.M;
		var View = Basis(Vector(M.X), Vector(M.Y), Math.Sign(aCamera.Det));
		// The renderer stores light directions with the Z sign reversed.
		var Light = Vector(V3(aLight.X, aLight.Y, -aLight.Z));
		
		var Rotated =
		View.Right * Vector3.Dot(cLightBasis.Right, Light)
		+ View.Up * Vector3.Dot(cLightBasis.Up, Light)
		+ View.Depth * Vector3.Dot(cLightBasis.Depth, Light);
		
		var Scale = 9 / MathF.Max(MathF.Abs(Rotated.X), MathF.Max(MathF.Abs(Rotated.Y), MathF.Abs(Rotated.Z)));
		return V3(Quantize(Rotated.X * Scale), Quantize(Rotated.Y * Scale), Quantize(-Rotated.Z * Scale));
		
		static tInt32 Quantize(tReal32 aValue) => (tInt32)MathF.Round(aValue, MidpointRounding.AwayFromZero);
	}

	private static (Vector3 Right, Vector3 Up, Vector3 Depth) Basis(Vector3 aRight, Vector3 aUp, tInt32 aHandedness)
	{
		var Right = Vector3.Normalize(aRight);
		// The integer pattern can skew the screen axes and stretch depth.
		var Depth = aHandedness * Vector3.Normalize(Vector3.Cross(Right, aUp));
		return (Right, aHandedness * Vector3.Cross(Depth, Right), Depth);
	}
}