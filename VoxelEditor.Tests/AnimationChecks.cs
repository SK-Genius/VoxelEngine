using System;
using System.IO;
using System.Linq;
using static mV3;
using static mVoxelRenderer;

internal static class AnimationChecks
{
	internal static tInt32 Run()
	{
		var Checks = 0;
		void Check(tBool aValue, tText aMessage) { if (!aValue) { throw new Exception(aMessage); } Checks++; }
		void Reject(Action aAction) { try { aAction(); } catch (InvalidDataException) { Checks++; return; } throw new Exception("Invalid VAN input was accepted."); }
		var Clip = new mVoxelAnimation.tClip();
		
		for (var I = 0; I < 260; I++)
		{
			var Source = mVoxelSprite.Create(2);
			
			for (var X = 0; X < 2; X++)
			for (var Y = 0; Y < 2; Y++)
			for (var Z = 0; Z < 2; Z++) { Source[X, Y, Z].Value = (tNat8)((I * 7 + X + 2 * Y + 4 * Z) % 256); }
			
			CustomColors(Source).SmoothMode = tSmoothingMode.Stay3;
			Clip.Frames.Add(new() { Voxels = Source, Reference = I == 0 || I % 13 == 0 ? (tNat8)0 : I == 255 ? (tNat8)255 : (tNat8)1 });
		}
		
		Check(Clip.FramesPerSecond == 5 && Clip.Mode == mVoxelAnimation.tMode.Loop, "Animation defaults must be 5 FPS and looping.");
		
		foreach (var Mode in Enum.GetValues<mVoxelAnimation.tMode>())
		{
			Clip.Mode = Mode;
			var Bytes = mVoxelAnimation.Encode(Clip);
			var Decoded = mVoxelAnimation.Decode(Bytes);
			Check(Decoded.Mode == Mode && Decoded.FramesPerSecond == 5 && Decoded.Frames.Count == 260, "VAN lost playback metadata.");
			for (var I = 0; I < Clip.Frames.Count; I++) { Check(Decoded.Frames[I].Reference == Clip.Frames[I].Reference && Decoded.Frames[I].Voxels.Cast<tColor>().SequenceEqual(Clip.Frames[I].Voxels.Cast<tColor>()) && CustomColors(Decoded.Frames[I].Voxels).Same(CustomColors(Clip.Frames[I].Voxels)), "VAN XOR references changed voxel bytes or materials."); }
			for (var Length = 0; Length < Math.Min(Bytes.Length, 70); Length++) { var Truncated = Bytes[..Length]; Reject(() => mVoxelAnimation.Decode(Truncated)); }
			Reject(() => mVoxelAnimation.Decode(Bytes.Concat(new tNat8[] { 0 }).ToArray()));
			var Bad = (tNat8[])Bytes.Clone();
			Bad[mVoxelAnimation.cHeaderSize] = 1;
			Reject(() => mVoxelAnimation.Decode(Bad));
			Bad = (tNat8[])Bytes.Clone();
			Bad[14] = 255;
			Reject(() => mVoxelAnimation.Decode(Bad));
		}
		
		var Empty = mVoxelSprite.Create(8);
		Empty[0, 0, 0].Value = 128;
		var Sparse = mVoxelAnimation.Create(Empty);
		Check(mVoxelAnimation.Decode(mVoxelAnimation.Encode(Sparse)).Bounds == default, "An empty clip must have zero size and offset.");
		Empty[1, 5, 3].Value = 129;
		Sparse.Origin = new(V3(32765, 345, -32768), false);
		var Still = mVoxelAnimation.Encode(Sparse);
		Check(Still.AsSpan(22, 13).SequenceEqual(new byte[] { 1, 0, 1, 0, 1, 0, 0, 128, 168, 254, 255, 127, 0 }), "VAN2 signed offset, sizes or corner flag have the wrong layout.");
		var Sprite = mVoxelSprite.Decode(Still);
		Check(mVoxelSprite.GetOrigin(Sprite) == Sparse.Origin && mVoxelSprite.Encode(Sprite).SequenceEqual(Still), "Static sprite round-trip lost the origin.");
		var Second = mVoxelSprite.Create(8);
		Second[6, 2, 4].Value = 1;
		Sparse.Origin = new(V3(1, 2, 3), false);
		Sparse.Frames.Add(new() { Voxels = Second, Reference = 1 });
		var Sequence = mVoxelAnimation.Encode(Sparse);
		using var Stream = new MemoryStream(Sequence);
		var Header = mVoxelAnimation.ReadHeader(Stream);
		Check(Stream.Position == 35 && Header.Bounds == new mVoxelAnimation.tBounds(V3(6, 4, 2), V3(-4, -4, -4)) && !Header.OriginAtVoxelCenter, "Header bounds must cover every decoded frame.");
		var Edited = mVoxelAnimation.Decode(Sequence);
		Edited.Frames.RemoveAt(0);
		Edited.Frames[0].Reference = 0;
		Edited.Frames[0].Voxels[6, 2, 4].Value = 0;
		var Erased = mVoxelAnimation.Decode(mVoxelAnimation.Encode(Edited));
		Check(Erased.Bounds.Size == V3() && Erased.Origin == Sparse.Origin, "Saving an empty clip retained stale dimensions or lost its origin.");

		foreach (var (Index, Value) in new[] { (3, 49), (22, 0), (22, 5), (23, 255), (34, 2) })
		{
			var Bad = (byte[])Sequence.Clone();
			Bad[Index] = (byte)Value;
			Reject(() => mVoxelAnimation.Decode(Bad));
		}

		Sparse.Origin = new(V3(-32771, 0, 0), true);
		Reject(() => mVoxelAnimation.Encode(Sparse));
		Sparse.Origin = new(V3(0, 0, 32768), false);
		Reject(() => mVoxelAnimation.Encode(Sparse));
		var Playback = mVoxelAnimation.Create(mVoxelSprite.Create(1));
		for (var I = 1; I < 4; I++) { Playback.Frames.Add(new() { Voxels = mVoxelSprite.Create(1), Reference = 1 }); }
		
		foreach (var (Mode, Expected) in new[] { (mVoxelAnimation.tMode.Loop, new[] { 0, 1, 2, 3, 0, 1, 2 }), (mVoxelAnimation.tMode.Bouncing, new[] { 0, 1, 2, 3, 2, 1, 0 }), (mVoxelAnimation.tMode.Single, new[] { 0, 1, 2, 3, 3, 3, 3 }), (mVoxelAnimation.tMode.Collection, new[] { 2, 2, 2, 2, 2, 2, 2 }) })
		{
			Playback.Mode = Mode;
			for (var I = 0; I < Expected.Length; I++) { Check(Playback.FrameAt((I + .01) / 5, 2) == Expected[I], "Animation mode advanced to the wrong frame."); }
		}
		
		Playback.FramesPerSecond = float.NaN;
		Reject(() => mVoxelAnimation.Encode(Playback));
		Playback.FramesPerSecond = 0;
		Reject(() => mVoxelAnimation.Encode(Playback));
		var Folder = Path.Combine(Path.GetTempPath(), "VoxelAnimation-" + Guid.NewGuid().ToString("N"));
		
		try
		{
			var PathName = Path.Combine(Folder, "anim_Test[tag].van");
			mVoxelAnimation.Save(PathName, Clip);
			Check(mVoxelSprite.TryGetDimensions(PathName, out var Size) && Size == V3(2) && mVoxelAssets.TryParse(PathName, out var Asset) && Asset.Edge == 2, "Animation asset indexing lost its dimensions or ID.");
			Check(mVoxelAssets.FileName("anim", "Test", ["tag"], 2, ".van") == "anim_Test[tag].van", "Animation naming lost its extension.");
			Check(mVoxelAnimation.Load(PathName).Frames.Count == 260 && mVoxelSprite.Load(PathName).Cast<tColor>().SequenceEqual(Clip.Frames[0].Voxels.Cast<tColor>()), "Animation loading and static thumbnail access disagree.");
			Still[34] = 2;
			var Invalid = Path.Combine(Folder, "invalid.van");
			File.WriteAllBytes(Invalid, Still);
			Check(!mVoxelSprite.TryGetDimensions(Invalid, out _), "Indexing accepted an invalid origin flag.");
		}
		finally { if (Directory.Exists(Folder)) { Directory.Delete(Folder, true); } }
		
		return Checks;
	}
}