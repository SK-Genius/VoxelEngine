using System;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.IO;
using static mV3;
using static mVoxelRenderer;

public static partial class mVoxelSprite
{
	public const tText cExtension = ".vxx";
	private const tNat8 cRun = 0x80;
	private static readonly ConcurrentDictionary<tText, (tInt64 Modified, tInt64 Length, tV3 Size)> cSizes = new(StringComparer.OrdinalIgnoreCase);
	public static tBool IsVxx(tText aPath) => Path.GetExtension(aPath).Equals(cExtension, StringComparison.OrdinalIgnoreCase);
	public static tBool IsFile(tText aPath) => IsVxx(aPath);
	public static tBool TryGetDimensions(tText aPath, out tV3 aSize)
	{
		aSize = default;
		if (!IsVxx(aPath)) { return false; }
		
		try
		{
			var Info = new FileInfo(aPath);
			if (!Info.Exists || Info.Length < 9) { return false; }
			if (cSizes.TryGetValue(Info.FullName, out var Cached) && Cached.Modified == Info.LastWriteTimeUtc.Ticks && Cached.Length == Info.Length) { aSize = Cached.Size; return true; }
			Span<tNat8> Header = stackalloc tNat8[6];
			using var Input = File.OpenRead(aPath);
			Input.ReadExactly(Header);
			aSize = Dimensions(Header);
			cSizes[Info.FullName] = (Info.LastWriteTimeUtc.Ticks, Info.Length, aSize);
			return true;
		}
		catch (Exception Error) when (Error is IOException or UnauthorizedAccessException or ArgumentException) { return false; }
	}

	private static tV3 Dimensions(ReadOnlySpan<tNat8> aBytes)
	{
		if (aBytes.Length < 6) { throw new InvalidDataException("VXX: The dimension header is incomplete."); }
		var Size = V3(BinaryPrimitives.ReadUInt16LittleEndian(aBytes), BinaryPrimitives.ReadUInt16LittleEndian(aBytes[2..]), BinaryPrimitives.ReadUInt16LittleEndian(aBytes[4..]));
		if (Size.X != Size.Y || Size.Y != Size.Z || !IsEdge(Size.X)) { throw new InvalidDataException("VXX: Expected a cube with a power-of-two edge length from 1 to 256."); }
		return Size;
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

	public static tNat8[] Encode(tColor[,,] aVoxels)
	{
		var Size = aVoxels.GetSize();
		if (Size.X != Size.Y || Size.Y != Size.Z || !IsEdge(Size.X)) { throw new InvalidDataException("VXX: Expected a cube with a power-of-two edge length from 1 to 256."); }
		var Colors = CustomColors(aVoxels);
		if (!Enum.IsDefined(Colors.SmoothMode)) { throw new InvalidDataException("VXX: Invalid smoothing mode."); }
		if (Colors.First.Value is < 1 or > 125 || Colors.Second.Value is < 1 or > 125) { throw new InvalidDataException("Custom defaults must be color indices from 1 to 125."); }
		using var Output = new MemoryStream();
		Span<tNat8> Header = stackalloc tNat8[6];
		BinaryPrimitives.WriteUInt16LittleEndian(Header, (ushort)Size.X);
		BinaryPrimitives.WriteUInt16LittleEndian(Header[2..], (ushort)Size.Y);
		BinaryPrimitives.WriteUInt16LittleEndian(Header[4..], (ushort)Size.Z);
		Output.Write(Header);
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
		var Extended = Colors.SmoothMode > tSmoothingMode.Shrink3;
		if (Extended) { Output.WriteByte((tNat8)Colors.SmoothMode); }
		Output.WriteByte((tNat8)(Colors.First.Value | (Colors.Smoothing ? 128 : 0)));
		Output.WriteByte((tNat8)(Colors.Second.Value | (Extended ? 128 : 0)));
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

	public static tColor[,,] Decode(tNat8[] aBytes)
	{
		if (aBytes.Length < 9) { throw new InvalidDataException("VXX: Header, voxel data, or color bytes are missing."); }
		var Size = Dimensions(aBytes);
		var Volume = (tInt64)Size.X * Size.Y * Size.Z;
		if (Volume > (aBytes.LongLength - 8) * 257) { throw new InvalidDataException("VXX: The data stream is too short for the dimensions."); }
		var Extended = (aBytes[^1] & 128) != 0;
		var Mode = Extended ? (tSmoothingMode)aBytes[^3] : (aBytes[^2] & 128) != 0 ? tSmoothingMode.Shrink3 : tSmoothingMode.Off;
		if (!Enum.IsDefined(Mode) || Extended && (Mode <= tSmoothingMode.Shrink3 || (aBytes[^2] & 128) == 0)) { throw new InvalidDataException("VXX: Invalid smoothing mode."); }
		if ((aBytes[^2] & 127) is < 1 or > 125 || (aBytes[^1] & 127) is < 1 or > 125) { throw new InvalidDataException("Custom defaults must be color indices from 1 to 125."); }
		var Result = new tColor[Size.X, Size.Y, Size.Z];
		var Offset = 6;
		var End = aBytes.Length - (Extended ? 3 : 2);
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
						else { if (!HasLast) { throw new InvalidDataException("VXX: Repetition without a preceding voxel type."); } Remaining = Count + 1; }
					}
				}
				
				Result[X, Y, Z].Value = Last;
			}
		);
		
		if (Remaining != 0 || Offset != End) { throw new InvalidDataException("VXX: The run lengths do not match the dimensions."); }
		CustomColors(Result).First = new() { Value = (tNat8)(aBytes[^2] & 127) };
		CustomColors(Result).Second = new() { Value = (tNat8)(aBytes[^1] & 127) };
		CustomColors(Result).SmoothMode = Mode;
		return Result;
		tNat8 Read() => Offset < End ? aBytes[Offset++] : throw new InvalidDataException("VXX: Incomplete voxel data or run length.");
	}
}