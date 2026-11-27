using System;
using System.Linq;
using static mVoxelRenderer;

internal static class SmoothScaleChecks
{
	internal static tInt32 Run()
	{
		var Checks = 0;
		
		void Check(tBool aCondition, tText aMessage)
		{
			if (!aCondition)
			{
				throw new Exception(aMessage);
			}
			
			Checks += 1;
		}
		
		var Color = new tColor { Value = 127 | 128 };
		var Source = new tColor[3, 3, 3];
		Source[1, 1, 1] = Color;
		CustomColors(Source).First = RGB(1, 2, 3);
		CustomColors(Source).Second = RGB(4, 1, 0);
		var Isolated = Source.Scale3Smooth();
		
		Check(
			Isolated.GetLength(0) == 9
			&& Isolated.Cast<tColor>().Count(a => !a.IsEmpty()) == 1
			&& Isolated[4, 4, 4] == Color,
			"An isolated source voxel must produce only its centre, preserving its material and transparency."
		);
		
		Check(CustomColors(Isolated).Same(CustomColors(Source)), "Smooth scaling lost custom color defaults.");
		CustomColors(Isolated).First = RGB(0, 0, 0);
		Check(CustomColors(Source).First == RGB(1, 2, 3), "Changing scaled material defaults changed the source.");

		// Explicit golden subblocks for zero, one, two and three supporting faces.
		var Cases = new[]
		{
			(Neighbours: new[] { (2, 1, 1) }, Expected: new[] { (4, 4, 4), (5, 4, 4) }),
			(Neighbours: new[] { (0, 1, 1), (2, 1, 1) }, Expected: new[] { (3, 4, 4), (4, 4, 4), (5, 4, 4) }),
			(
				Neighbours: new[] { (2, 1, 1), (1, 2, 1) },
				Expected: new[] { (4, 4, 4), (5, 4, 4), (4, 5, 4), (5, 5, 4) }
			),
			(
				Neighbours: new[] { (2, 1, 1), (1, 2, 1), (1, 1, 2) },
				Expected: new[]
				{
					(4, 4, 4),
					(5, 4, 4),
					(4, 5, 4),
					(5, 5, 4),
					(4, 4, 5),
					(5, 4, 5),
					(4, 5, 5),
					(5, 5, 5),
				}
			),
		};

		foreach (var (Neighbours, Expected) in Cases)
		{
			var Input = CloneVoxels(Source);
			
			foreach (var (X, Y, Z) in Neighbours)
			{
				Input[X, Y, Z] = RGB(1, 0, 0);
			}
			
			var Scaled = Input.Scale3Smooth();
			
			var Actual = (
				from X in Enumerable.Range(3, 3)
				from Y in Enumerable.Range(3, 3)
				from Z in Enumerable.Range(3, 3)
				where !Scaled[X, Y, Z].IsEmpty()
				select (X, Y, Z)
			).ToHashSet();
			
			Check(
				Actual.SetEquals(Expected),
				"Face, edge or corner support did not match the specified golden subblock."
			);
			
			Check(
				Actual.All(a => Scaled[a.X, a.Y, a.Z] == Color),
				"Neighbours contributed their color instead of the original source color."
			);
		}

		var DiagonalOnly = CloneVoxels(Source);
		DiagonalOnly[2, 2, 1] = DiagonalOnly[2, 2, 2] = RGB(3, 2, 1);
		var DiagonalScaled = DiagonalOnly.Scale3Smooth();
		
		Check(
			DiagonalScaled[5, 5, 4] == Color && DiagonalScaled[5, 5, 5] == Color,
			"Matching edge and corner diagonals must support their respective subvoxels."
		);

		var EdgeDirections = new[]
		{
			(-1, -1, 0),
			(-1, 1, 0),
			(1, -1, 0),
			(1, 1, 0),
			(-1, 0, -1),
			(-1, 0, 1),
			(1, 0, -1),
			(1, 0, 1),
			(0, -1, -1),
			(0, -1, 1),
			(0, 1, -1),
			(0, 1, 1),
		};

		foreach (var (DX, DY, DZ) in EdgeDirections)
		{
			var Input = CloneVoxels(Source);
			Input[1 + DX, 1 + DY, 1 + DZ] = RGB(3, 2, 1);
			var Scaled = Input.Scale3Smooth();
			
			Check(
				Scaled[4 + DX, 4 + DY, 4 + DZ] == Color,
				"An occupied edge diagonal must set the corresponding edge voxel with the source color in all twelve directions."
			);
			
			Check(
				(
					from X in Enumerable.Range(3, 3)
					from Y in Enumerable.Range(3, 3)
					from Z in Enumerable.Range(3, 3)
					select Scaled[X, Y, Z]
				).Count(a => !a.IsEmpty()) == 2,
				"An edge diagonal alone must set only the centre and its matching edge."
			);
			
			Input[1 + DX, 1 + DY, 1 + DZ] = new() { Value = 128 };
			
			Check(
				Input.Scale3Smooth()[4 + DX, 4 + DY, 4 + DZ].IsEmpty(),
				"A transparent empty edge diagonal must not support an edge."
			);
			
			Input[1 + DX, 1 + DY, 1 + DZ] = RGB(3, 2, 1);

			if (DX != 0)
			{
				Input[1 + DX, 1, 1] = RGB(1, 0, 0);
			}
			else
			{
				Input[1, 1 + DY, 1] = RGB(1, 0, 0);
			}

			Check(
				Input.Scale3Smooth()[4 + DX, 4 + DY, 4 + DZ] == Color,
				"An edge diagonal must also work when only one of the two direct neighbours is occupied."
			);
		}

		var CornerDirections = new[]
		{
			(-1, -1, -1),
			(-1, -1, 1),
			(-1, 1, -1),
			(-1, 1, 1),
			(1, -1, -1),
			(1, -1, 1),
			(1, 1, -1),
			(1, 1, 1),
		};

		foreach (var (DX, DY, DZ) in CornerDirections)
		{
			var Input = CloneVoxels(Source);
			Input[1 + DX, 1 + DY, 1 + DZ] = RGB(3, 2, 1);
			var Scaled = Input.Scale3Smooth();
			
			Check(
				Scaled[4 + DX, 4 + DY, 4 + DZ] == Color,
				"An occupied corner diagonal must set the corresponding corner with the source color and transparency in all eight directions."
			);
			
			Check(
				(
					from X in Enumerable.Range(3, 3)
					from Y in Enumerable.Range(3, 3)
					from Z in Enumerable.Range(3, 3)
					select Scaled[X, Y, Z]
				).Count(a => !a.IsEmpty()) == 2,
				"A corner diagonal alone must set only the centre and its matching corner."
			);
			
			Input[1 + DX, 1 + DY, 1 + DZ] = new() { Value = 128 };
			
			Check(
				Input.Scale3Smooth()[4 + DX, 4 + DY, 4 + DZ].IsEmpty(),
				"A transparent empty corner diagonal must not support a corner."
			);
			
			Input[1 + DX, 1, 1] = Input[1, 1 + DY, 1] = RGB(1, 0, 0);
			
			Check(
				Input.Scale3Smooth()[4 + DX, 4 + DY, 4 + DZ].IsEmpty(),
				"Two direct axis neighbours without the matching diagonal must not fill a corner."
			);
			
			Input[1 + DX, 1 + DY, 1 + DZ] = RGB(3, 2, 1);
			
			Check(
				Input.Scale3Smooth()[4 + DX, 4 + DY, 4 + DZ] == Color,
				"A corner diagonal must also support a corner when some direct axis neighbours are occupied."
			);
		}

		foreach (var (DX, DY, DZ) in CornerDirections)
		{
			var EdgeFacePairs = new[]
			{
				(Edge: (X: DX, Y: DY, Z: 0), Face: (X: 0, Y: 0, Z: DZ)),
				(Edge: (X: DX, Y: 0, Z: DZ), Face: (X: 0, Y: DY, Z: 0)),
				(Edge: (X: 0, Y: DY, Z: DZ), Face: (X: DX, Y: 0, Z: 0)),
			};

			foreach (var (Edge, Face) in EdgeFacePairs)
			{
				var Input = CloneVoxels(Source);
				Input[1 + Edge.X, 1 + Edge.Y, 1 + Edge.Z] = RGB(3, 2, 1);
				Input[1 + Face.X, 1 + Face.Y, 1 + Face.Z] = RGB(1, 0, 0);
				var Scaled = Input.Scale3Smooth();
				
				var Actual = (
					from X in Enumerable.Range(3, 3)
					from Y in Enumerable.Range(3, 3)
					from Z in Enumerable.Range(3, 3)
					where !Scaled[X, Y, Z].IsEmpty()
					select (X, Y, Z)
				).ToHashSet();
				
				Check(
					Actual.SetEquals(
						new[]
						{
							(4, 4, 4),
							(4 + Edge.X, 4 + Edge.Y, 4 + Edge.Z),
							(4 + Face.X, 4 + Face.Y, 4 + Face.Z),
							(4 + DX, 4 + DY, 4 + DZ),
						}
					),
					"An edge diagonal and its complementary face must set exactly the centre, edge, face and corner for all 24 signed combinations."
				);
				
				Check(
					Actual.All(a => Scaled[a.X, a.Y, a.Z] == Color),
					"The edge-and-face corner rule changed the source material or transparency."
				);
				
				Input[1 + Face.X, 1 + Face.Y, 1 + Face.Z] = default;
				
				Check(
					Input.Scale3Smooth()[4 + DX, 4 + DY, 4 + DZ].IsEmpty(),
					"A supported edge without its complementary face must not fill a corner."
				);
				
				Input[1 + Face.X, 1 + Face.Y, 1 + Face.Z] = new() { Value = 128 };
				
				Check(
					Input.Scale3Smooth()[4 + DX, 4 + DY, 4 + DZ].IsEmpty(),
					"A transparent empty complementary face must not support a corner."
				);
				
				Input[1 + Face.X, 1 + Face.Y, 1 + Face.Z] = RGB(1, 0, 0);
				Input[1 + Edge.X, 1 + Edge.Y, 1 + Edge.Z] = new() { Value = 128 };
				
				Check(
					Input.Scale3Smooth()[4 + DX, 4 + DY, 4 + DZ].IsEmpty(),
					"A transparent empty edge neighbour must not support a corner with only one face."
				);
				
				Input[1 + Edge.X, 1 + Edge.Y, 1 + Edge.Z] = RGB(3, 2, 1);
				Input[1 + Face.X, 1 + Face.Y, 1 + Face.Z] = default;
				Input[1 - Face.X, 1 - Face.Y, 1 - Face.Z] = RGB(1, 0, 0);
				
				Check(
					Input.Scale3Smooth()[4 + DX, 4 + DY, 4 + DZ].IsEmpty(),
					"The opposite face must not support the tested corner."
				);
				
				Input[1 - Face.X, 1 - Face.Y, 1 - Face.Z] = default;

				if (Edge.X != 0)
				{
					Input[1 + Edge.X, 1, 1] = RGB(1, 0, 0);
				}
				else
				{
					Input[1, 1 + Edge.Y, 1] = RGB(1, 0, 0);
				}

				Check(
					Input.Scale3Smooth()[4 + DX, 4 + DY, 4 + DZ].IsEmpty(),
					"A face belonging to the edge must not replace the complementary face."
				);
			}
		}

		var TransparentEmpty = CloneVoxels(Source);
		TransparentEmpty[2, 1, 1] = new() { Value = 128 };
		
		Check(
			TransparentEmpty.Scale3Smooth()[5, 4, 4].IsEmpty(),
			"The transparency bit alone counted as a filled neighbour."
		);

		foreach (var (DX, DY, DZ) in CornerDirections)
		{
			foreach (
				var Empty in new[]
				{
					default(tColor),
					new tColor { Value = 128 },
				}
			)
			{
				var Other = RGB(3, 2, 1);
				var Third = RGB(1, 2, 3);

				foreach (
					var Faces in new[]
					{
						new[] { Color, Color, Other },
						new[] { Color, Other, Color },
						new[] { Other, Color, Color },
						new[] { Color, Color, Color },
						new[] { Color, Other, Third },
					}
				)
				{
					var Input = new tColor[3, 3, 3];
					Input[1, 1, 1] = Empty;
					Input[1 + DX, 1, 1] = Faces[0];
					Input[1, 1 + DY, 1] = Faces[1];
					Input[1, 1, 1 + DZ] = Faces[2];
					var Before = Input.Cast<tColor>().ToArray();
					var Scaled = Input.Scale3Smooth();
					var Expected = default(tColor);
					
					var Actual = (
						from X in Enumerable.Range(3, 3)
						from Y in Enumerable.Range(3, 3)
						from Z in Enumerable.Range(3, 3)
						where !Scaled[X, Y, Z].IsEmpty()
						select (X, Y, Z)
					).ToArray();
					
					Check(
						Scaled[4 + DX, 4 + DY, 4 + DZ] == Expected,
						"Empty-source corners must use the matching pair's color for every pair and all eight directions; three different colors must leave the corner empty."
					);
					
					Check(
						Actual.Length == (Expected.IsEmpty() ? 0 : 1) && Actual.All(a => a == (4 + DX, 4 + DY, 4 + DZ)),
						"An empty source cell must gain only its supported corner, never a center, face or edge."
					);
					
					Check(
						Input.Cast<tColor>().SequenceEqual(Before),
						"Filling an empty-source corner changed the input geometry or materials."
					);

					if (Expected.IsEmpty())
					{
						Input[1, 1, 1] = Color;
						
						Check(
							Input.Scale3Smooth()[4 + DX, 4 + DY, 4 + DZ] == Color,
							"The color majority restriction must apply only to empty source cells, not to occupied source corners."
						);
					}
				}

				for (var Missing = 0; Missing < 3; Missing++)
				{
					var Input = new tColor[3, 3, 3];
					Input[1, 1, 1] = Empty;
					Input[1 + DX, 1, 1] = Missing == 0 ? Empty : Color;
					Input[1, 1 + DY, 1] = Missing == 1 ? Empty : Color;
					Input[1, 1, 1 + DZ] = Missing == 2 ? Empty : Color;
					Input[1 + DX, 1 + DY, 1 + DZ] = Color;
					
					Check(
						Input.Scale3Smooth()[4 + DX, 4 + DY, 4 + DZ].IsEmpty(),
						"Two matching faces and a corner diagonal must not replace the third face around an empty source cell."
					);
				}

				var EdgeFace = new tColor[3, 3, 3];
				EdgeFace[1, 1, 1] = Empty;
				EdgeFace[1 + DX, 1 + DY, 1] = EdgeFace[1, 1, 1 + DZ] = Color;
				
				Check(
					EdgeFace.Scale3Smooth()[4 + DX, 4 + DY, 4 + DZ].IsEmpty(),
					"The edge-and-face corner rule must still require an occupied source voxel."
				);
			}
		}

		var Boundary = new tColor[2, 2, 2];
		Boundary[1, 0, 0] = Boundary[0, 1, 0] = Color;
		Boundary[0, 0, 1] = RGB(1, 2, 3);
		var BoundaryScaled = Boundary.Scale3Smooth();
		
		Check(
			BoundaryScaled[2, 2, 2].IsEmpty() && BoundaryScaled[0, 0, 0].IsEmpty(),
			"Empty-source corner filling failed at a volume boundary or treated out-of-range neighbors as occupied."
		);
		
		var Hollow = new tColor[3, 3, 3];
		
		foreach (var X in Enumerable.Range(0, 3))
		{
			foreach (var Y in Enumerable.Range(0, 3))
			{
				foreach (var Z in Enumerable.Range(0, 3))
				{
					Hollow[X, Y, Z] = Color;
				}
			}
		}
		
		Hollow[1, 1, 1] = default;
		var HollowScaled = Hollow.Scale3Smooth();
		
		Check(
			(
				from X in Enumerable.Range(3, 3)
				from Y in Enumerable.Range(3, 3)
				from Z in Enumerable.Range(3, 3)
				select (X, Y, Z)
			).All(a => HollowScaled[a.X, a.Y, a.Z].IsEmpty()),
			"An enclosed empty source cell must fill its eight majority-supported corners while keeping its center, faces and edges empty."
		);
		
		var Solid = new tColor[2, 2, 2];
		
		foreach (var X in Enumerable.Range(0, 2))
		{
			foreach (var Y in Enumerable.Range(0, 2))
			{
				foreach (var Z in Enumerable.Range(0, 2))
				{
					Solid[X, Y, Z] = Color;
				}
			}
		}
		
		var SolidScaled = Solid.Scale3Smooth();
		
		Check(
			SolidScaled.Cast<tColor>().Count(a => !a.IsEmpty()) == 64
			&& (
				from X in Enumerable.Range(1, 4)
				from Y in Enumerable.Range(1, 4)
				from Z in Enumerable.Range(1, 4)
				select SolidScaled[X, Y, Z]
			).All(a => a == Color),
			"A filled 2x2x2 cube must become the connected inner 4x4x4 cube."
		);
		
		var NonCubic = new tColor[1, 2, 3];
		NonCubic[0, 0, 0] = Color;
		var NonCubicScaled = NonCubic.Scale3Smooth();
		
		Check(
			NonCubicScaled.GetLength(0) == 3
			&& NonCubicScaled.GetLength(1) == 6
			&& NonCubicScaled.GetLength(2) == 9
			&& NonCubicScaled.Cast<tColor>().Count(a => !a.IsEmpty()) == 1,
			"Noncubic input or outside-as-empty boundary handling failed."
		);
		
		Check(
			new tColor[0, 0, 0]
			.Scale3Smooth()
			.Length == 0
			&& Source.Cast<tColor>().Count(a => !a.IsEmpty()) == 1,
			"Empty input failed or scaling changed the input array."
		);
		
		return Checks;
	}
}