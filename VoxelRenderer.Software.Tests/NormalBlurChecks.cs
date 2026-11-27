using System;
using System.Linq;
using static mV2;
using static mVoxelRenderer;

internal static class NormalBlurChecks
{
	internal static tInt32 Run()
	{
		var Checks = 0;
		
		void Check(tBool aValue, tText aMessage)
		{
			if (!aValue)
			{
				throw new Exception(aMessage);
			}
			
			Checks++;
		}
		
		var Env = CreateEnv();
		Env.Dir = Env.Matrixes.GetLength(0) / 2;
		Env.Angle = (Env.Matrixes.GetLength(1) - 1) / 3;
		var Voxels = new tColor[9, 9, 9];
		CustomColors(Voxels).Smoothing = true;

		for (var X = 1; X <= 7; X++)
		{
			for (var Y = 1; Y <= 7; Y++)
			{
				for (var Z = 1; Z <= 7; Z++)
				{
					if (X > 4 && Y > 4 && Z > 4)
					{
						continue;
					}
					
					Voxels[X, Y, Z] = RGB((tNat8)(X % 5), (tNat8)(Y % 5), (tNat8)(Z % 5)).WithTransparency(X == 1);
				}
			}
		}

		var Block = CreateBlock(Voxels);

		foreach (var Scale in new[] { 1, 2, 3 })
		{
			Env._SetScale(Scale)._Update();

			foreach (var Step in new[] { 1, 3 })
			{
				Env.Camera.PixelStep = Step;
				var FullSize = GetSpriteSize(Block.GetSize(), Env.Camera.M);
				var Size = V2((FullSize.X + Step - 1) / Step, (FullSize.Y + Step - 1) / Step);
				var Full = Env.HotReload.DLL.BuildSprite(Env.Camera, Block, FullSize, V2(), Size);
				
				Check(
					Full.Normal.Cast<(tInt8, tInt8)>().Distinct().Count() > 3,
					"The normal blur clip fixture needs visible normal transitions."
				);

				foreach (var Offset in new[] { V2(), V2(1), V2(Size.X / 2, 0), V2(0, Size.Y / 2) })
				{
					var ClipSize = mV2.Min(Size - Offset, Size / 2 + V2(1));
					var Clip = Env.HotReload.DLL.BuildSprite(Env.Camera, Block, FullSize, Offset * Step, ClipSize);

					foreach (var Transparent in new[] { false, true })
					{
						var A = SpriteLayer(Full, Transparent);
						var B = SpriteLayer(Clip, Transparent);
						Check(B.Size == ClipSize, "Normal filtering changed the requested sprite clip size.");

						for (var X = 0; X < ClipSize.X; X++)
						{
							for (var Y = 0; Y < ClipSize.Y; Y++)
							{
								var U = X + Offset.X;
								var V = Y + Offset.Y;
								
								Check(
									A.Color[U, V] == B.Color[X, Y]
									&& A.Deep[U, V] == B.Deep[X, Y]
									&& A.PosBits[U, V] == B.PosBits[X, Y],
									"A normal blur clip changed occupancy, depth or picking."
								);
								
								if (B.Color[X, Y].IsEmpty())
								{
									continue;
								}
								
								Check(
									A.Normal[U, V] == B.Normal[X, Y]
									&& mSpriteSmoothing.PixelRgb(A, U, V) == mSpriteSmoothing.PixelRgb(B, X, Y),
									$"Normal blur seams appeared at a sprite clip boundary: scale={Scale}, step={Step}, offset={Offset}, pixel={X},{Y}."
								);
							}
						}
					}
				}
			}
		}

		return Checks;
	}
}