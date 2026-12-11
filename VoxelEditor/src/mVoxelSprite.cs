using System;
using System.IO;
using static mV3;
using static mVoxelRenderer;

public static partial class mVoxelSprite
{
	public const tInt32 cMaxEdge = 256;
	public static tBool IsEdge(tInt32 aEdge) => aEdge >= 1 && aEdge <= cMaxEdge && (aEdge & (aEdge - 1)) == 0;
	public static tInt32 CubeEdge(tInt32 aMinimum)
	{
		if (aMinimum < 1 || aMinimum > cMaxEdge) { throw new ArgumentOutOfRangeException(nameof(aMinimum)); }
		var Edge = 1;
		while (Edge < aMinimum) { Edge <<= 1; }
		return Edge;
	}
	public static void ValidateSize(tV3 aSize)
	{
		if (aSize.X != aSize.Y || aSize.Y != aSize.Z || !IsEdge(aSize.X)) { throw new ArgumentException($"Voxel cubes require a power-of-two edge length (1 to {cMaxEdge}).", nameof(aSize)); }
	}
	public static tBool TryGetEdge(tText aPath, out tInt32 aEdge)
	{
		if (TryGetDimensions(aPath, out var Size)) { aEdge = Size.X; return true; }
		aEdge = 0;
		return false;
	}
	public static tColor[,,] Create(tInt32 aEdge) => Create(V3(aEdge));
	public static tColor[,,] Create(tV3 aSize)
	{
		ValidateSize(aSize);
		return new tColor[aSize.X, aSize.Y, aSize.Z];
	}
	public static tColor[,,] Load(tText aPath) => mVoxelAnimation.Load(aPath).Frames[0].Voxels;
	public static void Save(tText aPath, tColor[,,] aVoxels) => mVoxelAnimation.Save(aPath, mVoxelAnimation.Create(aVoxels));
}