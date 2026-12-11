using System;
using System.Numerics;
using static mVoxelShapes;

public sealed class mBoxShape : iShapePlugin
{
	public tDescriptor Descriptor { get; } = new("box", "Cuboid", "Cuboid fitted to the editable bounding box.", StandardParameters);
	public tReal32 Distance(Vector3 aPoint, Vector3 aSize, tValues aParameters)
	{
		var D = Vector3.Abs(aPoint) - aSize / 2;
		return MathF.Max(D.X, MathF.Max(D.Y, D.Z));
	}
}