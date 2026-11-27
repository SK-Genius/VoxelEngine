using System;
using System.Diagnostics;
using static mV2;
using static mV3;
using static mVoxelRenderer;

internal static class Benchmark
{
	public static tInt32 Run()
	{
		using var Gpu = new mGpuResidentRenderer.tRenderer();
		Console.WriteLine(Gpu.Name);
		
		Console.WriteLine(
			"Resident atlas, 256 instances; includes completion and one 32-byte pick, no full image readback."
		);
		
		var Env = CreateEnv();
		Env.Dir = 18;
		Env.Angle = 3;
		Env._SetScale(1)._SetLightDirection(V3(5, -3, -9))._Update();
		var Data = new tColor[27, 27, 27];
		
		for (var X = 8; X < 19; X += 1)
		{
			for (var Y = 8; Y < 19; Y += 1)
			{
				for (var Z = 0; Z < 20; Z += 1)
				{
					Data[X, Y, Z] = RGB(3, 2, 1);
				}
			}
		}
		
		var Asset = Gpu.GetAsset(Data, 0);

		foreach (var Size in new[] { V2(640, 360), V2(1280, 720), V2(1920, 1080) })
		{
			var Times = new tReal64[40];

			for (var Frame = -8; Frame < 40; Frame += 1)
			{
				var Start = Stopwatch.GetTimestamp();
				Gpu.Begin(Env.Camera, Env.LightDirection, Size, V2(640), V2());
				
				for (var I = 0; I < 256; I += 1)
				{
					Gpu.Queue(Asset, 0, V3((I % 16 - 8) * 27, (I / 16 - 8) * 27, 0), I);
				}
				
				Gpu.Render(0, tDebugRenderMode.None, false, V3(), 0, false);
				Gpu.ReadPixel(Size / 2);
				
				if (Frame >= 0)
				{
					Times[Frame] = Stopwatch.GetElapsedTime(Start).TotalMilliseconds;
				}
			}

			Array.Sort(Times);
			Console.WriteLine($"{Size.X}x{Size.Y}: median {Times[20]:F3} ms, p95 {Times[38]:F3} ms.");
		}

		Console.WriteLine(
			$"Voxel uploads {Gpu.Statistics.VoxelUploadBytes}; full readbacks {Gpu.Statistics.ValidationReadBytes} bytes."
		);
		
		return 0;
	}
}