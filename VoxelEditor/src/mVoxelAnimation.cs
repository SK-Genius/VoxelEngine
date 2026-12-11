using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using static mV3;
using static mVoxelRenderer;

public static class mVoxelAnimation
{
	public const tText cExtension = ".van";
	public const tReal32 cDefaultFps = 5;
	public const tInt32 cHeaderSize = 35;
	public enum tMode : tNat8 { Loop, Bouncing, Single, Collection }
	// The file stores the box minimum in voxel indices relative to the origin voxel.
	public readonly record struct tBounds(tV3 Size, tV3 Offset);
	// The editor keeps the position of that voxel relative to the storage cube's center voxel.
	public sealed record tOrigin(tV3 Offset, tBool AtVoxelCenter)
	{
		public static readonly tOrigin Default = new(V3(), true);
	}
	public readonly record struct tHeader(
		tV3 Size,
		tReal32 FramesPerSecond,
		tMode Mode,
		tInt32 FrameCount,
		tNat8 First,
		tNat8 Second,
		tSmoothingMode SmoothMode,
		tBounds Bounds,
		tBool OriginAtVoxelCenter
	);
	public sealed class tFrame
	{
		public required tColor[,,] Voxels;
		public tNat8 Reference;
	}
	public sealed class tClip
	{
		public tReal32 FramesPerSecond = cDefaultFps;
		public tMode Mode;
		public tOrigin Origin = tOrigin.Default;
		public readonly List<tFrame> Frames = new();
		public tClip CopySettings() => new() { FramesPerSecond = FramesPerSecond, Mode = Mode, Origin = Origin };

		public tBounds Bounds
		{
			get
			{
				var Box = CubeBounds();
				return new(Box.Size, V3(CheckedOffset(Box.Offset.X, Origin.Offset.X), CheckedOffset(Box.Offset.Y, Origin.Offset.Y), CheckedOffset(Box.Offset.Z, Origin.Offset.Z)));
			}
		}

