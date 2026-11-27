using System;
using System.Linq;
using System.Runtime.InteropServices;
using static mV2;
using static mV3;
using static mVoxelRenderer;

internal static class BatchChecks
{
	internal static tInt32 Run()
	{
		using var Gpu = new mGpuResidentRenderer.tRenderer();
		var Env = CreateEnv();
		var Checks = 0;
		void Check(tBool Value, tText Message) { if (!Value) { throw new Exception(Message); } Checks++; }
		
		static tColor[,,] Cube(tInt32 N, tColor Color)
		{
			var Data = new tColor[N,N,N];
			for (var X=0; X<N; X++) for (var Y=0; Y<N; Y++) for (var Z=0; Z<N; Z++) { Data[X,Y,Z]=Color; }
			return Data;
		}
		
		var Sources = new[] { Cube(31, RGB(1,2,3)), Cube(3, RGB(4,1,2)), Cube(3, RGB(2,4,1)), Cube(7, RGBA(1,3,4,true)) };
		var Assets = Sources.Select(Data => Gpu.GetAsset(Data,0)).ToArray();
		var Items = Enumerable.Range(0,101).Select(I => (Kind: I==0 ? 0 : I%3+1, Position: I==0 ? V3(-15,-15,-24) : V3((I%9-4)*6,(I/9-5)*6,2))).ToList();
		// Equal-depth winners must retain original command order across size buckets.
		Items.Add((1,V3(-1,-1,8)));
		Items.Add((2,V3(-1,-1,8)));
		
		foreach (var Light in new[] { V3(5,-3,-9), V3(-9,3,-2), V3(2,9,3), V3(2,-9,3) })
		foreach (var Size in new[] { V2(257,193), V2(81,73) })
		{
			Env._SetScale(2)._SetLightDirection(Light)._Update();
			var Cpu = CreateSprite(Size)._Clear();
			var Shadow = CreateShadow(V2(301,293), V2(7,-5))._Clear();
			Gpu.Begin(Env.Camera, Light, Size, Shadow.Size, Shadow.Offset);
			
			foreach (var (Kind, Position) in Items)
			{
				Env._DrawTo(Cpu, Shadow, CreateBlock(Sources[Kind]), Position+V3(Sources[Kind].GetLength(0)/2));
				Gpu.Queue(Assets[Kind],0,Position,Kind);
			}
			
			var Reads=Gpu.Statistics.ValidationReadBytes;
			Gpu.Render(0,tDebugRenderMode.None,false,V3(),0,false);
			Gpu.Render(0,tDebugRenderMode.None,false,V3(),0,false);
			Check(Gpu.Statistics.ValidationReadBytes==Reads && Gpu.Statistics.MetadataReadBytes==0 && Gpu.BufferCopyBytes==0, "Size batching introduced GPU readbacks or copies.");
			var Frame=Gpu.ReadbackForValidation();
			Check(Cpu.Color.Cast<tColor>().SequenceEqual(Frame.Canvas.Color.Cast<tColor>()) && Cpu.Deep.Cast<tInt16>().SequenceEqual(Frame.Canvas.Deep.Cast<tInt16>()), "Heterogeneous sprite batches changed color, depth or tie ordering.");
			Check(Shadow.Deep.Cast<tInt16>().SequenceEqual(Frame.Shadow.Deep.Cast<tInt16>()), "Heterogeneous shadow batches differ from software.");
			var Pixels=new tInt32[Size.X*Size.Y];
			Array.Fill(Pixels,-1);
			var Pin=GCHandle.Alloc(Pixels,GCHandleType.Pinned);
			try { Env._RenderToBuffer(Cpu,Shadow,Pin.AddrOfPinnedObject(),Size,tDebugRenderMode.None); } finally { Pin.Free(); }
			Check(Pixels.SequenceEqual(Frame.Pixels), "Size batching changed shaded output.");
			Check(Gpu.Statistics.FrameShadowThreads < 200000, "Small shadow images still inherit the largest image's work area.");
		}
		
		// Cross the GL workgroup X limit; the second dispatch row must map to
		// the final command, including equal-depth instance picking.
		Env._SetScale(9)._Update();
		Gpu.Begin(Env.Camera, Env.LightDirection,V2(128),V2(),V2(),aShadowMode:tShadowMode.Off);
		for (var I=0; I<300; I++) { Gpu.Queue(Assets[0],0,V3(-15),I); }
		Gpu.Render(0,tDebugRenderMode.None,false,V3(),0,false);
		Check(Gpu.Statistics.FrameSpriteThreads > 65535L*128 && Gpu.ReadPixel(V2(64)).Instance==299, "Linear batches lost commands beyond the first dispatch row.");
		return Checks;
	}
}