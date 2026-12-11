using System;
using System.Linq;
using static mV3;
using static mVoxelRenderer;

internal static class SmoothingModeChecks
{
	internal static tInt32 Run()
	{
		var Checks = 0;
		void Check(tBool Value, tText Message) { if (!Value) { throw new Exception(Message); } Checks++; }
		var Color = new tColor { Value = cCustomColor1 | cTransparent };
		
		// Exhaust the eight-corner occupancy fields. Expansion must be the
		// binary dual even where opposing surfaces share one neighbourhood.
		for (var Mask = 0; Mask < 256; Mask++)
		{
			var Source = new tColor[5, 5, 5];
			var Inverse = new tColor[5, 5, 5];
			
			for (var X = 0; X < 5; X++)
			for (var Y = 0; Y < 5; Y++)
			for (var Z = 0; Z < 5; Z++) { Inverse[X, Y, Z] = Color; }
			
			for (var I = 0; I < 8; I++)
			{
				var X = 2 + (I & 1);
				var Y = 2 + ((I >> 1) & 1);
				var Z = 2 + ((I >> 2) & 1);
				if ((Mask & (1 << I)) != 0) { Source[X, Y, Z] = Color; Inverse[X, Y, Z] = default; }
			}
			
			foreach (var Scale in new[] { 2, 3 })
			{
				var Expanded = Source.ScaleSmooth(Scale == 2 ? tSmoothingMode.Expand2 : tSmoothingMode.Expand3);
				var Shrunk = Inverse.ScaleSmooth(Scale == 2 ? tSmoothingMode.Shrink2 : tSmoothingMode.Shrink3);
				var EC = Expanded.GetLength(0) / 2;
				var SC = Shrunk.GetLength(0) / 2;
				
				if (Scale == 3)
				{
					for (var X = 0; X < 5; X++)
					for (var Y = 0; Y < 5; Y++)
					for (var Z = 0; Z < 5; Z++)
					for (var DX = 0; DX < 3; DX++)
					for (var DY = 0; DY < 3; DY++)
					for (var DZ = 0; DZ < 3; DZ++)
					{
						if (Inverse[X, Y, Z].IsEmpty()) { Check(Shrunk[X * 3 + DX, Y * 3 + DY, Z * 3 + DZ].IsEmpty(), "Strict shrink filled a previously empty source cell."); }
						if (!Source[X, Y, Z].IsEmpty()) { Check(Expanded[(X + 1) * 3 + DX, (Y + 1) * 3 + DY, (Z + 1) * 3 + DZ] == Color, "Strict expand deleted a previously occupied subvoxel."); }
					}
				}
				
				for (var X = Scale == 2 ? 0 : -1; X <= 1; X++)
				for (var Y = Scale == 2 ? 0 : -1; Y <= 1; Y++)
				for (var Z = Scale == 2 ? 0 : -1; Z <= 1; Z++)
				{
					Check(Expanded[EC + X, EC + Y, EC + Z].IsEmpty() != Shrunk[SC + X, SC + Y, SC + Z].IsEmpty(), "Expansion is not the binary occupancy dual.");
				}
			}
		}
		
		foreach (var Mode in Enum.GetValues<tSmoothingMode>().Where(a => a != tSmoothingMode.Off))
		{
			var Materials = new tColor[5, 5, 5];
			
			for (var X = 0; X < 5; X++)
			for (var Y = 0; Y < 5; Y++)
			for (var Z = 0; Z < 5; Z++)
			{
				if ((X + 2 * Y + 3 * Z) % 4 != 0) { Materials[X, Y, Z] = RGB((tNat8)X, (tNat8)Y, (tNat8)Z).WithTransparency((X + Y) % 3 == 0); }
			}
			
			var MaterialHigh = Materials.ScaleSmooth(Mode);
			
			for (var X = 0; X < MaterialHigh.GetLength(0); X++)
			for (var Y = 0; Y < MaterialHigh.GetLength(1); Y++)
			for (var Z = 0; Z < MaterialHigh.GetLength(2); Z++)
			{
				if (MaterialHigh[X, Y, Z].IsEmpty()) { continue; }
				var Donor = mVoxelSmoothing.SourcePosition(Materials, V3(X, Y, Z), Mode);
				Check(Donor.IsInRange(V3(), V3(4)) && Materials[Donor.X, Donor.Y, Donor.Z] == MaterialHigh[X, Y, Z], "A smoothed subvoxel references a different original material or an empty source cell.");
			}

			var Scale = SmoothingScale(Mode);
			var Shift = Mode == tSmoothingMode.Stay3 ? 1 : SmoothingExpands(Mode) ? Scale - 1 : 0;
			
			for (var NX = -1; NX <= 1; NX++)
			for (var NY = -1; NY <= 1; NY++)
			for (var NZ = -1; NZ <= 1; NZ++)
			{
				if (NX == 0 && NY == 0 && NZ == 0) { continue; }
				var N = V3(NX, NY, NZ);
				var PlaneShift = NX != 0 && NY != 0 && NZ != 0 ? Mode == tSmoothingMode.Shrink3 ? -1 : Mode == tSmoothingMode.Expand3 ? 3 : Shift : Shift;
				
				foreach (var Thickness in new[] { -1, 0, 1, 2 })
				{
					// Opposing diagonal surfaces one cell apart share the same
					// neighbourhood. Expand follows the exact binary dual there;
					// the independent-plane width formula does not apply.
					if (Thickness == 0 && SmoothingExpands(Mode) && Math.Abs(NX) + Math.Abs(NY) + Math.Abs(NZ) > 1) { continue; }
					var Source = new tColor[9, 9, 9];
					
					for (var X = 0; X < 9; X++)
					for (var Y = 0; Y < 9; Y++)
					for (var Z = 0; Z < 9; Z++)
					{
						var D = (X - 4) * NX + (Y - 4) * NY + (Z - 4) * NZ;
						if (Thickness >= 0 ? Math.Abs(D) <= Thickness : D <= 0) { Source[X, Y, Z] = Color; }
					}
					
					var High = Source.ScaleSmooth(Mode);
					var Center = High.GetLength(0) / 2;
					
					for (var X = -Scale * 2; X <= Scale * 2; X++)
					for (var Y = -Scale * 2; Y <= Scale * 2; Y++)
					for (var Z = -Scale * 2; Z <= Scale * 2; Z++)
					{
						var D = X * NX + Y * NY + Z * NZ;
						var Expected = Thickness >= 0 ? Math.Abs(D) <= Scale * Thickness + PlaneShift : D <= PlaneShift;
						var Actual = High[X + Center, Y + Center, Z + Center];
						Check(!Actual.IsEmpty() == Expected, $"{Mode} broke plane/thickness N={N}, slab={Thickness}, p={X},{Y},{Z}, d={D}.");
						Check(Actual.IsEmpty() || Actual == Color, "Smoothing lost custom material or transparency.");
					}
				}
			}
			
			var Cube = mVoxelSprite.Create(4);
			Cube[0, 0, 0] = Color;
			CustomColors(Cube).SmoothMode = Mode;
			var Bytes = mVoxelSprite.Encode(Cube);
			var Loaded = mVoxelSprite.Decode(Bytes);
			Check(CustomColors(Loaded).Same(CustomColors(Cube)) && Loaded.Cast<tColor>().SequenceEqual(Cube.Cast<tColor>()), "VAN lost smoothing mode or voxels.");
			var Tree = mVoxelOctree.tTree.Capture(Cube);
			Check(CustomColors(Tree.ToArray()).SmoothMode == Mode, "History snapshot lost smoothing mode.");
			Check(CustomColors(CloneVoxels(Cube)).SmoothMode == Mode, "Clone lost smoothing mode.");
			var Document = new mVoxelEditing.tDocument(Cube);
			var Session = mVoxelEditingJNI.Serialize(Document);
			Check(CustomColors(mVoxelEditingJNI.Deserialize(Session).Original).SmoothMode == Mode, "JNI session lost smoothing mode.");
			CustomColors(Cube).SmoothMode = Mode == tSmoothingMode.Shrink3 ? tSmoothingMode.Stay3 : tSmoothingMode.Shrink3;
			Check(!Tree.Same(mVoxelOctree.tTree.Capture(Cube, Tree)), "Mode changes must invalidate persistent history snapshots.");
		}
		
		return Checks;
	}
}