		// Frames are editable arrays. Recompute the union instead of retaining stale file bounds.
		internal tBounds CubeBounds()
		{
			if (Frames.Count == 0) { return default; }
			var Size = Frames[0].Voxels.GetSize();
			var Min = Size;
			var Max = V3();

			foreach (var Frame in Frames)
			{
				var Voxels = Frame.Voxels;
				if (Voxels.GetSize() != Size) { throw new InvalidDataException("VAN: Inconsistent frame dimensions."); }

				for (var X = 0; X < Size.X; X++)
				for (var Y = 0; Y < Size.Y; Y++)
				for (var Z = 0; Z < Size.Z; Z++)
				{
					if (Voxels[X, Y, Z].IsEmpty()) { continue; }
					Min = mV3.Min(Min, V3(X, Y, Z));
					Max = mV3.Max(Max, V3(X + 1, Y + 1, Z + 1));
				}
			}

			return Max == V3() ? default : new(Max - Min, Min - Size / 2);
		}
		public tInt32 FrameAt(tReal64 aSeconds, tInt32 aCollectionFrame = 0)
		{
			if (Frames.Count <= 1) { return 0; }
			if (Mode == tMode.Collection) { return Math.Clamp(aCollectionFrame, 0, Frames.Count - 1); }
			var Step = Math.Floor(Math.Max(0, aSeconds) * FramesPerSecond);
			if (Mode == tMode.Single) { return (tInt32)Math.Min(Frames.Count - 1, Step); }
			if (Mode == tMode.Bouncing) { var P = (tInt32)(Step % (2L * (Frames.Count - 1))); return P < Frames.Count ? P : 2 * (Frames.Count - 1) - P; }
			return (tInt32)(Step % Frames.Count);
		}
	}
	public static tBool IsFile(tText? aPath) => Path.GetExtension(aPath ?? "").Equals(cExtension, StringComparison.OrdinalIgnoreCase);
	public static tClip Create(tColor[,,] aVoxels)
	{
		mVoxelSprite.ValidateSize(aVoxels.GetSize());
		var Clip = new tClip { Origin = mVoxelSprite.GetOrigin(aVoxels) };
		Clip.Frames.Add(new() { Voxels = aVoxels });
		return Clip;
	}
	public static tClip Load(tText aPath)
	{
		if (!IsFile(aPath)) { throw new InvalidDataException("Voxel animations use .van."); }
		return Decode(File.ReadAllBytes(aPath));
	}
	public static void Save(tText aPath, tClip aClip)
	{
		if (!IsFile(aPath)) { throw new InvalidDataException("Voxel animations use .van."); }
		var Bytes = Encode(aClip);
		var PathName = Path.GetFullPath(aPath);
		Directory.CreateDirectory(Path.GetDirectoryName(PathName)!);
		var Temporary = PathName + "." + Guid.NewGuid().ToString("N") + ".tmp";
		
		try { File.WriteAllBytes(Temporary, Bytes); File.Move(Temporary, PathName, true); }
		finally { if (File.Exists(Temporary)) { File.Delete(Temporary); } }
	}
	public static tNat8[] Encode(tClip aClip)
	{
		if (aClip.Frames.Count == 0 || !Enum.IsDefined(aClip.Mode) || !tReal32.IsFinite(aClip.FramesPerSecond) || aClip.FramesPerSecond <= 0) { throw new InvalidDataException("VAN: Expected frames, a playback mode and a finite positive frame rate."); }
		var Size = aClip.Frames[0].Voxels.GetSize();
		mVoxelSprite.ValidateSize(Size);
		var Colors = CustomColors(aClip.Frames[0].Voxels);
		if (Colors.First.Value is < 1 or > 125 || Colors.Second.Value is < 1 or > 125 || !Enum.IsDefined(Colors.SmoothMode)) { throw new InvalidDataException("VAN: Invalid material defaults."); }
		using var Output = new MemoryStream();
		using var Writer = new BinaryWriter(Output);
		Writer.Write("VAN2"u8);
		Writer.Write((ushort)Size.X);
		Writer.Write((ushort)Size.Y);
		Writer.Write((ushort)Size.Z);
		Writer.Write(aClip.FramesPerSecond);
		Writer.Write((tNat8)aClip.Mode);
		Writer.Write(aClip.Frames.Count);
		Writer.Write(Colors.First.Value);
		Writer.Write(Colors.Second.Value);
		Writer.Write((tNat8)Colors.SmoothMode);
		var Bounds = aClip.Bounds;
		Writer.Write(checked((tNat16)Bounds.Size.X));
		Writer.Write(checked((tNat16)Bounds.Size.Y));
		Writer.Write(checked((tNat16)Bounds.Size.Z));
		Writer.Write((tInt16)Bounds.Offset.X);
		Writer.Write((tInt16)Bounds.Offset.Y);
		Writer.Write((tInt16)Bounds.Offset.Z);
		Writer.Write(aClip.Origin.AtVoxelCenter);
		
		for (var I = 0; I < aClip.Frames.Count; I++)
		{
			var Frame = aClip.Frames[I];
			if (Frame.Reference > I || !CustomColors(Frame.Voxels).Same(Colors)) { throw new InvalidDataException("VAN: Frame materials or backward reference are inconsistent."); }
			var Delta = new tColor[Size.X, Size.Y, Size.Z];
			var Reference = Frame.Reference == 0 ? null : aClip.Frames[I - Frame.Reference].Voxels;
			
			for (var X = 0; X < Size.X; X++)
			for (var Y = 0; Y < Size.Y; Y++)
			for (var Z = 0; Z < Size.Z; Z++) { Delta[X, Y, Z].Value = (tNat8)(Frame.Voxels[X, Y, Z].Value ^ (Reference?[X, Y, Z].Value ?? 0)); }
			
			var Encoded = mVoxelSprite.EncodePayload(Delta);
			Writer.Write(Frame.Reference);
			Writer.Write(Encoded.Length);
			Writer.Write(Encoded);
		}
		
		return Output.ToArray();
	}
	private static tInt16 CheckedOffset(tInt32 aMin, tInt32 aOrigin)
	{
		var Offset = (tInt64)aMin - aOrigin;
		if (Offset is < tInt16.MinValue or > tInt16.MaxValue) { throw new InvalidDataException("VAN: Bounding box offset exceeds signed 16-bit range."); }
		return (tInt16)Offset;
	}

