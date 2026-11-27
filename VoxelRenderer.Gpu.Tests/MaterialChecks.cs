using System;
using System.Linq;
using System.Runtime.InteropServices;
using static mV2;
using static mV3;
using static mVoxelRenderer;

internal static class MaterialChecks
{
	internal static tInt32 Run()
	{
		var Checks = 0;
		using var Gpu = new mGpuResidentRenderer.tRenderer();
		var Env = CreateEnv();
		Env.Dir = Env.Angle = 0;
		Env._SetScale(4)._Update();
		var Data = new tColor[3, 3, 3];
		
		for (var Z = 0; Z < 3; Z += 1)
		{
			for (var Y = 0; Y < 3; Y += 1)
			{
				for (var X = 0; X < 3; X += 1)
				{
					Data[X, Y, Z] = new() { Value = Z == 2 ? (tNat8)255 : (tNat8)126 };
				}
			}
		}
		
		var Colors = CustomColors(Data);
		Colors.First = RGB(4, 0, 0);
		Colors.Second = RGB(0, 4, 0);
		var Block = CreateBlock(Data);
		var Asset = Gpu.GetAsset(Data, 0);
		var Size = V2(97, 89);
		var Cpu = CreateSprite(Size);
		var Shadow = CreateShadow(V2(101), V2());

		foreach (var Light in new[] { V3(0, 0, -9), V3(9, 2, 3), V3(-2, 9, -3) })
		{
			Env._SetLightDirection(Light);

			foreach (var Position in new[] { V3(), V3(1, 0, 0), V3(-1, 1, 0) })
			{
				foreach (var Mode in new[] { tShadowMode.Hard, tShadowMode.Soft })
				{
					Shadow.Mode = Mode;
					Env._DrawScene(Cpu, Shadow, [(Position, Block)]);
					Gpu.Begin(Env.Camera, Env.LightDirection, Size, Shadow.Size, Shadow.Offset, aShadowMode: Mode);
					Gpu.Queue(Asset, 0, Position - V3(1), 42);
					Gpu.Render(0, tDebugRenderMode.None, false, V3(), 0, false);
					var Frame = Gpu.ReadbackForValidation();
					Compare(Frame);
					
					Check(
						Frame.Canvas.Color.Cast<tColor>().Any(a => a.IsTransparent())
						&& Frame.Canvas.Color.Cast<tColor>().Any(a => !a.IsEmpty() && !a.IsTransparent()),
						"The GPU did not retain both material layers."
					);
					
					for (var Y = 0; Y < Size.Y; Y += 1)
					{
						for (var X = 0; X < Size.X; X += 1)
						{
							if (Frame.Canvas.Color[X, Y].IsTransparent() && ((X + Y) & 1) != 0)
							{
								throw new Exception("GPU transparency was masked before screen composition.");
							}
						}
					}
				}
			}
		}

		var Builds = Gpu.Statistics.SpriteBuilds;
		var Upload = Gpu.Statistics.VoxelUploadBytes;
		Colors.First = RGB(0, 0, 4);
		Colors.Second = RGB(4, 4, 0);
		Env._DrawScene(Cpu, Shadow, [(V3(), Block)]);
		Gpu.Begin(Env.Camera, Env.LightDirection, Size, Shadow.Size, Shadow.Offset, aShadowMode: Shadow.Mode);
		Gpu.Queue(Asset, 0, V3(-1), 42);
		Gpu.Render(0, tDebugRenderMode.None, false, V3(), 0, false);
		Compare(Gpu.ReadbackForValidation());
		
		Check(
			Gpu.Statistics.SpriteBuilds == Builds && Gpu.Statistics.VoxelUploadBytes == Upload,
			"Custom defaults were baked into GPU sprite colors."
		);
		
		var Glass = Gpu.GetAsset(
			new tColor[1, 1, 1]
			{
				{
					{ new() { Value = 254 } },
				},
			},
			0
		);
		
		Gpu.Begin(Env.Camera, Env.LightDirection, Size, V2(101), V2());
		Gpu.Queue(Glass, 0, V3(), 7);
		Gpu.Render(0, tDebugRenderMode.None, false, V3(), 0, false);
		
		Check(
			Gpu.ReadbackForValidation().Shadow.Deep.Cast<tInt16>().All(a => a == tInt16.MaxValue),
			"A transparent custom color entered the GPU shadow map."
		);
		
		return Checks;

		void Compare((tSprite Canvas, tShadow Shadow, tInt32[] Pixels) aFrame)
		{
			Check(
				Cpu.Color.Cast<tColor>().SequenceEqual(aFrame.Canvas.Color.Cast<tColor>())
				&& Shadow.Deep.Cast<tInt16>().SequenceEqual(aFrame.Shadow.Deep.Cast<tInt16>()),
				"Custom/transparent CPU and GPU materials or shadows differ."
			);
			
			var Pixels = Enumerable.Repeat(-1, Size.X * Size.Y).ToArray();
			var Pin = GCHandle.Alloc(Pixels, GCHandleType.Pinned);
			
			try
			{
				Env._RenderToBuffer(Cpu, Shadow, Pin.AddrOfPinnedObject(), Size, tDebugRenderMode.None);
			}
			finally
			{
				Pin.Free();
			}
			
			Check(Pixels.SequenceEqual(aFrame.Pixels), "Custom/transparent CPU and GPU shading differ.");
		}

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