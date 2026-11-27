using System;
using System.Linq;
using System.Runtime.InteropServices;
using static mV2;
using static mV3;
using static mVoxelRenderer;

internal static class ResidentChecks
{
	internal static tInt32 Run()
	{
		using var Gpu = new mGpuResidentRenderer.tRenderer();
		var Checks = 0;
		var Env = CreateEnv();
		Env._SetScale(1)._SetLightDirection(V3(5, -3, -9))._Update();
		var Data = new tColor[9, 9, 9];
		
		for (var X = 0; X < 9; X++)
		for (var Y = 0; Y < 9; Y++)
		for (var Z = 0; Z < 9; Z++)
		{
			Data[X, Y, Z] =
			(X + Y + Z) % 7 == 0
			? default
			: RGBA((tNat8)(X % 5), (tNat8)(Y % 5), (tNat8)(Z % 5), (X + Y + Z) % 11 == 0);
		}
		
		var Asset = Gpu.GetAsset(Data, 0);
		Check(Asset.Min == V3() && Asset.Max == V3(9), "GPU bounds did not cover the source.");

		foreach (var Dir in new[] { 0, 5, 18, 27 })
		foreach (var Angle in new[] { 0, 3, 6 })
		foreach (var Rotation in new[] { 0, 1, 2, 3 })
		{
			Env.Dir = Dir;
			Env.Angle = Angle;
			Env._Update();
			var Rotated = Data;
			
			for (var R = 0; R < Rotation; R++)
			{
				var Next = new tColor[9, 9, 9];
				
				for (var X = 0; X < 9; X++)
				for (var Y = 0; Y < 9; Y++)
				for (var Z = 0; Z < 9; Z++)
				Next[8 - Y, X, Z] = Rotated[X, Y, Z];
				
				Rotated = Next;
			}
			
			var Size = V2(111, 93);
			var Cpu = CreateSprite(Size)._Clear();
			var Shadow = CreateShadow(V2(99, 97), V2(4, -3))._Clear();
			Env._DrawTo(Cpu, Shadow, CreateBlock(Rotated), V3(3, -2, 1));
			Gpu.Begin(Env.Camera, Env.LightDirection, Size, Shadow.Size, Shadow.Offset);
			Gpu.Queue(Asset, Rotation, V3(3, -2, 1) - V3(4), 23);
			Gpu.Render(0, tDebugRenderMode.None, false, V3(), 0, false);
			
			Check(
				Gpu.Statistics.ValidationReadBytes == 0 || Checks > 1,
				"Rendering performed an implicit full readback."
			);
			
			var Frame = Gpu.ReadbackForValidation();

			for (var X = 0; X < Size.X; X++)
			for (var Y = 0; Y < Size.Y; Y++)
			{
				if (
					Cpu.Color[X, Y] != Frame.Canvas.Color[X, Y]
					|| (
						Cpu.Color[X, Y].Value != 0
						&& (
							Cpu.Deep[X, Y] != Frame.Canvas.Deep[X, Y]
							|| Cpu.Normal[X, Y] != Frame.Canvas.Normal[X, Y]
							|| Cpu.PosBits[X, Y] != Frame.Canvas.PosBits[X, Y]
						)
					)
				)
				{
					throw new Exception(
						$"Resident canvas mismatch {Dir}/{Angle}/rot{Rotation} at {X},{Y}: cpu={Cpu.Color[X, Y].Value}/{Cpu.Deep[X, Y]}, gpu={Frame.Canvas.Color[X, Y].Value}/{Frame.Canvas.Deep[X, Y]}"
					);
				}
			}

			Checks++;
			var Pixels = new tInt32[Size.X * Size.Y];
			Array.Fill(Pixels, -1);
			var Pin = GCHandle.Alloc(Pixels, GCHandleType.Pinned);
			
			try
			{
				Env._RenderToBuffer(Cpu, Shadow, Pin.AddrOfPinnedObject(), Size, tDebugRenderMode.None);
			}
			finally
			{
				Pin.Free();
			}
			
			for (var I = 0; I < Pixels.Length; I++)
			{
				if (Pixels[I] != Frame.Pixels[I])
				throw new Exception(
					$"Resident shade mismatch {Dir}/{Angle}/rot{Rotation} at {I % Size.X},{I / Size.X}: cpu={Pixels[I]:X}, gpu={Frame.Pixels[I]:X}"
				);
			}
			
			Checks++;
			
			var P = Enumerable
			.Range(0, Pixels.Length)
			.Select(i => V2(i % Size.X, i / Size.X))
			.First(p => Cpu.Color[p.X, p.Y].Value != 0);
			
			var Before = Gpu.Statistics.PickReadBytes;
			var Pick = Gpu.ReadPixel(P);
			
			Check(
				Pick.Position == Env.To3D(Cpu, P) && Pick.Color == Cpu.Color[P.X, P.Y] && Pick.Instance == 23,
				"Resident picking did not return the GPU surface."
			);
			
			Gpu.ReadPixel(P);
			
			Check(
				Gpu.Statistics.PickReadBytes == Before + 32,
				"Picking transferred more than a single cached pixel record."
			);
		}

		var Build = Gpu.Statistics.SpriteBuilds;
		var Upload = Gpu.Statistics.VoxelUploadBytes;
		Env.Dir = 18;
		Env.Angle = 3;
		Env._Update();
		Gpu.Begin(Env.Camera, Env.LightDirection, V2(128), V2(64), V2());
		
		for (var I = 0; I < 256; I++)
		Gpu.Queue(Asset, 0, V3(-4), I);
		
		var Batches = Gpu.Statistics.BatchDispatches;
		Gpu.Render(0, tDebugRenderMode.None, false, V3(), 0, false);
		
		Check(
			Gpu.Statistics.BatchDispatches - Batches == 5,
			"A mixed-material scene must use two opaque, two transparent and one shadow batch, independent of instance count."
		);
		
		Check(
			Gpu.Statistics.VoxelUploadBytes == Upload && Gpu.Statistics.SpriteBuilds <= Build + 1,
			"Duplicating instances uploaded or rasterized their voxel source again."
		);
		
		// Sparse/even bounds, shadow atlas phases (including negative coordinates),
		// all principal light axes, scaled patterns and the complete debug output.
		var Sparse = new tColor[10, 10, 10];
		
		for (var X = 3; X < 7; X += 1)
		{
			for (var Y = 4; Y < 9; Y += 1)
			{
				for (var Z = 2; Z < 8; Z += 1)
				{
					Sparse[X, Y, Z] =
					(X + Y + Z) % 7 == 0
					? default
					: RGBA((tNat8)(X % 5), (tNat8)(Y % 5), (tNat8)(Z % 5), (X + Y + Z) % 11 == 0);
				}
			}
		}
		
		var SparseAsset = Gpu.GetAsset(Sparse, 0);
		
		foreach (var Scale in new[] { 2, 4, 6, 36 })
		{
			Verify(Sparse, SparseAsset, 1, V3(-5, 2, 1), V3(5, -3, -9), Scale);
		}

		foreach (
			var Light in new[] { V3(5, -3, -9), V3(2, 3, 9), V3(9, 2, 3), V3(-9, 3, -2), V3(2, 9, 3), V3(2, -9, 3) }
		)
		{
			foreach (var Rotation in new[] { 0, 1, 2, 3 })
			{
				foreach (var Offset in new[] { V3(-9, -7, -5), V3(2, 3, 4), V3(11, 12, 13) })
				{
					Verify(Sparse, SparseAsset, Rotation, Offset, Light);
				}
			}
		}

		var Old = Gpu.Statistics.VoxelUploadBytes;
		Sparse[1, 2, 9] = RGB(4, 4, 4);
		var Changed = Gpu.GetAsset(Sparse, 1);
		
		Check(
			Changed.Min == V3(1, 2, 2)
			&& Changed.Max == V3(7, 9, 10)
			&& Gpu.Statistics.VoxelUploadBytes == Old + Sparse.Length,
			"An edited source did not invalidate its GPU bounds/upload."
		);
		
		Verify(Sparse, Changed, 3, V3(-5, 2, 1), V3(5, -3, -9));
		var ResidentEntries = Gpu.SpriteEntries;
		Gpu.GetAsset(Sparse, 2);
		Check(Gpu.SpriteEntries < ResidentEntries, "A source revision retained outdated sprite atlas entries.");
		
		// Exercise source eviction and reuse without making full CPU images.
		for (var I = 0; I < 260; I += 1)
		{
			Gpu.Begin(Env.Camera, Env.LightDirection, V2(16), V2(), V2());
			Gpu.GetAsset(new tColor[1, 1, 1], 0);
		}
		
		var Reloaded = Gpu.GetAsset(Data, 0);
		
		Check(
			!ReferenceEquals(Reloaded, Asset) && Reloaded.Max == V3(9),
			"An evicted source was not uploaded with fresh GPU metadata."
		);
		
		return Checks;
		
		void Check(tBool C, tText M)
		{
			if (!C)
			throw new Exception(M);
			
			Checks++;
		}

		void Verify(
			tColor[,,] aData,
			mGpuResidentRenderer.tAsset aAsset,
			tInt32 aRotation,
			tV3 aOrigin,
			tV3 aLight,
			tInt32 aScale = 3
		)
		{
			var N = aData.GetLength(0);
			var Rotated = aData;
			
			for (var R = 0; R < aRotation; R += 1)
			{
				var Next = new tColor[N, N, N];
				
				for (var X = 0; X < N; X += 1)
				{
					for (var Y = 0; Y < N; Y += 1)
					{
						for (var Z = 0; Z < N; Z += 1)
						{
							Next[N - 1 - Y, X, Z] = Rotated[X, Y, Z];
						}
					}
				}
				
				Rotated = Next;
			}
			
			var Min = V3(N);
			var Max = V3();
			
			for (var X = 0; X < N; X += 1)
			{
				for (var Y = 0; Y < N; Y += 1)
				{
					for (var Z = 0; Z < N; Z += 1)
					{
						if (Rotated[X, Y, Z].Value != 0)
						{
							Min = mV3.Min(Min, V3(X, Y, Z));
							Max = mV3.Max(Max, V3(X + 1, Y + 1, Z + 1));
						}
					}
				}
			}
			
			var Bounds = aAsset.Bounds(aRotation);
			Check(Bounds.Min == Min && Bounds.Max == Max, "Rotated GPU occupied bounds differ from voxel data.");
			var Span = Max - Min;
			var Padded = Span + V3(1 - Span.X % 2, 1 - Span.Y % 2, 1 - Span.Z % 2);
			var Crop = new tColor[Padded.X, Padded.Y, Padded.Z];
			
			for (var X = 0; X < Span.X; X += 1)
			{
				for (var Y = 0; Y < Span.Y; Y += 1)
				{
					for (var Z = 0; Z < Span.Z; Z += 1)
					{
						Crop[X, Y, Z] = Rotated[X + Min.X, Y + Min.Y, Z + Min.Z];
					}
				}
			}
			
			Env.Dir = 18;
			Env.Angle = 3;
			Env._SetScale(aScale)._SetLightDirection(aLight)._Update();
			var Size = V2(147, 129);
			var Cpu = CreateSprite(Size)._Clear();
			var Shadow = CreateShadow(V2(181, 179), V2(7, -5))._Clear();
			Env._DrawTo(Cpu, Shadow, CreateBlock(Crop), aOrigin + Min + Padded / 2);

			foreach (var ShadowMode in new[] { tShadowMode.Hard, tShadowMode.Soft })
			{
				Shadow.Mode = ShadowMode;
				Gpu.Begin(Env.Camera, Env.LightDirection, Size, Shadow.Size, Shadow.Offset, Shadow.Origin, ShadowMode);
				Gpu.Queue(aAsset, aRotation, aOrigin, 37);

				foreach (var Mode in Enum.GetValues<tDebugRenderMode>())
				{
					var Reads = Gpu.Statistics.ValidationReadBytes;
					Gpu.Render(0, Mode, false, V3(), 0, false);
					Check(Gpu.Statistics.ValidationReadBytes == Reads, "The resident render path read back an image.");
					var Frame = Gpu.ReadbackForValidation();
					
					Check(
						Shadow.Deep.Cast<tInt16>().SequenceEqual(Frame.Shadow.Deep.Cast<tInt16>()),
						$"Cached shadow mismatch: {aLight}, rot={aRotation}, origin={aOrigin}."
					);
					
					var Pixels = new tInt32[Size.X * Size.Y];
					Array.Fill(Pixels, -1);
					var Pin = GCHandle.Alloc(Pixels, GCHandleType.Pinned);
					
					try
					{
						Env._RenderToBuffer(Cpu, Shadow, Pin.AddrOfPinnedObject(), Size, Mode);
					}
					finally
					{
						Pin.Free();
					}
					
					Check(
						Pixels.SequenceEqual(Frame.Pixels),
						$"Resident cropped/scaled shading mismatch: {Mode}, light={aLight}, rot={aRotation}, origin={aOrigin}."
					);
				}
			}
		}
	}
}