	public static tHeader ReadHeader(Stream aInput)
	{
		using var Reader = new BinaryReader(aInput, System.Text.Encoding.UTF8, leaveOpen: true);
		tV3 ReadSize() => V3(Reader.ReadUInt16(), Reader.ReadUInt16(), Reader.ReadUInt16());
		tV3 ReadOffset() => V3(Reader.ReadInt16(), Reader.ReadInt16(), Reader.ReadInt16());
		if (!Reader.ReadBytes(4).AsSpan().SequenceEqual("VAN2"u8)) { throw new InvalidDataException("VAN: Invalid header."); }
		var Size = ReadSize();
		if (Size.X != Size.Y || Size.Y != Size.Z || !mVoxelSprite.IsEdge(Size.X)) { throw new InvalidDataException("VAN: Invalid cube dimensions."); }
		var Fps = Reader.ReadSingle();
		var Mode = (tMode)Reader.ReadByte();
		var Count = Reader.ReadInt32();
		var First = Reader.ReadByte();
		var Second = Reader.ReadByte();
		var Smooth = (tSmoothingMode)Reader.ReadByte();
		var Bounds = new tBounds(ReadSize(), ReadOffset());
		var Center = Reader.ReadByte();
		if (!Enum.IsDefined(Mode) || !tReal32.IsFinite(Fps) || Fps <= 0 || Count <= 0 || (aInput.CanSeek && Count > (aInput.Length - aInput.Position) / 6) || First is < 1 or > 125 || Second is < 1 or > 125 || !Enum.IsDefined(Smooth)) { throw new InvalidDataException("VAN: Invalid frame count, frame rate, playback mode or materials."); }
		if (Center > 1 || (Bounds.Size != V3() && !(Bounds.Size > V3() && Bounds.Size <= Size))) { throw new InvalidDataException("VAN: Invalid bounding box size or origin flag."); }
		return new(Size, Fps, Mode, Count, First, Second, Smooth, Bounds, Center == 1);
	}

	public static tClip Decode(tNat8[] aBytes)
	{
		try
		{
			using var Input = new MemoryStream(aBytes, false);
			var Header = ReadHeader(Input);
			using var Reader = new BinaryReader(Input);
			var Size = Header.Size;
			var Clip = new tClip { FramesPerSecond = Header.FramesPerSecond, Mode = Header.Mode };
			
			for (var I = 0; I < Header.FrameCount; I++)
			{
				var Back = Reader.ReadByte();
				var Length = Reader.ReadInt32();
				if (Back > I || Length <= 0 || Length > Input.Length - Input.Position) { throw new InvalidDataException("VAN: Invalid backward reference or frame length."); }
				var Encoded = Reader.ReadBytes(Length);
				var Voxels = mVoxelSprite.DecodePayload(Size, Encoded);
				
				if (Back > 0)
				{
					var Previous = Clip.Frames[I - Back].Voxels;
					
					for (var X = 0; X < Size.X; X++)
					for (var Y = 0; Y < Size.Y; Y++)
					for (var Z = 0; Z < Size.Z; Z++) { Voxels[X, Y, Z].Value ^= Previous[X, Y, Z].Value; }
				}
				
				CustomColors(Voxels).First = new() { Value = Header.First };
				CustomColors(Voxels).Second = new() { Value = Header.Second };
				CustomColors(Voxels).SmoothMode = Header.SmoothMode;
				Clip.Frames.Add(new() { Voxels = Voxels, Reference = Back });
			}
			
			if (Input.Position != Input.Length) { throw new InvalidDataException("VAN: Unexpected trailing bytes."); }
			var Box = Clip.CubeBounds();
			if (Box.Size != Header.Bounds.Size) { throw new InvalidDataException("VAN: Bounding box size does not match the occupied voxels."); }
			Clip.Origin = new(Box.Offset - Header.Bounds.Offset, Header.OriginAtVoxelCenter);
			foreach (var Frame in Clip.Frames) { mVoxelSprite.SetOrigin(Frame.Voxels, Clip.Origin); }
			return Clip;
		}
		catch (Exception Error) when (Error is EndOfStreamException or ArgumentException or OverflowException) { throw new InvalidDataException("VAN: Truncated or invalid animation.", Error); }
	}
}