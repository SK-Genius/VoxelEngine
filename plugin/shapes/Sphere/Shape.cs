using System;
using System.Numerics;
using static mVoxelShapes;

public sealed class mSphereShape : iShapePlugin
{
	public tDescriptor Descriptor { get; } = new("sphere", "Sphere", "Sphere fitted to the editable bounding box.", StandardParameters);
	public tReal32 Distance(Vector3 aPoint, Vector3 aSize, tValues aParameters)
	{
		var R = aSize / 2;
		return ((aPoint / R).Length() - 1) * MathF.Min(R.X, MathF.Min(R.Y, R.Z));
	}
}