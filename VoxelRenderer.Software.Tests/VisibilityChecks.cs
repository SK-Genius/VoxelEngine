using System;
using System.Linq;
using static mV2;
using static mV3;
using static mVoxelRenderer;

internal static class VisibilityChecks
{
	internal static tInt32 Run()
	{
		var Checks = 0;
		var Source = new tColor[9, 9, 9];
		
		for (var Z = 0; Z < 9; Z += 1)
		{
			for (var Y = 0; Y < 9; Y += 1)
			{
				for (var X = 0; X < 9; X += 1)
				{
					Source[X, Y, Z] =
					(X + Y + Z) % 7 == 0
					? default
					: RGBA((tNat8)(X % 5), (tNat8)(Y % 5), (tNat8)(Z % 5), (X + Y + Z) % 11 == 0);
				}
			}
		}
		
		var Receiver = CreateBlock(Source);
		
		var Caster = CreateBlock(
			new tColor[1, 1, 1]
			{
				{
					{ RGB(4, 4, 4) },
				},
			}
		);

		foreach (var Parallel in new[] { false, true })
		{
			var Env = CreateEnv();
			Env.ParallelSoftware = Parallel;
			Env._SetScale(12)._SetLightDirection(V3(9, 0, -9))._Update();
			var Canvas = CreateSprite(V2(131, 123));
			var Shadow = CreateShadow(V2(101), V2());
			Env._PrepareSprites([Receiver]);
			var Full = Env.SpriteBuffer[(Env.Camera.M, Receiver)];
			Env._DrawScene(Canvas, Shadow, [(V3(), Receiver), (V3(18, 0, 18), Caster)]);
			
			Check(
				!Env.SpriteBuffer.Keys.Any(a => a.Item2.Equals(Caster))
				&& !Env.SpriteClips.Keys.Any(a => a.Block.Equals(Caster)),
				"An offscreen caster was rasterized as a sprite."
			);
			
			Check(
				ShadowDistance(Shadow, Env.LightDirection, V3()) < -9,
				"Culling an offscreen sprite removed its visible shadow."
			);
			
			Check(
				Env.SpriteClips.Count == 1
				&& Env.SpriteClips.Values.All(
					a =>
					a.Size.X <= Canvas.Size.X + 128 && a.Size.Y <= Canvas.Size.Y + 128
				),
				"A visible large object allocated a full-size sprite."
			);
			
			var Offset = (Canvas.Size - Full.Size) >> 1;

			for (var Y = 0; Y < Canvas.Size.Y; Y += 1)
			{
				for (var X = 0; X < Canvas.Size.X; X += 1)
				{
					var P = V2(X, Y) - Offset;
					
					if (!P.IsInRange(V2(), Full.Size - V2(1)))
					{
						continue;
					}
					
					if (
						Canvas.Color[X, Y] != Full.Color[P.X, P.Y]
						|| Canvas.Color[X, Y].Value != 0
						&& (
							Canvas.Deep[X, Y] != Full.Deep[P.X, P.Y]
							|| Canvas.Normal[X, Y] != Full.Normal[P.X, P.Y]
							|| Canvas.PosBits[X, Y] != Full.PosBits[P.X, P.Y]
						)
					)
					{
						throw new Exception($"Cropped sprite differs from a full sprite at {X},{Y} ({Parallel}).");
					}
				}
			}

			Checks += 1;
			Shadow.Origin = V3(18, 0, 18);
			Env._DrawScene(Canvas, Shadow, [(V3(-18, 0, -18), Receiver), (V3(), Caster)]);
			
			Check(
				Env.SpriteBuffer.Keys.Any(a => a.Item2.Equals(Caster)),
				"Panning an offscreen object into view did not create its sprite."
			);
			
			Check(Env.SpriteClips.Count == 0, "Panning retained unused large sprite regions.");
			Env.SpriteBuffer.Clear();
			Env._DrawScene(Canvas, CreateShadow(V2(), V2()), [(V3(1000), Receiver)]);
			
			Check(
				Env.SpriteBuffer.Count == 0
				&& Env.SpriteClips.Count == 0
				&& Canvas.Color.Cast<tColor>().All(a => a.Value == 0),
				"An empty viewport built sprites or retained old pixels."
			);
		}

		foreach (
			var Offset in new[]
			{
				V2(-12, 0),
				V2(-11, 0),
				V2(96, 0),
				V2(97, 0),
				V2(0, -14),
				V2(0, -13),
				V2(0, 82),
				V2(0, 83),
			}
		)
		{
			var Size = V2(12, 14);
			var Canvas = V2(97, 83);
			var Expected = Offset.X < 97 && Offset.Y < 83 && Offset.X + 12 > 0 && Offset.Y + 14 > 0;
			
			Check(
				IsSpriteVisible(Canvas, Size, V3(Offset - ((Canvas - Size) >> 1), 0)) == Expected,
				"The visibility check lost a one-pixel edge or included a touching edge."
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