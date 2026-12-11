using System;
using System.Numerics;
using static mVoxelShapes;

public sealed class mConeShape : iShapePlugin
{
	public tDescriptor Descriptor { get; } = new("cone", "Cone", "Cone fitted to the editable bounding box.", [..StandardParameters, new("tip", "Tip width (%)", "Zero creates a pointed cone; 100 creates a cylinder.", tParameterType.Integer, tValue.Int(0), 0, 100)]);
	public tReal32 Distance(Vector3 aPoint, Vector3 aSize, tValues aParameters)
	{
		var Tip = aParameters.Int("tip") / 100f;
		var Radius = 1 - (1 - Tip) * (aPoint.Z / aSize.Z + .5f);
		var Radial = MathF.Sqrt(MathF.Pow(aPoint.X / (aSize.X / 2), 2) + MathF.Pow(aPoint.Y / (aSize.Y / 2), 2));
		return MathF.Max((Radial - Radius) * MathF.Min(aSize.X, aSize.Y) / 2, MathF.Abs(aPoint.Z) - aSize.Z / 2);
	}
}