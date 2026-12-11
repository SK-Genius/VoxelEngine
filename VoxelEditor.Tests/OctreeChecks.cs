using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using static mVoxelRenderer;

internal static class OctreeChecks
{
	internal static int Run()
	{
		var Checks = 0;
		void Check(bool Value, string Message) { if (!Value) { throw new Exception(Message); } Checks++; }
		void Reject(Action Action) { try { Action(); } catch (Exception E) when (E is ArgumentException or InvalidDataException) { Checks++; return; } throw new Exception("Invalid cube or stream accepted."); }
		foreach (var Edge in new[] { 1, 2, 4, 8, 16, 32, 64, 128, 256 }) { Check(mVoxelSprite.IsEdge(Edge), "Missing power-of-two size."); }
		foreach (var Edge in new[] { 0, 3, 9, 27, 81, 255, 257 }) { Reject(() => mVoxelSprite.Create(Edge)); }
		
		foreach (var Ext in new[] { ".vxx", ".VXX", ".v3", ".v9", ".v16", ".v27", ".v32", ".v64", ".v81", ".v128", ".v256" })
		{
			Check(!mVoxelSprite.IsFile("old" + Ext) && !mVoxelSprite.TryGetEdge("old" + Ext, out _), "Legacy format still recognized.");
			Reject(() => mVoxelSprite.Load("old" + Ext));
			Reject(() => mVoxelSprite.Save("old" + Ext, mVoxelSprite.Create(2)));
		}
		
		// Independent Morton fixture, including escaped marker and transparency.
		byte[] Header = [86, 65, 78, 50, 2, 0, 2, 0, 2, 0, 0, 0, 160, 64, 0, 1, 0, 0, 0, 125, 1, 1, 2, 0, 2, 0, 2, 0, 255, 255, 255, 255, 255, 255, 1];
		byte[] Payload = [1, 2, 3, 128, 0, 255, 0, 4, 5];
		byte[] Stream(byte[] Data) => Header.Concat(new byte[] { 0 }).Concat(BitConverter.GetBytes(Data.Length)).Concat(Data).ToArray();
		var Fixture = Stream(Payload);
		var Decoded = mVoxelSprite.Decode(Fixture);
		Check(Decoded[0, 0, 0].Value == 1 && Decoded[1, 0, 0].Value == 2 && Decoded[0, 1, 0].Value == 3 && Decoded[1, 1, 0].Value == 128 && Decoded[0, 0, 1].Value == 255 && Decoded[1, 1, 1].Value == 5, "Morton order or marker decoding differs.");
		Check(mVoxelSprite.Encode(Decoded).SequenceEqual(Fixture) && CustomColors(Decoded).Smoothing, "VAN roundtrip lost bytes or materials.");
		foreach (var Dimensions in new byte[][] { [3, 0, 3, 0, 3, 0], [8, 0, 4, 0, 8, 0], [0, 2, 0, 2, 0, 2] }) { var Bad = (byte[])Fixture.Clone(); Dimensions.CopyTo(Bad, 4); Reject(() => mVoxelSprite.Decode(Bad)); }
		foreach (var Bad in new byte[][] { [128, 1], [128], [1, 128, 255], [1], [1, 128, 5, 2] }) { Reject(() => mVoxelSprite.Decode(Stream(Bad))); }
		Reject(() => mVoxelSprite.Decode(new byte[] { 2, 0, 2, 0, 2, 0 }.Concat(Payload).Concat(new byte[] { 253, 1 }).ToArray()));
		var Grid = mVoxelSprite.Create(8);
		for (var X = 0; X < 8; X++) for (var Y = 0; Y < 8; Y++) for (var Z = 0; Z < 8; Z++) { Grid[X, Y, Z].Value = (byte)(X * 64 + Y * 8 + Z); }
		Check(mVoxelSprite.Decode(mVoxelSprite.Encode(Grid)).Cast<tColor>().SequenceEqual(Grid.Cast<tColor>()), "VAN did not preserve all 256 material bytes.");
		var Dense = mVoxelSprite.Create(64);
		var Largest = mVoxelSprite.Create(256);
		Largest[0, 128, 64].Value = 1;
		Largest[255, 128, 64].Value = 255;
		var LargeBytes = mVoxelSprite.Encode(Largest);
		Check(LargeBytes[22] == 0 && LargeBytes[23] == 1 && mVoxelSprite.Decode(LargeBytes)[255, 128, 64].Value == 255, "The 256 voxel span or high Morton bits were truncated.");
		Check(mVoxelOctree.tTree.Capture(Largest).Get(255, 128, 64) == 255, "The largest octree lost its high coordinate bits.");
		var Empty = mVoxelOctree.tTree.Capture(Dense);
		Check(mVoxelOctree.tTree.Capture(mVoxelSprite.Create(128), Empty).Edge == 128, "Sharing a uniform root discarded a size change.");
		Check(mVoxelOctree.tTree.SharedBytes([Empty]) < 100, "Empty cube was not compressed to a uniform leaf.");
		var Trees = new List<mVoxelOctree.tTree> { Empty };
		
		for (var I = 0; I < 128; I++)
		{
			Dense[I % 64, I / 64, 5].Value = (byte)(I + 1);
			var Tree = mVoxelOctree.tTree.Capture(Dense, Trees[^1]);
			Check(ReferenceEquals(Tree, mVoxelOctree.tTree.Capture(Dense, Tree)), "Unchanged snapshot was allocated again.");
			Trees.Add(Tree);
		}
		
		Check(Empty.Get(0, 0, 5) == 0 && Trees[1].Get(1, 0, 5) == 0 && Trees[^1].Get(1, 0, 5) == 2, "Editing mutated an older root.");
		Check(mVoxelOctree.tTree.SharedBytes(Trees) < 128 * 1024, "Snapshots failed to share unchanged octants.");
		var Restored = Trees[50].ToArray();
		Restored[0, 0, 5].Value = 0;
		Check(Trees[50].Get(0, 0, 5) == 1, "Restoring exposed mutable history storage.");
		CustomColors(Dense).First = RGB(1, 2, 3);
		CustomColors(Dense).Smoothing = false;
		var Palette = mVoxelOctree.tTree.Capture(Dense, Trees[^1]);
		Check(!Palette.Same(Trees[^1]) && Palette.ToArray().Cast<tColor>().SequenceEqual(Dense.Cast<tColor>()) && CustomColors(Palette.ToArray()).Same(CustomColors(Dense)), "Material state was not captured independently.");
		Check(mVoxelOctree.tTree.Capture(Dense).Same(Palette), "Equivalent separately built trees compare unequal.");
		return Checks;
	}
}