using static mV3;
using static mVoxelRenderer;

internal static class mVoxelView
{
	internal static void Apply(ref tRenderEnv aEnvironment)
	{
		aEnvironment.Dir = aEnvironment.Matrixes.GetLength(0) / 2;
		// The lower angle indices look down from +Z; larger indices look up from -Z.
		aEnvironment.Angle = (aEnvironment.Matrixes.GetLength(1) - 1) / 3;
		aEnvironment._SetLightDirection(V3(5, -3, -9))._Update();
	}
}