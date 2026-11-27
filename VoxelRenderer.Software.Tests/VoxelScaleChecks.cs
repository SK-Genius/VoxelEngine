using System;
using static mV2;
using static mV3;
using static mVoxelRenderer;

internal static class VoxelScaleChecks
{
	internal static tInt32 Run()
	{
		var Checks = 0;
		var Base = CreateEnv();
		var Scaled = CreateEnv();
		var Source = new tColor[3, 3, 3];
		
		for (var Z = 0; Z < 3; Z += 1)
		{
			for (var Y = 0; Y < 3; Y += 1)
			{
				for (var X = 0; X < 3; X += 1)
				{
					Source[X, Y, Z] = RGB((tNat8)(X + 1), (tNat8)(Y + 1), (tNat8)(Z + 1));
				}
			}
		}
		
		var Block = CreateBlock(Source);
		var NoShadow = CreateShadow(V2(), V2());

		foreach (var Scale in new[] { 1, 2, 3, 4, 6, 36 })
		{
			// Deliberately enlarge the 3D data in this independent test reference.
			// The production path enlarges only its reusable 2D voxel pattern.
			// The renderer centers source blocks on an integer voxel. Pad even
			// source bounds so the reference's negative outer face is not cropped.
			var Edge = 3 * Scale + (Scale % 2 == 0 ? 1 : 0);
			var Expanded = new tColor[Edge, Edge, Edge];
			
			for (var Z = 0; Z < 3 * Scale; Z += 1)
			{
				for (var Y = 0; Y < 3 * Scale; Y += 1)
				{
					for (var X = 0; X < 3 * Scale; X += 1)
					{
						Expanded[X, Y, Z] = Source[X / Scale, Y / Scale, Z / Scale];
					}
				}
			}
			
			var Reference = CreateBlock(Expanded);
			Scaled._SetScale(Scale);

			foreach (var Direction in Scale == 36 ? new[] { 5 } : new[] { 0, 5, 18, 27 })
			{
				foreach (var Angle in Scale == 36 ? new[] { 3 } : new[] { 0, 3, 6 })
				{
					Base.Dir = Scaled.Dir = Direction;
					Base.Angle = Scaled.Angle = Angle;
					Base._Update();
					Scaled._Update();
					var Size = GetSpriteSize(V3(Edge + 1), Base.Camera.M) + V2(20);
					Size += V2(1 - Size.X % 2, 1 - Size.Y % 2);
					var Actual = CreateSprite(Size)._Clear();
					var Expected = CreateSprite(Actual.Size)._Clear();
					Scaled._DrawTo(Actual, NoShadow, Block, V3());
					Base._DrawTo(Expected, NoShadow, Reference, V3());
					var M = Base.Camera.M;
					var CenterShift = Scale % 2 == 0 ? V3(1) * M / 2 : V3();
					// Align the raster padding. The reference has an integer-centered
					// source volume; a virtual even voxel uses half-voxel centers.
					var ActualBounds = Bounds(Actual);
					var ExpectedBounds = Bounds(Expected);
					
					if (ActualBounds.Max - ActualBounds.Min != ExpectedBounds.Max - ExpectedBounds.Min)
					{
						throw new Exception(
							$"Virtual voxel scale changed the silhouette size at {Scale}/{Direction}/{Angle}."
						);
					}
					
					CenterShift = V3(ActualBounds.Min - ExpectedBounds.Min, CenterShift.Z);

					for (var Y = 0; Y < Actual.Size.Y; Y += 1)
					{
						for (var X = 0; X < Actual.Size.X; X += 1)
						{
							var P = V2(X, Y) - CenterShift.XY();
							
							if (!P.IsInRange(V2(), Expected.Size - V2(1)))
							{
								continue;
							}
							
							var Color = Actual.Color[X, Y];

							if (
								Color != Expected.Color[P.X, P.Y]
								|| Color.Value != 0
								&& (
									Actual.Deep[X, Y] != Expected.Deep[P.X, P.Y] + CenterShift.Z
									|| Actual.Normal[X, Y] != Expected.Normal[P.X, P.Y]
								)
							)
							{
								throw new Exception(
									$"Virtual voxel scaling differs from an enlarged 3D reference: factor={Scale}, dir={Direction}, angle={Angle}, pixel={X},{Y}, color={Color.Value}/{Expected.Color[P.X, P.Y].Value}, depth={Actual.Deep[X, Y]}/{Expected.Deep[P.X, P.Y] + CenterShift.Z}, normal={Actual.Normal[X, Y]}/{Expected.Normal[P.X, P.Y]}."
								);
							}
						}
					}

					Checks += 1;
				}
			}
		}

		return Checks;
	}

	private static (tV2 Min, tV2 Max) Bounds(tSprite aSprite)
	{
		var Min = aSprite.Size;
		var Max = V2();
		
		for (var Y = 0; Y < aSprite.Size.Y; Y += 1)
		{
			for (var X = 0; X < aSprite.Size.X; X += 1)
			{
				if (aSprite.Color[X, Y].Value != 0)
				{
					Min = mV2.Min(Min, V2(X, Y));
					Max = mV2.Max(Max, V2(X, Y));
				}
			}
		}
		
		return (Min, Max);
	}
}