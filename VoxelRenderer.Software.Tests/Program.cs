using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using static mV2;
using static mV3;
using static mVoxelRenderer;

internal static class Program
{
	private static tInt32 Checks;

	private static tInt32 Main()
	{
		Directory.SetCurrentDirectory(AppContext.BaseDirectory);

		try
		{
			Check(
				MaterialMask(new tColor[0, 0, 0]) == 0 && CreateBlock(new tColor[0, 0, 0]).Materials == 0,
				"An empty startup block must not read a first voxel."
			);
			
			Checks += VoxelScaleChecks.Run();
			Checks += VisibilityChecks.Run();
			Checks += MaterialChecks.Run();
			Checks += NormalBlurChecks.Run();
			var Serial = CreateEnv();
			Serial.ParallelSoftware = false;
			var Tiled = CreateEnv();
			var Blocks = Enumerable.Range(0, 12).Select(MakeBlock).ToArray();

			foreach (var Scale in new[] { 1, 3 })
			{
				foreach (var Direction in new[] { 0, 5, 18, 27 })
				{
					foreach (
						var Light in new[]
						{
							V3(5, -3, -9),
							V3(2, 3, 9),
							V3(9, 2, 3),
							V3(-9, 3, -2),
							V3(2, 9, 3),
							V3(2, -9, 3),
						}
					)
					{
						Serial.Dir = Tiled.Dir = Direction;
						Serial.Angle = Tiled.Angle = 3;
						Serial._SetScale(Scale)._SetLightDirection(Light)._Update();
						Tiled._SetScale(Scale)._SetLightDirection(Light)._Update();
						var Items = new List<(tV3 Pos, tBlock Block)>();
						
						for (var I = 0; I < 70; I += 1)
						{
							Items.Add((V3((I % 7 - 3) * 13, (I / 7 - 4) * 11, I % 13 - 6), Blocks[I % Blocks.Length]));
						}
						
						// Clipped sprites, negative offsets and equal-depth overwrites.
						Items.Add((V3(-75, 10, -1), Blocks[0]));
						Items.Add((V3(75, -10, 2), Blocks[1]));
						Items.Add((V3(), Blocks[0]));
						Items.Add((V3(), Blocks[1]));
						var Size = V2(259, 193);
						var Cpu = CreateSprite(Size);
						var Parallel = CreateSprite(Size);
						var CpuShadow = CreateShadow(V2(201, 197), V2(7, -5));
						var ParallelShadow = CreateShadow(CpuShadow.Size, CpuShadow.Offset);
						Serial._DrawScene(Cpu, CpuShadow, Items);
						Tiled._DrawScene(Parallel, ParallelShadow, Items);
						Compare(Cpu, Parallel);
						Equal(CpuShadow.Deep.Cast<tInt16>(), ParallelShadow.Deep.Cast<tInt16>(), "shadow tiles");

						foreach (var ShadowMode in new[] { tShadowMode.Hard, tShadowMode.Soft, tShadowMode.Off })
						{
							CpuShadow.Mode = ParallelShadow.Mode = ShadowMode;

							foreach (var Mode in Enum.GetValues<tDebugRenderMode>())
							{
								Equal(
									Pixels(Serial, Cpu, CpuShadow, Size + V2(3, 5), Mode),
									Pixels(Tiled, Parallel, ParallelShadow, Size + V2(3, 5), Mode),
									"shade " + ShadowMode + "/" + Mode
								);
								
								Equal(
									Pixels(Serial, Cpu, CpuShadow, V2(77, 65), Mode),
									Pixels(Tiled, Parallel, ParallelShadow, V2(77, 65), Mode),
									"clipped shade " + ShadowMode + "/" + Mode
								);
							}
						}

						CpuShadow.Mode = ParallelShadow.Mode = tShadowMode.Hard;

						var Sprites = Tiled.SpriteBuffer.ToDictionary(a => a.Key, a => a.Value.Color);
						var Shadows = Tiled.ShadowBuffer.ToDictionary(a => a.Key, a => a.Value.Deep);
						
						for (var Repeat = 0; Repeat < 3; Repeat += 1)
						{
							Tiled._DrawScene(Parallel, ParallelShadow, Items);
							Compare(Cpu, Parallel);
						}
						
						Check(
							Sprites.Count == Tiled.SpriteBuffer.Count
							&& Sprites.All(a => ReferenceEquals(a.Value, Tiled.SpriteBuffer[a.Key].Color)),
							"A warm frame regenerated cached sprites."
						);
						
						Check(
							Shadows.Count == Tiled.ShadowBuffer.Count
							&& Shadows.All(a => ReferenceEquals(a.Value, Tiled.ShadowBuffer[a.Key].Deep)),
							"A warm frame regenerated cached shadows."
						);
						
						var Point = Enumerable
						.Range(0, Size.X * Size.Y)
						.Select(a => V2(a % Size.X, a / Size.X))
						.First(a => Cpu.Color[a.X, a.Y].Value != 0);
						
						Check(
							Serial.To3D(Cpu, Point) == Tiled.To3D(Parallel, Point),
							"Picking changed across tile boundaries."
						);
						
						// Reuse the output after objects disappear; no old tile/shadow data may remain.
						Serial._DrawScene(Cpu, CpuShadow, []);
						Tiled._DrawScene(Parallel, ParallelShadow, []);
						Compare(Cpu, Parallel);
						Equal(CpuShadow.Deep.Cast<tInt16>(), ParallelShadow.Deep.Cast<tInt16>(), "cleared shadow tiles");
					}
				}
			}

			// No shadows, one tile, non-square arrays, and new voxel data after edits.
			foreach (var Size in new[] { V2(1), V2(63, 65), V2(129, 127) })
			{
				var Cpu = CreateSprite(Size);
				var Parallel = CreateSprite(Size);
				var Shadow = CreateShadow(V2(), V2());
				Serial._DrawScene(Cpu, Shadow, [(V3(), Blocks[3])]);
				Tiled._DrawScene(Parallel, Shadow, [(V3(), Blocks[3])]);
				Compare(Cpu, Parallel);
				var Data = (tColor[,,])Blocks[3].Colors.Clone();
				Data[2, 2, 2] = RGB(4, 4, 4);
				var Changed = CreateBlock(Data);
				Serial._DrawScene(Cpu, Shadow, [(V3(), Changed)]);
				Tiled._DrawScene(Parallel, Shadow, [(V3(), Changed)]);
				Compare(Cpu, Parallel);
			}

			Console.WriteLine(
				$"PASS: {Checks} serial/tiled software comparisons ({Environment.ProcessorCount} logical processors)."
			);
			
			return 0;
		}
		catch (Exception Error)
		{
			Console.Error.WriteLine(Error);
			return 1;
		}
	}

