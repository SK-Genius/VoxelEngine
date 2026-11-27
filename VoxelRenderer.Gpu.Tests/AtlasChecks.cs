using System;
using System.Linq;
using static mV2;
using static mV3;
using static mVoxelRenderer;

internal static class AtlasChecks
{
	internal static tInt32 Run()
	{
		var Checks = 0;
		var Env = CreateEnv();
		Env.Dir = 3;
		Env.Angle = 2;
		Env._SetScale(1)._SetLightDirection(V3(0, 0, -9))._Update();
		
		foreach (var Material in new[] { 1, 2, 3 })
		{
			Fragment(false, Material);
		}
		
		Fragment(true, 1);
		return Checks;

		void Fragment(tBool aShadow, tInt32 aMaterials)
		{
			var Small = GetSpriteSize(V3(5), Env.Camera.M);
			var Large = GetSpriteSize(V3(7), Env.Camera.M);
			var Layers = aMaterials == 3 ? 2 : 1;
			var P = aShadow ? 49 : Small.X * Small.Y * Layers;
			var Q = aShadow ? 81 : Large.X * Large.Y * Layers;
			Check(P < Q && Q <= 2 * P, "Fragmentation fixture sizes must fit the total free space.");
			var Reserved = (P + 63) / 64 * 64;
			
			using var Gpu = new mGpuResidentRenderer.tRenderer(
				false,
				aShadow ? 1024 * 1024 : Reserved * 4 * 16,
				aShadow ? Reserved * 4 * 4 : 1024 * 1024
			);
			
			using var Reference = new mGpuResidentRenderer.tRenderer();
			var Data = Enumerable.Range(0, 5).Select(i => Cube(i == 4 ? 7 : 5, aMaterials, i)).ToArray();
			var Assets = Data.Select(a => Gpu.GetAsset(a, 0)).ToArray();
			var ExpectedAssets = Data.Select(a => Reference.GetAsset(a, 0)).ToArray();
			Begin(Gpu);
			
			for (var I = 0; I < 4; I++)
			{
				Queue(Gpu, Assets[I], I);
			}
			
			Gpu.Render(0, tDebugRenderMode.None, false, V3(), 0, false);
			// A B C D fill the atlas. Pin B and D, then request Q. Evicting
			// A and C leaves two holes that are each too small although Q fits.
			Begin(Gpu);
			Begin(Reference);
			
			foreach (var I in new[] { 1, 3, 4 })
			{
				Submit(Gpu, Assets[I], I);
				Submit(Reference, ExpectedAssets[I], I);
			}
			
			Gpu.Render(0, tDebugRenderMode.None, false, V3(), 0, false);
			Reference.Render(0, tDebugRenderMode.None, false, V3(), 0, false);
			Check(Gpu.Statistics.ValidationReadBytes == 0, "Atlas maintenance read back GPU images.");
			
			Check(
				Gpu.BufferReadBytes == 0 && Gpu.Statistics.MetadataReadBytes == 0 && Gpu.BufferCopyBytes == 0,
				"Atlas allocation or compaction copied buffers or read back GPU metadata."
			);
			
			var Actual = Gpu.ReadbackForValidation();
			var Expected = Reference.ReadbackForValidation();
			
			Check(
				Actual.Pixels.SequenceEqual(Expected.Pixels),
				$"Fragmented atlas changed rendered pixels: shadow={aShadow}, materials={aMaterials}."
			);
			
			Check(
				Actual.Canvas.Deep.Cast<tInt16>().SequenceEqual(Expected.Canvas.Deep.Cast<tInt16>()),
				"Compaction changed depth."
			);
			
			Check(
				Actual.Shadow.Deep.Cast<tInt16>().SequenceEqual(Expected.Shadow.Deep.Cast<tInt16>()),
				"Compaction changed shadows."
			);

			foreach (
				var Point in Enumerable
				.Range(0, 129 * 97)
				.Select(i => V2(i % 129, i / 129))
				.Where(p => !Expected.Canvas.Color[p.X, p.Y].IsEmpty())
				.Where((_, i) => i % 11 == 0)
			)
			{
				Check(
					Gpu.ReadPixel(Point) == Reference.ReadPixel(Point),
					"Compaction changed picking IDs or positions."
				);
			}

			Check(
				(aShadow ? Gpu.Statistics.ShadowCompactions : Gpu.Statistics.SpriteCompactions) > 0,
				"The fixture did not compact its fragmented atlas."
			);
			
			Check(Gpu.BufferCopyBytes == 0, "Address-table compaction copied image buffers.");
			var Builds = (Gpu.Statistics.SpriteBuilds, Gpu.Statistics.ShadowBuilds);
			Begin(Gpu);
			
			foreach (var I in new[] { 1, 3, 4 })
			{
				Submit(Gpu, Assets[I], I);
			}
			
			Gpu.Render(0, tDebugRenderMode.None, false, V3(), 0, false);
			
			Check(
				Builds == (Gpu.Statistics.SpriteBuilds, Gpu.Statistics.ShadowBuilds),
				"Reusing compacted entries rebuilt their GPU images."
			);
			
			Check(
				Gpu.ReadbackForValidation().Pixels.SequenceEqual(Expected.Pixels),
				"A later frame lost compacted atlas data."
			);
			
			// A genuinely oversized current frame must still respect the same budget.
			var Rejected = false;
			
			try
			{
				Submit(Gpu, Assets[0], 0);
			}
			catch (NotSupportedException Error)
			{
				Rejected = Error.Message.Contains("atlas budget");
			}
			
			Check(Rejected, "An oversized current frame bypassed the atlas budget.");
			
			Console.WriteLine(
				$"Atlas fragmentation: shadow={aShadow}, materials={aMaterials}, block={P}, request={Q}, budget={4 * P}."
			);
			
			void Submit(mGpuResidentRenderer.tRenderer aGpu, mGpuResidentRenderer.tAsset aAsset, tInt32 aId) =>
			aGpu.Queue(aAsset, 0, V3((aId - 2) * 9, -2, -2), aId, aVisible: !aShadow || aId != 3);
		}

		void Begin(mGpuResidentRenderer.tRenderer aGpu) =>
		aGpu.Begin(Env.Camera, Env.LightDirection, V2(129, 97), V2(99), V2());
		
		void Queue(mGpuResidentRenderer.tRenderer aGpu, mGpuResidentRenderer.tAsset aAsset, tInt32 aId) =>
		aGpu.Queue(aAsset, 0, V3((aId - 2) * 9, -2, -2), aId);
		
		void Check(tBool aValue, tText aMessage)
		{
			if (!aValue)
			{
				throw new Exception(aMessage);
			}
			
			Checks++;
		}
	}

	private static tColor[,,] Cube(tInt32 aSize, tInt32 aMaterials, tInt32 aColor)
	{
		var Result = new tColor[aSize, aSize, aSize];
		
		for (var X = 0; X < aSize; X++)
		{
			for (var Y = 0; Y < aSize; Y++)
			{
				for (var Z = 0; Z < aSize; Z++)
				{
					Result[X, Y, Z] = RGBA(
						(tNat8)(1 + aColor % 4),
						2,
						3,
						aMaterials == 2 || aMaterials == 3 && (X + Y + Z) % 2 == 0
					);
				}
			}
		}
		
		return Result;
	}
}