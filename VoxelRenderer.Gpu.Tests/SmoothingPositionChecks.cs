using System;
using System.IO;
using System.Linq;
using static mV2;
using static mV3;
using static mVoxelRenderer;

internal static class SmoothingPositionChecks
{
	internal static tInt32 Run()
	{
		var Checks = 0;
		void Check(tBool aValue, tText aMessage) { if (!aValue) { throw new Exception(aMessage); } Checks++; }
		var Data = new tColor[29, 29, 3];
		
		for (var X = 0; X < 28; X++)
		for (var Y = 0; Y < 28; Y++)
		{
			Data[X, Y, 0] = RGB(3, 3, 2);
			Data[X, Y, 1] = new() { Value = cCustomColor2 };
			if (X % 9 != 0 && Y % 9 != 0) { Data[X, Y, 2] = new() { Value = cCustomColor1 }; }
		}
		
		CustomColors(Data).SmoothMode = tSmoothingMode.Stay3;
		var Env = CreateEnv();
		Env.PatternFileWatcher.SetFile(new(Path.Combine(AppContext.BaseDirectory, "Patterns4_6x9.txt")));
		Env.Dir = 3;
		Env.Angle = 2;
		Env._SetScale(1)._SetLightDirection(V3(5, -3, -9))._Update();
		var Block = CreateBlock(Data);
		var Full = GetSpriteSize(V3(29, 29, 3), Env.Camera.M);
		var Sprite = Env.HotReload.DLL.BuildSprite(Env.Camera, Block, Full, V2(), Full);
		var Edge = V2(25, 54);
		var Inner = V2(79, 90);
		var EdgePosition = V3(7, 1, 2) - V3(14, 14, 1);
		var InnerPosition = V3(7, 19, 2) - V3(14, 14, 1);
		tNat8 Bits(tV3 aP) => (tNat8)(((aP.X & 3) << 4) | ((aP.Y & 3) << 2) | (aP.Z & 3));
		Check(Sprite.PosBits[Edge.X, Edge.Y] == Bits(EdgePosition), "The edge pixel references the grout floor instead of its contributing stone voxel.");
		Check(Sprite.PosBits[Inner.X, Inner.Y] == Bits(InnerPosition), "The interior pixel references the stone across the groove instead of its contributing voxel.");
		
		foreach (var P in new[] { Edge, Inner })
		{
			Check(Sprite.Color[P.X, P.Y].Value == cCustomColor1 && Sprite.Rgb[P.X, P.Y] == 0, "Reduction mixed the stone color with the grout instead of using the picking donor.");
		}
		
		Check(Sprite.Deep[Inner.X, Inner.Y] - Sprite.Deep[Edge.X, Edge.Y] == 72 && Sprite.Normal[Inner.X, Inner.Y] == Sprite.Normal[Edge.X, Edge.Y], "Corresponding edge/interior samples changed depth or normals.");
		var Clipped = Env.HotReload.DLL.BuildSprite(Env.Camera, Block, Full, V2(20, 45), V2(70, 55));
		foreach (var P in new[] { Edge, Inner }) { Check(Clipped.PosBits[P.X - 20, P.Y - 45] == Sprite.PosBits[P.X, P.Y], "Sprite clipping changed the selected contributor."); }
		var Canvas = CreateSprite(V2(200, 180));
		var Shadow = CreateShadow(V2(), V2(), tShadowMode.Off);
		Env._DrawScene(Canvas, Shadow, [(V3(), Block)]);
		using var Gpu = new mGpuResidentRenderer.tRenderer();
		var Asset = Gpu.GetAsset(Data, 0);
		var Reads = Gpu.BufferReadBytes;
		Gpu.Begin(Env.Camera, Env.LightDirection, Canvas.Size, V2(), V2(), aShadowMode: tShadowMode.Off);
		Gpu.Queue(Asset, 0, -V3(14, 14, 1), 7);
		Gpu.Render(0, tDebugRenderMode.None, false, V3(), 0, false);
		Check(Gpu.BufferReadBytes == Reads && Gpu.Statistics.ValidationReadBytes == 0 && Gpu.BufferCopyBytes == 0 && Gpu.Statistics.MetadataReadBytes == 0, "Contributor selection read back or copied GPU data during rendering.");
		var Frame = Gpu.ReadbackForValidation();
		Check(Canvas.PosBits.Cast<tNat8>().SequenceEqual(Frame.Canvas.PosBits.Cast<tNat8>()) && Canvas.Deep.Cast<tInt16>().SequenceEqual(Frame.Canvas.Deep.Cast<tInt16>()) && Canvas.Normal.Cast<(tInt8, tInt8)>().SequenceEqual(Frame.Canvas.Normal.Cast<(tInt8, tInt8)>()), "Software/GPU disagree on contributing positions, depth or normals.");
		var Origin = (Canvas.Size - Full) >> 1;
		
		foreach (var (P, Position) in new[] { (Edge, EdgePosition), (Inner, InnerPosition) })
		{
			var Point = P + Origin;
			Reads = Gpu.BufferReadBytes;
			var Pick = Gpu.ReadPixel(Point);
			Check(Pick.Position == Position && Pick.Position == Env.To3D(Canvas, Point) && Pick.Instance == 7 && Gpu.BufferReadBytes - Reads == 32, "Picking did not retain the contributing original voxel or exceeded one pixel readback.");
			Check(Pick.Color == CustomColors(Data).First && Pick.Color == Canvas.Color[Point.X, Point.Y] && Pick.Color == Frame.Canvas.Color[Point.X, Point.Y], "The picked and rendered colors disagree on the donor material.");
		}

		var Builds = Gpu.Statistics.SmoothingBuilds;
		var Palette = new tCustomColors { First = RGB(0, 4, 0), Second = RGB(4, 4, 2) };
		Gpu.Begin(Env.Camera, Env.LightDirection, Canvas.Size, V2(), V2(), aShadowMode: tShadowMode.Off);
		Gpu.Queue(Asset, 0, -V3(14, 14, 1), 7, Palette);
		Gpu.Render(0, tDebugRenderMode.None, false, V3(), 0, false);
		Check(Gpu.Statistics.SmoothingBuilds == Builds && Gpu.ReadPixel(Edge + Origin).Color == Palette.First, "An instance palette override must resolve the donor slot without rebuilding the smoothed sprite.");
		
		return Checks;
	}
}