	private static tBlock MakeBlock(tInt32 aIndex)
	{
		var Data = new tColor[5, 7, 9];

		for (var X = 0; X < 5; X += 1)
		{
			for (var Y = 0; Y < 7; Y += 1)
			{
				for (var Z = 0; Z < 9; Z += 1)
				{
					if ((X * 3 + Y + Z + aIndex) % 5 != 0)
					{
						Data[X, Y, Z] = RGBA(
							(tNat8)((X + aIndex) % 5),
							(tNat8)((Y + aIndex) % 5),
							(tNat8)((Z + aIndex) % 5),
							(X + Y + aIndex) % 7 == 0
						);
					}
				}
			}
		}

		return CreateBlock(Data);
	}

	private static tInt32[] Pixels(tRenderEnv aEnv, tSprite aCanvas, tShadow aShadow, tV2 aSize, tDebugRenderMode aMode)
	{
		var Result = Enumerable.Repeat(unchecked((tInt32)0xff123456), aSize.X * aSize.Y).ToArray();
		var Pin = GCHandle.Alloc(Result, GCHandleType.Pinned);
		
		try
		{
			aEnv._RenderToBuffer(aCanvas, aShadow, Pin.AddrOfPinnedObject(), aSize, aMode);
		}
		finally
		{
			Pin.Free();
		}
		
		return Result;
	}

	private static void Compare(tSprite aSerial, tSprite aParallel)
	{
		Equal(
			aSerial.Color.Cast<tColor>().Select(a => a.Value),
			aParallel.Color.Cast<tColor>().Select(a => a.Value),
			"color tiles"
		);
		
		Equal(aSerial.Deep.Cast<tInt16>(), aParallel.Deep.Cast<tInt16>(), "depth tiles");

		for (var X = 0; X < aSerial.Size.X; X += 1)
		{
			for (var Y = 0; Y < aSerial.Size.Y; Y += 1)
			{
				if (
					aSerial.Color[X, Y].Value != 0
					&& (
						aSerial.Normal[X, Y] != aParallel.Normal[X, Y]
						|| aSerial.PosBits[X, Y] != aParallel.PosBits[X, Y]
					)
				)
				{
					throw new Exception($"Mismatch: normal/position at {X},{Y}");
				}
			}
		}

		Checks += 1;
	}

	private static void Equal<T>(IEnumerable<T> aExpected, IEnumerable<T> aActual, tText aName) =>
	Check(aExpected.SequenceEqual(aActual), "Mismatch: " + aName);

	private static void Check(tBool aCondition, tText aMessage)
	{
		if (!aCondition)
		{
			throw new Exception(aMessage);
		}
		
		Checks += 1;
	}
}