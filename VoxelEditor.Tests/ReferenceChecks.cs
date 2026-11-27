using System;
using System.IO;
using System.Linq;
using static mV3;
using static mVoxelRenderer;

internal static class ReferenceChecks
{
	internal static tInt32 Run()
	{
		var Checks = 0;
		var Folder = Path.Combine(Path.GetTempPath(), "VoxelReferences-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);
		
		try
		{
			var Source = mVoxelSprite.Create(8);
			Source[4, 4, 4] = RGB(4, 1, 2);
			var PathName = Path.Combine(Folder, "ref_Kopf.vxx");
			mVoxelSprite.Save(PathName, Source);
			var Bytes = File.ReadAllBytes(PathName);
			var GroupPath = Path.Combine(Folder, "grp_Kopfgruppe.vgrp");
			mVoxelEnvironment.Save(GroupPath, new() { Assets = ["ref"], Instances = [new() { AssetIndex = 0, Position = [2, -3, 1], CustomColor1 = 115 }] });
			var Session = new mVoxelReferences.tSession();
			var First = Session.Add(PathName, 8);
			Check(First.Alpha == 50 && First.Anchor == V3(4) && mVoxelReferences.Placed(First).Single().Item.Position.SequenceEqual(new[] { -4, -4, -4 }), "Voxel reference origin must align with the editable grid.");
			var Group = Session.Add(GroupPath, 8);
			var Placed = mVoxelReferences.Placed(Group).Single();
			Check(Group.Parts.Length == 1 && Placed.Item.CustomColor1 == 115 && Placed.Item.Position.SequenceEqual(new[] { -2, -7, -3 }), "Group reference transforms or custom colors were lost.");
			Session.Select(First.Id);
			Session.Select(Group.Id, aToggle: true);
			Session.Translate(V3(2, 3, -1));
			Check(Session.Selected().Count() == 2 && Session.Items.All(R => R.Position == V3(2, 3, -1)), "Reference multiselection did not translate both items.");
			
			foreach (var Axis in new[] { 0, 1, 2 })
			{
				var Before = mVoxelOrientation.Direction(V3(1, 2, 3), First.Orientation);
				for (var I = 0; I < 4; I++) { Session.Rotate(Axis, 1); }
				Check(mVoxelOrientation.Direction(V3(1, 2, 3), First.Orientation) == Before, "Four reference turns did not restore orientation.");
				Session.Mirror(Axis);
				var Mirrored = mVoxelOrientation.Direction(V3(1, 2, 3), First.Orientation);
				Check(Mirrored == (Axis == 0 ? V3(-Before.X, Before.Y, Before.Z) : Axis == 1 ? V3(Before.X, -Before.Y, Before.Z) : V3(Before.X, Before.Y, -Before.Z)), "Reference reflection used the wrong axis.");
				Session.Mirror(Axis);
			}
			
			foreach (var Alpha in new[] { 0, 25, 50, 100 }) { Session.SetAlpha(Alpha); Check(Session.Items.All(R => R.Alpha == Alpha), "Reference alpha did not apply to all selected items."); }
			Reject(() => Session.SetAlpha(75));
			Reject(() => Session.Translate(V3(tInt32.MaxValue)));
			Reject(() => Session.Rotate(3, 1));
			Check(Session.Items.All(R => R.Position == V3(2, 3, -1) && R.Alpha == 100), "Invalid reference command changed session state.");
			Session.Select(First.Id);
			var Third = Session.Add(PathName, 8);
			Session.Select(First.Id);
			Session.Select(Third.Id, aRange: true);
			Check(Session.Selection.Count == 3, "Reference range selection missed intermediate items.");
			Session.RemoveSelected();
			Check(Session.Items.Count == 0 && Session.Selection.Count == 0, "Removing references left stale selection.");
			Check(File.ReadAllBytes(PathName).SequenceEqual(Bytes), "Reference operations modified a source asset.");
			Session.Add(PathName, 8);
			Source[4, 4, 4] = RGB(1, 4, 2);
			mVoxelSprite.Save(PathName, Source);
			Session.Refresh();
			Check(Session.Items.Single().Parts.Single().Node.Voxels![4, 4, 4] == Source[4, 4, 4], "Reference refresh did not load changed source voxels.");
			Check(new mVoxelReferences.tSession().Items.Count == 0, "A new session retained reference state.");
		}
		finally { Directory.Delete(Folder, true); }
		
		return Checks;
		void Check(tBool Value, tText Message) { if (!Value) { throw new Exception(Message); } Checks++; }
		void Reject(Action Action) { try { Action(); } catch (ArgumentException) { Checks++; return; } throw new Exception("Invalid reference operation was accepted."); }
	}
}