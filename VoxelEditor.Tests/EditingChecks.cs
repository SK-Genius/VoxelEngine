using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using static mV3;
using static mVoxelRenderer;
using static mVoxelEditing;

internal static class EditingChecks
{
	internal static tInt32 Run()
	{
		var Checks = 0;
		var Source = mVoxelSprite.Create(8);
		Source[4, 4, 4] = RGB(4, 1, 1);
		Source[5, 4, 4] = RGB(1, 4, 1);
		Source[4, 4, 6] = RGB(1, 1, 4);
		var Doc = new tDocument(CloneVoxels(Source));
		var Pick = Doc.Select([V3()]);
		Check(Pick.Change == tChange.Selection && Doc.SelectedCount == 1 && Doc.Original[4, 4, 4].IsEmpty() && Doc.Selected[4, 4, 4] == Source[4, 4, 4], "Selecting must move, not copy, a voxel.");
		Check(Source.Cast<tColor>().SequenceEqual(Doc.Merge().Cast<tColor>()), "Selecting changed the merged model.");
		Doc.Stamp();
		Check(Doc.Original[4, 4, 4] == Doc.Selected[4, 4, 4] && Doc.SelectedCount == 1, "Stamp must preserve the selected voxel while copying it back.");
		Doc.Paint([V3()], RGB(3, 2, 1));
		Check(Doc.Original[4, 4, 4] != Doc.Selected[4, 4, 4], "Editing the selection also edited its original-grid copy.");
		Doc.Stamp();
		Check(Doc.Original[4, 4, 4] == RGB(3, 2, 1), "Stamp did not overwrite an occupied destination.");
		Doc.Translate(V3(1, 0, 0));
		Doc.Select([V3(1, 0, 0)], tCombine.Subtract);
		Check(Doc.SelectedCount == 0 && Doc.Original[5, 4, 4] == RGB(3, 2, 1), "Deselect must move a transformed selection back and overwrite its destination.");
		Doc.Select([V3(1, 0, 0)]);
		Doc.DeleteSelection();
		Check(Doc.Original[5, 4, 4].IsEmpty() && Doc.SelectedCount == 0, "Deleting the selection moved it back instead of discarding it.");
		Doc.SelectAll();
		var Snapshot = Doc.Capture();
		Doc.Stamp();
		Doc.DeleteSelection();
		Doc.Restore(Snapshot);
		Check(Doc.SelectedCount > 0 && Doc.Original.Cast<tColor>().All(C => C.IsEmpty()), "Snapshot restore lost either of the two grids.");
		var Coordinates = Doc.Occupied(true).ToHashSet();
		Doc.Translate(V3(8, -7, 0));
		Check(Doc.Edge > 9 && Doc.Occupied(true).ToHashSet().SetEquals(Coordinates.Select(P => P + V3(8, -7, 0))), "Translation clipped voxels or changed their world coordinates when growing the grid.");
		var BeforeFailure = Doc.Capture();
		var Version = Doc.Version;
		Reject(() => Doc.Translate(V3(1000, 0, 0)));
		Check(Version == Doc.Version && Equal(BeforeFailure, Doc.Capture()), "An out-of-range transformation partially modified the document.");

		foreach (var Axis in new[] { tAxis.X, tAxis.Y, tAxis.Z })
		{
			var Rotated = new tDocument(CloneVoxels(Source));
			Rotated.SelectAll();
			var Before = Colored(Rotated);
			for (var I = 0; I < 4; I++) { Rotated.Rotate90(Axis); }
			Check(Before.OrderBy(P => P.Key.X).ThenBy(P => P.Key.Y).ThenBy(P => P.Key.Z).SequenceEqual(Colored(Rotated).OrderBy(P => P.Key.X).ThenBy(P => P.Key.Y).ThenBy(P => P.Key.Z)), "Four quarter turns did not restore exact voxel positions and colors.");
			Rotated.Mirror(Axis);
			Rotated.Mirror(Axis);
			Check(Colored(Rotated).Count == Before.Count && Before.All(P => Colored(Rotated).TryGetValue(P.Key, out var C) && C == P.Value), "Mirroring twice changed the selected volume.");
		}
		
		var Solid = mVoxelSprite.Create(8);
		
		for (var Z = 3; Z <= 5; Z++)
		for (var Y = 3; Y <= 5; Y++)
		for (var X = 3; X <= 5; X++) { Solid[X, Y, Z] = RGB(3, 3, 3); }
		
		var Scaled = new tDocument(Solid);
		Scaled.SelectAll();
		Scaled.Scale(new(2, 3, 1));
		Check(Scaled.SelectedCount == 27 * 6, "Volume scaling left holes or only transformed voxel centres.");
		var Count = Scaled.SelectedCount;
		Scaled.Shear(1, 0, 0, 0, 0, 0);
		Check(Scaled.SelectedCount == Count, "An integer shear changed the volume instead of shifting its voxel rows.");
		Reject(() => Scaled.Scale(new(0, 1, 1)));
		Reject(() => Scaled.Scale(new(float.NaN, 1, 1)));

		var Columns = new tDocument(CloneVoxels(Source));
		var Top = new tRegion(tPlane.XY, tShape.Rectangle, new(-.1f, -.1f), new(.1f, .1f), Depth: tDepth.Front);
		Check(Columns.Query(Top).SetEquals([V3(0, 0, 2)]) && Columns.Query(Top with { Reverse = true }).SetEquals([V3()]), "Front-surface selection did not switch between the two sides.");
		Check(Columns.Query(Top with { Depth = tDepth.Column }).SetEquals([V3(), V3(0, 0, 2)]), "Column selection did not include all depths.");
		var Front = new tRegion(tPlane.XZ, tShape.Rectangle, new(-1, -.1f), new(2, .1f));
		Check(Columns.Query([Top with { Depth = tDepth.Column }, Front], true).SetEquals([V3()]), "Intersecting masks from two planes produced the wrong volume.");
		Check(Columns.Query([Top with { Depth = tDepth.Column }, Front], false).Count == 3, "Union of plane masks lost voxels.");
		var Brush = new tRegion(tPlane.XY, tShape.Brush, new(0, 0), new(1, 0), .1f);
		Check(Columns.Query(Brush).Count == 3, "A brush segment left gaps between its endpoints.");
		Columns.SelectAll();
		Columns.Select([V3()], tCombine.Intersect);
		Check(Columns.SelectedCount == 1 && !Columns.Original[5, 4, 4].IsEmpty() && !Columns.Original[4, 4, 6].IsEmpty(), "Intersecting a selection failed to deselect the excluded voxels.");
		Columns.DeselectAll();
		Check(Columns.SelectedCount == 0 && Source.Cast<tColor>().SequenceEqual(Columns.Original.Cast<tColor>()), "Clearing the selection failed to return every voxel.");
		Doc.Stamp();
		var Session = mVoxelEditingJNI.Serialize(Doc);
		var Loaded = mVoxelEditingJNI.Deserialize(Session);
		Check(Equal(Doc.Capture(), Loaded.Capture()) && Loaded.Pivot == Doc.Pivot && Loaded.SelectedCount == Doc.SelectedCount, "A headless JNI session lost one grid, duplicates or the selection pivot.");
		Check(Session.Contains("original=") && Session.Contains("selected=") && !Session.StartsWith('{'), "Session serialization must use JNI and retain both grids.");
		Reject(() => Doc.Select([], (tCombine)999));
		Reject(() => Doc.Query(Top with { Plane = (tPlane)999 }));
		Reject(() => Doc.Restore(new(new tColor[1, 2, 1], new tColor[1, 1, 1], Vector3.Zero)));
		var IdentityVersion = Doc.Version;
		Doc.Scale(Vector3.One);
		Check(Doc.Version == IdentityVersion, "An identity transform changed a headless document version.");
		return Checks;
		void Check(tBool Value, tText Message) { if (!Value) { throw new Exception(Message); } Checks++; }
		void Reject(Action Action) { try { Action(); } catch (ArgumentException) { Checks++; return; } throw new Exception("An invalid affine transform was accepted."); }
	}

	private static Dictionary<tV3, tNat8> Colored(tDocument aDocument) => aDocument.Occupied(true).ToDictionary(P => P, P => aDocument.Selected[P.X + aDocument.Edge / 2, P.Y + aDocument.Edge / 2, P.Z + aDocument.Edge / 2].Value);
	private static tBool Equal(tSnapshot A, tSnapshot B) => A.Original.Same(B.Original) && A.Selected.Same(B.Selected);
}