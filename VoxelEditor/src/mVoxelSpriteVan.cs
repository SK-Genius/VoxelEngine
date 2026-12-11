using System;
using System.Collections.Concurrent;
using System.IO;
using static mV3;
using static mVoxelRenderer;

public static partial class mVoxelSprite
{
	public const tText cExtension = mVoxelAnimation.cExtension;
	private const tNat8 cRun = 0x80;
	private static readonly ConditionalWeakTable<tColor[,,], mVoxelAnimation.tOrigin> cOrigins = new();
	public static mVoxelAnimation.tOrigin GetOrigin(tColor[,,] aVoxels) =>
	cOrigins.TryGetValue(aVoxels, out var Origin) ? Origin : mVoxelAnimation.tOrigin.Default;
	public static void SetOrigin(tColor[,,] aVoxels, mVoxelAnimation.tOrigin aOrigin)
	{
		if (aOrigin == mVoxelAnimation.tOrigin.Default) { cOrigins.Remove(aVoxels); }
		else { cOrigins.AddOrUpdate(aVoxels, aOrigin); }
	}
	private static readonly ConcurrentDictionary<tText, (tInt64 Modified, tInt64 Length, tV3 Size)> cSizes = new(StringComparer.OrdinalIgnoreCase);
	public static tBool IsFile(tText aPath) => mVoxelAnimation.IsFile(aPath);
	public static tBool TryGetDimensions(tText aPath, out tV3 aSize)
	{
		aSize = default;
		if (!IsFile(aPath)) { return false; }
		
		try
		{
			var Info = new FileInfo(aPath);
			if (!Info.Exists || Info.Length < mVoxelAnimation.cHeaderSize + 6) { return false; }
			if (cSizes.TryGetValue(Info.FullName, out var Cached) && Cached.Modified == Info.LastWriteTimeUtc.Ticks && Cached.Length == Info.Length) { aSize = Cached.Size; return true; }
			using var Input = File.OpenRead(aPath);
			aSize = mVoxelAnimation.ReadHeader(Input).Size;
			cSizes[Info.FullName] = (Info.LastWriteTimeUtc.Ticks, Info.Length, aSize);
			return true;
		}
		catch (Exception Error) when (Error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException) { return false; }
	}

	// Morton order: x contributes bit 0, y bit 1 and z bit 2 of each level.
	private static void Morton(tV3 aSize, Action<tInt32, tInt32, tInt32> aVisit)
	{
		Visit(0, 0, 0, aSize.X);
		
		void Visit(tInt32 X, tInt32 Y, tInt32 Z, tInt32 N)
		{
			if (N == 1) { aVisit(X, Y, Z); return; }
			var Half = N / 2;
			for (var Child = 0; Child < 8; Child++) { Visit(X + ((Child & 1) != 0 ? Half : 0), Y + ((Child & 2) != 0 ? Half : 0), Z + ((Child & 4) != 0 ? Half : 0), Half); }
		}
	}

	public static tNat8[] Encode(tColor[,,] aVoxels) => mVoxelAnimation.Encode(mVoxelAnimation.Create(aVoxels));
	public static tColor[,,] Decode(tNat8[] aBytes) => mVoxelAnimation.Decode(aBytes).Frames[0].Voxels;
	internal static tNat8[] EncodePayload(tColor[,,] aVoxels)
	{
		var Size = aVoxels.GetSize();
		ValidateSize(Size);
		using var Output = new MemoryStream();
		var Last = (tNat8)0;
		var Count = 0;
		
		Morton(
			Size,
			(X, Y, Z) =>
			{
				var Value = aVoxels[X, Y, Z].Value;
				if (Count > 0 && Value != Last) { Flush(); }
				Last = Value;
				Count++;
			}
		);
		
		Flush();
		return Output.ToArray();
		void Literal() { Output.WriteByte(Last); if (Last == cRun) { Output.WriteByte(0); } }
		
		void Flush()
		{
			if (Count == 0) { return; }
			Literal();
			Count--;
			while (Count >= 3) { var Repeat = Math.Min(257, Count); Output.WriteByte(cRun); Output.WriteByte((tNat8)(Repeat - 2)); Count -= Repeat; }
			while (Count > 0) { Literal(); Count--; }
		}
	}

	internal static tColor[,,] DecodePayload(tV3 aSize, tNat8[] aBytes)
	{
		ValidateSize(aSize);
		var Size = aSize;
		var Volume = (tInt64)Size.X * Size.Y * Size.Z;
		if (Volume > aBytes.LongLength * 257) { throw new InvalidDataException("VAN: The data stream is too short for the dimensions."); }
		var Result = new tColor[Size.X, Size.Y, Size.Z];
		var Offset = 0;
		var End = aBytes.Length;
		var Last = (tNat8)0;
		var HasLast = false;
		var Remaining = 0;
		
		Morton(
			Size,
			(X, Y, Z) =>
			{
				if (Remaining > 0) { Remaining--; }
				else
				{
					var Value = Read();
					
					if (Value != cRun) { Last = Value; HasLast = true; }
					else
					{
						var Count = Read();
						
						if (Count == 0) { Last = cRun; HasLast = true; }
						else { if (!HasLast) { throw new InvalidDataException("VAN: Repetition without a preceding voxel type."); } Remaining = Count + 1; }
					}
				}
				
				Result[X, Y, Z].Value = Last;
			}
		);
		
		if (Remaining != 0 || Offset != End) { throw new InvalidDataException("VAN: The run lengths do not match the dimensions."); }
		return Result;
		tNat8 Read() => Offset < End ? aBytes[Offset++] : throw new InvalidDataException("VAN: Incomplete voxel data or run length.");
	}
}