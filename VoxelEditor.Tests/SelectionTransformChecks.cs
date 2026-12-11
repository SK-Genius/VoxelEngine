using System;
using System.Linq;
using System.Numerics;
using static mV3;
using static mVoxelRenderer;
using static mVoxelEditing;

internal static class SelectionTransformChecks
{
	internal static tInt32 Run()
	{
		var Checks = 0;
		var Source = mVoxelSprite.Create(32);
		
		for (var Z = -3; Z <= 3; Z++)
		for (var Y = -4; Y <= 4; Y++)
		for (var X = -5; X <= 5; X++) { Source[X + 16, Y + 16, Z + 16] = RGB((tNat8)((X + 5) % 5), (tNat8)((Y + 4) % 5), (tNat8)((Z + 3) % 5)); }
		
		Source[27, 27, 27] = RGB(4, 4, 4);
		Source[16, 16, 16] = RGBA(2, 1, 3, true);
		Source[17, 17, 17] = new tColor { Value = cCustomColor1 | cTransparent };
		Source[15, 16, 16] = new tColor { Value = cCustomColor2 };
		var Model = new tDocument(Source);
		Model.Select(Model.Occupied().Where(P => P.X < 10).ToArray());
		var Baseline = Model.Capture();
		var Count = Model.SelectedCount;
		var Points = Colored(Model);
		var Materials = Model.Selected.Cast<tColor>().Where(C => !C.IsEmpty()).GroupBy(C => C).ToDictionary(G => G.Key, G => G.Count());
		
		foreach (var Axis in new[] { tAxis.X, tAxis.Y, tAxis.Z })
		foreach (var Angle in new[] { -359f, -180, -91, -90, -67, -45, -15, -.5f, 0, .5f, 12.5f, 45, 67, 90, 91, 135, 180, 359 })
		{
			Model.Restore(Baseline);
			Model.RotateShears(Axis, Angle);
			Check(Model.SelectedCount == Count, "Rotation lost or duplicated voxels.");
			Check(Model.Original.Cast<tColor>().Count(C => !C.IsEmpty()) == 1, "Rotation left copies of selected source voxels in the model.");
			Check(Model.Selected.Cast<tColor>().Where(C => !C.IsEmpty()).GroupBy(C => C).ToDictionary(G => G.Key, G => G.Count()).All(P => Materials[P.Key] == P.Value), "Rotation changed the material histogram.");
			Model.RotateShears(Axis, -Angle);
			var Back = Colored(Model);
			Check(Back.Count == Points.Count && Points.All(P => Back.TryGetValue(P.Key, out var C) && C == P.Value), $"Rotation/inverse failed for {Axis}, {Angle} degrees.");
		}
		
		foreach (var Axis in new[] { tAxis.X, tAxis.Y, tAxis.Z })
		{
			Model.Restore(Baseline);
			Model.RotateShears(Axis, 90);
			var Reference = new tDocument(Baseline);
			Reference.Rotate90(Axis);
			Check(Colored(Model).All(P => Colored(Reference).TryGetValue(P.Key, out var C) && C == P.Value), "Shear rotation differs from an exact quarter turn.");
		}
		
		for (var Target = 0; Target < 3; Target++)
		for (var Other = 0; Other < 3; Other++)
		{
			if (Target == Other) { continue; }
			Model.Restore(Baseline);
			Model.ShearVoxels(Target, Other, .5f, new Vector3(.5f));
			Check(Model.SelectedCount == Count, "A fractional shear lost voxels.");
			Model.ShearVoxels(Target, Other, -.5f, new Vector3(.5f));
			var Back = Colored(Model);
			Check(Points.All(P => Back.TryGetValue(P.Key, out var C) && C == P.Value), "Shear/inverse failed.");
		}
		
		Model.Restore(Baseline);
		var Version = Model.Version;
		Model.RotateShears(tAxis.X, 360);
		Check(Model.Version == Version, "A full turn changed the document.");
		
		try { Model.ShearVoxels(0, 1, 200); throw new Exception("Oversized shear accepted."); }
		catch (ArgumentException) { }
		
		Check(Version == Model.Version && Model.Edge == 32 && Points.All(P => Colored(Model)[P.Key] == P.Value), "An invalid shear partially edited the source.");
		Model.Pivot = new(0, 0, 0);
		Model.RotateShears(tAxis.Z, 15);
		Model.DeselectAll();
		Check(Model.SelectedCount == 0 && Model.Original.Cast<tColor>().Count(C => !C.IsEmpty()) <= Count + 1, "Releasing transformed voxels left an extra source copy.");
		var Border = mVoxelSprite.Create(16);
		Border[15, 15, 8] = RGB(4, 1, 0);
		Border[1, 1, 8] = RGB(0, 1, 4);
		var Growing = new tDocument(Border);
		Growing.Select([V3(7, 7, 0)]);
		Growing.Pivot = Vector3.Zero;
		Growing.RotateShears(tAxis.Z, 15);
		Check(Growing.Edge == 32 && Growing.SelectedCount == 1 && Growing.Original[9, 9, 16] == RGB(0, 1, 4), "Rotation growth changed world positions of nonselected voxels.");
		Growing.RotateShears(tAxis.Z, -15);
		Check(Colored(Growing).ContainsKey(V3(7, 7, 0)) && Growing.Original[23, 23, 16].IsEmpty(), "Rotation growth left a copy at the old selected position.");
		return Checks;
		void Check(tBool Value, tText Message) { if (!Value) { throw new Exception(Message); } Checks++; }
	}
	private static System.Collections.Generic.Dictionary<tV3, tColor> Colored(tDocument M) => M.Occupied(true).ToDictionary(P => P, P => M.Selected[P.X + M.Edge / 2, P.Y + M.Edge / 2, P.Z + M.Edge / 2]);
}