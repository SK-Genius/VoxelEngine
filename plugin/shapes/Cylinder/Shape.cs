using System;
using System.Numerics;
using static mVoxelShapes;

public sealed class mCylinderShape : iShapePlugin
{
	public tDescriptor Descriptor { get; } = new("cylinder", "Cylinder", "Cylinder fitted to the editable bounding box.", StandardParameters);
	public tReal32 Distance(Vector3 aPoint, Vector3 aSize, tValues aParameters)
	{
		var Radial = MathF.Sqrt(MathF.Pow(aPoint.X / (aSize.X / 2), 2) + MathF.Pow(aPoint.Y / (aSize.Y / 2), 2));
		return MathF.Max((Radial - 1) * MathF.Min(aSize.X, aSize.Y) / 2, MathF.Abs(aPoint.Z) - aSize.Z / 2);
	}
}