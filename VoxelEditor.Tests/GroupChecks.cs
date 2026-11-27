using System;
using System.IO;
using System.Linq;
using static mV3;
using static mVoxelEnvironment;
using static mVoxelRenderer;

internal static class GroupChecks
{
	internal static tInt32 Run()
	{
		var Checks = 0;
		void Check(tBool Value, tText Message) { if (!Value) { throw new Exception(Message); } Checks++; }
		
		void Reject(Action Action)
		{
			try { Action(); } catch (InvalidDataException) { Checks++; return; }
			throw new Exception("Invalid group reference graph was accepted.");
		}
		
		foreach (var Orientation in Enumerable.Range(0, 96))
		foreach (var Axis in Enumerable.Range(0, 3))
		{
			var Before = mVoxelOrientation.Direction(V3(2, 3, 5), Orientation);
			var Mirror = mVoxelOrientation.Mirror(Orientation, Axis);
			var Expected = Axis == 0 ? V3(-Before.X, Before.Y, Before.Z) : Axis == 1 ? V3(Before.X, -Before.Y, Before.Z) : V3(Before.X, Before.Y, -Before.Z);
			Check(mVoxelOrientation.Direction(V3(2, 3, 5), Mirror) == Expected, "World-axis reflection changed the wrong coordinate.");
			Check(mVoxelOrientation.Direction(V3(2, 3, 5), mVoxelOrientation.Mirror(Mirror, Axis)) == Before, "Two world-axis reflections did not restore the object.");
			
			foreach (var Turns in new[] { -1, 1 })
			{
				Expected = Before;
				for (var I = 0; I < (Turns + 4) % 4; I++) { Expected = Axis == 0 ? V3(Expected.X, -Expected.Z, Expected.Y) : Axis == 1 ? V3(Expected.Z, Expected.Y, -Expected.X) : V3(-Expected.Y, Expected.X, Expected.Z); }
				var Turned = mVoxelOrientation.Turn(Orientation, Axis, Turns);
				Check(mVoxelOrientation.Direction(V3(2, 3, 5), Turned) == Expected, "A quarter turn changed the wrong world axis.");
				Check(mVoxelOrientation.Direction(V3(2, 3, 5), mVoxelOrientation.Turn(Turned, Axis, -Turns)) == Before, "Opposite quarter turns did not restore the object.");
			}
		}

		foreach (var Parent in Enumerable.Range(0, 96))
		{
			foreach (var Child in Enumerable.Range(0, 96))
			{
				var A = new tInstance { Position = [-7, 19, -4], CustomColor1 = 12 };
				var B = new tInstance { Position = [11, -6, 2], CustomColor1 = 20, CustomColor2 = 15 };
				mVoxelGroups.SetOrientation(A, Parent);
				mVoxelGroups.SetOrientation(B, Child);
				var Placed = mVoxelGroups.Place(A, B, 9);
				var Point = V3(2, 5, 6);
				
				var Expected = V3(-7, 19, -4) + mVoxelOrientation.Direction(
					V3(11, -6, 2) + mVoxelOrientation.Point(Point, Child, V3(9)),
					Parent
				);
				
				var P = Placed.Position;
				
				Check(
					V3(P[0], P[1], P[2]) + mVoxelOrientation.Point(Point, Orientation(Placed), V3(9)) == Expected,
					$"Nested group transform lost a voxel: parent={Parent}, child={Child}."
				);
				
				Check(Placed.CustomColor1 == 12 && Placed.CustomColor2 == 15, "Group color inheritance changed.");
			}
		}
		
		var Folder = Path.Combine(Path.GetTempPath(), "VoxelGroupsCore-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);
		
		try
		{
			var Voxels = mVoxelSprite.Create(16);
			Voxels[2, 3, 4] = RGB(4, 2, 1);
			mVoxelSprite.Save(Path.Combine(Folder, "leaf_Item[test].vxx"), Voxels);
			var Group = new tEnvironment { Assets = ["leaf"], Instances = [new(), new() { Position = [12, -5, 4], Rotation = 1 }] };
			var GroupPath = Path.Combine(Folder, mVoxelAssets.FileName("g1", "Sitzgruppe", ["Wohnen", "wohnen"], 0));
			mVoxelEnvironment.Save(GroupPath, Group);
			Check(mVoxelAssets.TryParse(GroupPath, out var Info) && Info.IsGroup && Info.Edge == 0 && Info.Tags.SequenceEqual(new[] { "wohnen" }), "Group asset naming/tags failed.");
			var Outer = new tEnvironment { Assets = ["g1"], Instances = [new() { Position = [-8, 3, 1], MirrorX = true, Tilt = 4 }] };
			var OuterPath = Path.Combine(Folder, "g2_Nested[test].vgrp");
			mVoxelEnvironment.Save(OuterPath, Outer);
			var Library = new mVoxelGroups.tLibrary(mVoxelAssets.Index(Folder));
			var Scene = new tEnvironment { Assets = ["g2"], Instances = [new() { Position = [14, 7, -2], Rotation = 3 }] };
			var Expanded = Library.Flatten(Scene);
			Check(Expanded.Data.Instances.Count == 2 && Expanded.Owners.All(a => a == 0) && Expanded.Data.Assets.SequenceEqual(new[] { "leaf" }), "Nested groups did not expand into original assets.");
			Check(ReferenceEquals(Library.Nodes["leaf"].Voxels, Library.Load("leaf").Voxels), "Warm group loads recreated source voxels.");
			var Missing = new tEnvironment { Assets = ["absent"], Instances = [new()] };
			Reject(() => Library.Expand(Missing));
			mVoxelEnvironment.Save(Path.Combine(Folder, "cycle_Loop.vgrp"), new() { Assets = ["cycle"], Instances = [new()] });
			Library.Refresh(mVoxelAssets.Index(Folder));
			Reject(() => Library.Load("cycle"));
			Reject(() => Library.Validate(Group, "leaf"));
			Check(mVoxelEnvironmentJNI.Format(mVoxelEnvironment.Load(GroupPath)) == mVoxelEnvironmentJNI.Format(Group), "Group scene-format round trip lost fields.");
		}
		finally { Directory.Delete(Folder, true); }
		
		return Checks;
	}
}