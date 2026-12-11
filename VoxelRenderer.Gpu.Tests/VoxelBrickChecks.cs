using System;
using System.Linq;
using static mV2;
using static mV3;
using static mVoxelRenderer;

internal static class VoxelBrickChecks
{
	internal static tInt32 Run()
	{
		const tInt32 BrickBytes = 64 * 64 * 64;
		var Checks = 0;
		using var Gpu = new mGpuResidentRenderer.tRenderer();
		var Env = CreateEnv();
		Env.Dir = 3;
		Env.Angle = 2;
		Env._SetScale(1)._SetLightDirection(V3(5, -3, -9))._Update();
		var Dense = new tColor[16, 16, 16];
		var Sparse = new tColor[256, 256, 256];
		var Offset = V3(60);

		for (var X = 1; X < 10; X++)
		for (var Y = 1; Y < 10; Y++)
		for (var Z = 1; Z < 9; Z++)
		{
			var Color = RGB(2, 4, 3).WithTransparency((X + Y + Z) % 4 == 0);
			Dense[X, Y, Z] = Sparse[X + Offset.X, Y + Offset.Y, Z + Offset.Z] = Color;
		}

		var Small = Gpu.GetAsset(Dense, 0);
		var Before = Gpu.Statistics.VoxelUploadBytes;
		var Large = Gpu.GetAsset(Sparse, 0);
		Check(Gpu.Statistics.VoxelUploadBytes - Before == 8 * BrickBytes, "Only the eight occupied 64-cubes may upload voxel payload.");
		Check(Large.Bytes == 8 * BrickBytes + 64 * 8 && Large.Min == Small.Min + Offset && Large.Max == Small.Max + Offset, "The brick table changed cache accounting or bounds.");
		var Partial = new tColor[65, 3, 5];
		Partial[64, 2, 4] = RGB(4, 1, 0);
		var Edge = Gpu.GetAsset(Partial, 0);
		Check(Edge.BrickCount == 1 && Edge.Bytes == 32, "A partial edge brick must reserve only its aligned actual dimensions.");
		Partial[0, 0, 0] = RGB(4, 1, 0);
		var FilledBricks = Gpu.GetAsset(Partial, 1);
		Check(FilledBricks.BrickCount == -1 && FilledBricks.Bytes == 976, "Dense storage must be retained when a brick table would increase the source size.");
		var Empty = Gpu.GetAsset(new tColor[128, 128, 128], 0);
		Check(Empty.Empty && Empty.BrickCount == 0 && Empty.Bytes == 64, "Empty bricks must share the implicit zero source.");
		Check(ReferenceEquals(Large, Gpu.GetAsset(Sparse, 0)), "An unchanged source must reuse its brick storage.");
		var Size = V2(141, 139);
		var Shadow = V2(101);

		foreach (var Mode in new[] { tSmoothingMode.Off, tSmoothingMode.Stay3, tSmoothingMode.Expand3 })
		{
			CustomColors(Dense).SmoothMode = CustomColors(Sparse).SmoothMode = Mode;

			foreach (var Rotation in new[] { 0, 1, 20 })
			{
				var Shift = mVoxelOrientation.Point(Offset, Rotation, Large.Size) - mVoxelOrientation.Point(V3(), Rotation, Small.Size);
				Render(Dense, Rotation, V3());
				var Expected = Gpu.ReadbackForValidation();
				Render(Sparse, Rotation, -Shift);
				var Actual = Gpu.ReadbackForValidation();
				
				Check(
					Actual.Pixels.SequenceEqual(Expected.Pixels)
					&& Actual.Canvas.Deep.Cast<tInt16>().SequenceEqual(Expected.Canvas.Deep.Cast<tInt16>())
					&& Actual.Canvas.Normal.Cast<(tInt8, tInt8)>().SequenceEqual(Expected.Canvas.Normal.Cast<(tInt8, tInt8)>())
					&& Actual.Canvas.PosBits.Cast<tNat8>().SequenceEqual(Expected.Canvas.PosBits.Cast<tNat8>())
					&& Actual.Shadow.Deep.Cast<tInt16>().SequenceEqual(Expected.Shadow.Deep.Cast<tInt16>()),
					$"The brick boundaries changed color, depth, normals, position or shadows for {Mode} / {Rotation}."
				);
			}
		}

		return Checks;

		void Render(tColor[,,] aSource, tInt32 aRotation, tV3 aPosition)
		{
			var Reads = Gpu.BufferReadBytes;
			var Uploads = Gpu.Statistics.VoxelUploadBytes;
			Gpu.Begin(Env.Camera, Env.LightDirection, Size, Shadow, V2());
			Gpu.Queue(Gpu.GetAsset(aSource, 0), aRotation, aPosition - V3(5), 7);
			Gpu.Render(0, tDebugRenderMode.None, false, V3(), 0, false);
			
			Check(
				Gpu.BufferReadBytes == Reads && Gpu.BufferCopyBytes == 0 && Gpu.Statistics.VoxelUploadBytes == Uploads,
				"Rendering reused sources must not read or copy GPU buffers or upload the voxel payload again."
			);
		}

		void Check(tBool aCondition, tText aMessage)
		{
			if (!aCondition) { throw new Exception(aMessage); }
			Checks++;
		}
	}
}