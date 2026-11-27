using System;
using System.Linq;
using static mV2;
using static mV3;
using static mVoxelRenderer;

internal static class MaterialChecks
{
	internal static tInt32 Run()
	{
		var Checks = 0;

		foreach (var Parallel in new[] { false, true })
		{
			var Env = CreateEnv();
			Env.ParallelSoftware = Parallel;
			Env.Dir = Env.Angle = 0;
			Env._SetScale(4)._SetLightDirection(V3(0, 0, -9))._Update();
			var Voxels = new tColor[3, 3, 3];
			
			for (var Z = 0; Z < 3; Z += 1)
			{
				for (var Y = 0; Y < 3; Y += 1)
				{
					for (var X = 0; X < 3; X += 1)
					{
						Voxels[X, Y, Z] = new() { Value = Z == 2 ? (tNat8)255 : (tNat8)126 };
					}
				}
			}
			
			var Palette = CustomColors(Voxels);
			Palette.First = RGB(4, 0, 0);
			Palette.Second = RGB(0, 4, 0);
			var Block = CreateBlock(Voxels);
			var Canvas = CreateSprite(V2(97, 89));
			var Shadow = CreateShadow(V2(101), V2());
			Env._PrepareSprites([Block]);
			var Cached = Env.SpriteBuffer[(Env.Camera.M, Block)];
			var T = SpriteLayer(Cached, true);
			
			Check(
				T.Size == Cached.Size && Cached.Transparent != null && !Cached.IsTransparent,
				"Mixed materials require two independent sprite planes."
			);
			
			Check(
				T.Color.Cast<tColor>().Where(a => !a.IsEmpty()).All(a => a.Value == 255),
				"The transparent sprite lost its raw custom slot or transparency bit."
			);
			
			Check(
				Enumerable
				.Range(0, T.Size.X * T.Size.Y)
				.Where(i => !T.Color[i % T.Size.X, i / T.Size.X].IsEmpty())
				.Select(i => (i % T.Size.X + i / T.Size.X) & 1)
				.Distinct()
				.Count() == 2,
				"Transparency was baked into a cached sprite."
			);

			foreach (var Position in new[] { V3(), V3(1, 0, 0), V3(-1, 1, 0) })
			{
				Env._DrawScene(Canvas, Shadow, [(Position, Block)]);
				var Offset = ((Canvas.Size - Cached.Size) >> 1) + (Position * Env.Camera.M).XY();
				var SeenOpaque = 0;
				var SeenTransparent = 0;

				for (var Y = 0; Y < Canvas.Size.Y; Y += 1)
				{
					for (var X = 0; X < Canvas.Size.X; X += 1)
					{
						var UV = V2(X, Y) - Offset;
						
						if (!UV.IsInRange(V2(), Cached.Size - V2(1)))
						{
							continue;
						}
						
						var Layer = SampleLayer(Cached, UV, V2(X, Y));
						var Expected = Layer.Size == V2() ? default : ResolveColor(Layer.Color[UV.X, UV.Y], Palette);
						
						Check(
							Canvas.Color[X, Y] == Expected,
							"Screen composition hid an opaque surface behind a transparent voxel or used the wrong palette."
						);
						
						if (!Canvas.Color[X, Y].IsEmpty())
						{
							if (Canvas.Color[X, Y].IsTransparent())
							{
								SeenTransparent += 1;
								Check(((X + Y) & 1) == 0, "A transparent pixel was drawn on the wrong screen parity.");
							}
							else
							{
								SeenOpaque += 1;
							}
						}
					}
				}

				Check(
					SeenOpaque > 0 && SeenTransparent > 0,
					"Checkerboard holes must reveal the opaque surface behind the transparent plane."
				);
			}

			Palette.First = RGB(0, 0, 4);
			Palette.Second = RGB(4, 4, 0);
			Env._DrawScene(Canvas, Shadow, [(V3(), Block)]);
			
			Check(
				ReferenceEquals(Cached.Color, Env.SpriteBuffer[(Env.Camera.M, Block)].Color),
				"Changing custom defaults rerasterized the sprite."
			);
			
			Check(
				Canvas.Color.Cast<tColor>().Any(a => a == Palette.Second.WithTransparency(true))
				&& Canvas.Color.Cast<tColor>().Any(a => a == Palette.First),
				"A cached sprite did not reflect edited custom colors."
			);
			
			var Glass = new tColor[1, 1, 1]
			{
				{
					{ new() { Value = 254 } },
				},
			};
			
			var GlassBlock = CreateBlock(Glass);
			Env._DrawScene(Canvas, Shadow, [(V3(), GlassBlock)]);
			
			Check(
				Shadow.Deep.Cast<tInt16>().All(a => a == tInt16.MaxValue),
				"Transparent voxels entered the shadow map."
			);
			
			Check(
				Canvas.Color.Cast<tColor>().Any(a => a.IsTransparent())
				&& Canvas.Color.Cast<tColor>().Any(a => a.IsEmpty()),
				"A pure transparent object must have screen holes."
			);
			
			Check(
				Env.SpriteBuffer[(Env.Camera.M, GlassBlock)].IsTransparent
				&& Env.SpriteBuffer[(Env.Camera.M, GlassBlock)].Transparent == null,
				"A pure transparent object allocated an unnecessary second sprite plane."
			);
		}

		return Checks;
		
		void Check(tBool aCondition, tText aMessage)
		{
			if (!aCondition)
			{
				throw new Exception(aMessage);
			}
			
			Checks += 1;
		}
	}
}