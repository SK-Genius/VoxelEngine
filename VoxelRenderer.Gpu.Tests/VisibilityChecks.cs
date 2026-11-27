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
		using var Gpu = new mGpuResidentRenderer.tRenderer();
		var Env = CreateEnv();
		Env._SetScale(12)._SetLightDirection(V3(9, 0, -9))._Update();
		var Data = new tColor[9, 9, 9];
		
		for (var Z = 0; Z < 9; Z += 1)
		{
			for (var Y = 0; Y < 9; Y += 1)
			{
				for (var X = 0; X < 9; X += 1)
				{
					Data[X, Y, Z] = RGB(3, 2, 1);
				}
			}
		}
		
		var Receiver = Gpu.GetAsset(Data, 0);
		
		var Caster = Gpu.GetAsset(
			new tColor[1, 1, 1]
			{
				{
					{ RGB(4, 4, 4) },
				},
			},
			0
		);
		
		var Size = V2(131, 123);
		Gpu.Begin(Env.Camera, Env.LightDirection, Size, V2(101), V2());
		Gpu.Queue(Receiver, 0, V3(-4), 11);
		var Builds = Gpu.Statistics.SpriteBuilds;
		Gpu.Queue(Caster, 0, V3(18, 0, 18), 22);
		
		Check(
			Builds == 1 && Gpu.Statistics.SpriteBuilds == Builds,
			"The GPU rasterized an offscreen shadow caster as a sprite."
		);
		
		Gpu.Render(0, tDebugRenderMode.None, false, V3(), 0, false);
		var Frame = Gpu.ReadbackForValidation();
		
		Check(
			ShadowDistance(Frame.Shadow, Env.LightDirection, V3()) < -9,
			"GPU culling removed the shadow of an offscreen caster."
		);
		
		var P = Enumerable
		.Range(0, Size.X * Size.Y)
		.Select(i => V2(i % Size.X, i / Size.X))
		.First(p => Frame.Canvas.Color[p.X, p.Y].Value != 0);
		
		Check(Gpu.ReadPixel(P).Instance == 11, "Compacting visible GPU commands changed picking IDs.");
		Gpu.Begin(Env.Camera, Env.LightDirection, Size, V2(101), V2(), V3(18, 0, 18));
		Gpu.Queue(Receiver, 0, V3(-22, -4, -22), 11);
		Gpu.Queue(Caster, 0, V3(), 22);
		Gpu.Render(0, tDebugRenderMode.None, false, V3(), 0, false);
		Frame = Gpu.ReadbackForValidation();
		
		Check(
			Gpu.Statistics.SpriteBuilds == Builds + 1,
			"Panning into view did not lazily create the missing GPU sprite."
		);
		
		P = Enumerable
		.Range(0, Size.X * Size.Y)
		.Select(i => V2(i % Size.X, i / Size.X))
		.First(p => Frame.Canvas.Color[p.X, p.Y].Value != 0);
		
		Check(Gpu.ReadPixel(P).Instance == 22, "Panning into view retained an old picking command.");
		Builds = Gpu.Statistics.SpriteBuilds;
		Gpu.Begin(Env.Camera, Env.LightDirection, Size, V2(), V2(), aShadowMode: tShadowMode.Off);
		Gpu.Queue(Receiver, 0, V3(1000), 33);
		Gpu.Render(0, tDebugRenderMode.None, false, V3(), 0, false);
		
		Check(
			Gpu.Statistics.SpriteBuilds == Builds
			&& Gpu.ReadbackForValidation().Canvas.Color.Cast<tColor>().All(a => a.Value == 0),
			"An empty GPU viewport generated sprites or retained old pixels."
		);
		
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