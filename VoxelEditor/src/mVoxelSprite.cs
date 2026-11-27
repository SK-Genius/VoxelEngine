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
	public static tColor[,,] Load(tText aPath)
	{
		if (!IsVxx(aPath)) { throw new InvalidDataException("Voxel files use .vxx exclusively."); }
		return Decode(File.ReadAllBytes(aPath));
	}
	public static void Save(tText aPath, tColor[,,] aVoxels)
	{
		if (!IsVxx(aPath)) { throw new InvalidDataException("Voxel files use .vxx exclusively."); }
		SaveAtomic(aPath, Encode(aVoxels));
	}
	private static void SaveAtomic(tText aPath, tNat8[] aBytes)
	{
		var PathName = Path.GetFullPath(aPath);
		Directory.CreateDirectory(Path.GetDirectoryName(PathName)!);
		var Temporary = PathName + "." + Guid.NewGuid().ToString("N") + ".tmp";
		
		try { File.WriteAllBytes(Temporary, aBytes); File.Move(Temporary, PathName, overwrite: true); }
		finally { if (File.Exists(Temporary)) { File.Delete(Temporary); } }
	}
}