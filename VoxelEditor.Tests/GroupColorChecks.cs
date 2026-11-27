using System;
using System.IO;
using System.Linq;
using static mVoxelEnvironment;
using static mVoxelRenderer;

internal static class GroupColorChecks
{
	internal static tInt32 Run()
	{
		var Checks = 0;
		var Folder = Path.Combine(Path.GetTempPath(), "VoxelGroupColors-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);
		
		try
		{
			var A = mVoxelSprite.Create(16);
			A[3, 3, 3] = new() { Value = cCustomColor1 };
			A[4, 3, 3] = new() { Value = cCustomColor2 };
			CustomColors(A).First = new() { Value = 12 };
			CustomColors(A).Second = new() { Value = 44 };
			var B = mVoxelSprite.Create(16);
			B[4, 4, 4] = new() { Value = cCustomColor1 };
			CustomColors(B).First = new() { Value = 73 };
			mVoxelSprite.Save(Path.Combine(Folder, "a_Haar.vxx"), A);
			mVoxelSprite.Save(Path.Combine(Folder, "b_Hut.vxx"), B);
			var Inner = new tEnvironment { Assets = ["a", "b"], Instances = [new() { CustomColor1 = 20 }, new() { CustomColor2 = 35, Position = [10, 0, 0] }, new() { AssetIndex = 1, Position = [20, 0, 0] }] };
			mVoxelEnvironment.Save(Path.Combine(Folder, "inner_Kopf.vgrp"), Inner);
			var Outer = new tEnvironment { Assets = ["inner"], Instances = [new(), new() { Position = [0, 12, 0], PartColors = new() { ["a@0/1"] = 62 } }] };
			var OuterPath = Path.Combine(Folder, "outer_Figur.vgrp");
			mVoxelEnvironment.Save(OuterPath, Outer);
			var Library = new mVoxelGroups.tLibrary(mVoxelAssets.Index(Folder));
			var Node = Library.Load("outer");
			var Item = new tInstance();
			mVoxelGroups.tColorSlot[] Slots() => mVoxelGroups.ColorSlots(Library, Node, Item);
			tNat8 Value(tText Key) => Slots().Single(S => S.Key == Key).Value.Value;
			var Key = "inner@0/a@0/1";
			Check(Slots().Length == 10 && Slots().Select(S => S.Key).Distinct().Count() == 10, "Recursive color slots merged repeated part instances or discarded slots.");
			Check(Value(Key) == 20 && Value("inner@0/a@1/1") == 12 && Value("inner@0/a@1/2") == 35 && Value("inner@0/b@0/1") == 73 && Value("inner@1/a@0/1") == 62 && Slots().All(S => !S.Overridden), "Default colors did not follow the complete part hierarchy.");
			mVoxelGroups.SetColor(Library, Node, Item, Key, 100);
			Check(Value(Key) == 100 && Value("inner@1/a@0/1") == 62 && Value("inner@0/a@0/2") == 44 && Item.PartColors!.Count == 1, "A color override changed another instance or slot.");
			mVoxelGroups.SetColor(Library, Node, Item, Key, null);
			Check(Value(Key) == 20 && Item.PartColors == null, "Default persisted a concrete color instead of removing the override.");
			Item.CustomColor1 = 15;
			mVoxelGroups.SetColor(Library, Node, Item, Key, null);
			Check(Value(Key) == 20 && Value("inner@1/a@0/1") == 15 && Value("inner@0/a@1/1") == 15 && Item.CustomColor1 == null, "Resetting one legacy group color changed its siblings or left the blanket override active.");
			mVoxelGroups.SetColor(Library, Node, Item, Key, 100);
			var Scene = new tEnvironment { Assets = ["outer"], Instances = [Item] };
			var Text = mVoxelEnvironmentJNI.Format(Scene);
			var Reloaded = mVoxelEnvironmentJNI.Parse(Text, "colors");
			Check(Text.Contains("partColors:\n", StringComparison.Ordinal) && mVoxelGroups.SamePartColors(Item, Reloaded.Instances[0]), "JNI lost recursive part colors.");
			var Copy = Item.Copy();
			Copy.PartColors![Key] = 1;
			Check(Item.PartColors![Key] == 100, "Copied instances share their color override dictionary.");
			var Flat = Library.Flatten(Scene).Data;
			Check(Flat.Instances[0].CustomColor1 == 100, "Flattening failed to resolve the first part override.");
			Check(Colors(Flat.Instances[0], Library.Nodes["a"].Voxels!).Second.Value == 44 && Flat.Instances[2].CustomColor1 == 15 && Flat.Instances.All(I => I.PartColors == null), "Flattening lost leaf defaults or leaked group dictionaries into leaves.");
			var Projected = mVoxelGroups.Place(Item, Outer.Instances[0], 0, "inner@0");
			var OneLevel = Library.Flatten(new() { Assets = ["inner"], Instances = [Projected] }).Data;
			Check(OneLevel.Instances[0].CustomColor1 == 100 && OneLevel.Instances[1].CustomColor1 == 15, "Ungrouping one level lost recursive part overrides.");
			var Before = mVoxelEnvironmentJNI.Format(Scene);
			Reject(() => mVoxelGroups.SetColor(Library, Node, Item, "absent@0/1", 12));
			Reject(() => mVoxelGroups.SetColor(Library, Node, Item, Key, 0));
			Check(Before == mVoxelEnvironmentJNI.Format(Scene), "A rejected color operator mutated the scene.");
			
			foreach (var Invalid in new[] { "a@-1/1", "a@00/1", "a@0/3", "../1", "a/1", "1" })
			{
				var Bad = Item.Copy();
				Bad.PartColors = new() { [Invalid] = 12 };
				Reject(() => mVoxelEnvironmentJNI.Format(new() { Assets = ["outer"], Instances = [Bad] }));
			}
			
			var OriginalGroup = File.ReadAllText(OuterPath);
			mVoxelGroups.SetColor(Library, Node, Item, Key, null);
			Check(File.ReadAllText(OuterPath) == OriginalGroup, "Editing an instance color modified its source group.");
			Inner.Instances = [Inner.Instances[2], Inner.Instances[0], Inner.Instances[1]];
			var Reordered = mVoxelGroups.PartPaths(Inner);
			Check(Reordered.SequenceEqual(new[] { "b@0", "a@0", "a@1" }), "Reordering unrelated parts changed their color addresses.");
			var Raw = Library.Load("a");
			var RawItem = new tInstance { CustomColor1 = 6 };
			mVoxelGroups.SetColor(Library, Raw, RawItem, "1", null);
			Check(RawItem.CustomColor1 == null && mVoxelGroups.ColorSlots(Library, Raw, RawItem).Single(S => S.Key == "1").Value.Value == 12, "Raw voxel Default did not restore the source palette.");
		}
		finally { Directory.Delete(Folder, true); }
		
		return Checks;
		void Check(tBool Value, tText Message) { if (!Value) { throw new Exception(Message); } Checks++; }
		void Reject(Action Action) { try { Action(); } catch (Exception Error) when (Error is ArgumentException or InvalidDataException) { Checks++; return; } throw new Exception("Invalid color override was accepted."); }
	}
}