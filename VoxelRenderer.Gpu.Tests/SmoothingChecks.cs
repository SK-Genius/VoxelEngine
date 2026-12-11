using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using static mV2;
using static mV3;
using static mVoxelRenderer;

internal static class SmoothingChecks
{
	internal static tInt32 Run(tBool aTilesOnly = false)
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
		
		var Initialization = System.Diagnostics.Stopwatch.StartNew();
		Console.WriteLine("Initializing GPU renderer...");
		using var Gpu = new mGpuResidentRenderer.tRenderer();
		Console.WriteLine($"GPU initialized in {Initialization.Elapsed.TotalMilliseconds:F0} ms.");
		var Env = CreateEnv();
		Env._SetLightDirection(V3(5, -3, -9));
		if (aTilesOnly) { Tiled(); TransferPolicy(); return Checks; }

		foreach (var Edge in new[] { 8, 9 })
		{
			var Data = new tColor[Edge, Edge, Edge];

			for (var X = 1; X < Edge - 1; X++)
			{
				for (var Y = 1; Y < Edge - 1; Y++)
				{
					for (var Z = 1; Z < Edge - 1; Z++)
					{
						if ((X + Y + Z) % 5 == 0)
						{
							continue;
						}
						
						Data[X, Y, Z] =
						(X + Z) % 3 == 0 ? new tColor { Value = cCustomColor1 }
						: (Y + Z) % 3 == 0 ? new tColor { Value = cCustomColor2 }
						: RGB((tNat8)(X % 5), (tNat8)(Y % 5), (tNat8)(Z % 5));
						
						Data[X, Y, Z] = Data[X, Y, Z].WithTransparency((X + Y + Z) % 4 == 0);
					}
				}
			}

			var Defaults = CustomColors(Data);
			Defaults.Smoothing = true;
			Defaults.First = RGB(4, 0, 0);
			Defaults.Second = RGB(0, 0, 4);
			var SourceReads = Gpu.BufferReadBytes;
			var Asset = Gpu.GetAsset(Data, 0);
			var Upload = Gpu.Statistics.VoxelUploadBytes;
			
			Check(
				Gpu.BufferReadBytes == SourceReads && Gpu.Statistics.MetadataReadBytes == 0,
				"Loading a source read GPU metadata back to the CPU."
			);
			
			foreach (var Mode in Enum.GetValues<tSmoothingMode>().Where(a => a != tSmoothingMode.Off))
			{
				Defaults.SmoothMode = Mode;
				Asset = Gpu.GetAsset(Data, 0);
				
				foreach (var Scale in new[] { 1, 2 })
				{
					foreach (var Step in new[] { 1, 3 })
					{
						foreach (var Orientation in Enumerable.Range(0, 96))
						{
							Verify(Scale, Step, Orientation, 2, false);
						}
					}
				}

				if (Edge == 9)
				{
					foreach (var File in Directory.GetFiles(AppContext.BaseDirectory, "Patterns*.txt").Order())
					{
						Env.PatternFileWatcher.SetFile(new(File));
					
						foreach (var Scale in new[] { 3, 6 })
						{
							foreach (var Orientation in new[] { 0, 5, 10, 15 })
							{
								Verify(Scale, 1, Orientation, 1, true);
							}
						}
					}
				}

			}

			Check(
				Gpu.Statistics.VoxelUploadBytes == Upload
				&& Gpu.Statistics.MetadataReadBytes == 0
				&& Gpu.BufferCopyBytes == 0
				&& Gpu.Statistics.SmoothingBuilds > 0
				&& Gpu.Statistics.SmoothingDispatches >= 6 * Gpu.Statistics.SmoothingBuilds,
				"Smoothing uploaded derived voxel/image buffers, copied buffers or skipped GPU compute."
			);

			void Verify(tInt32 aScale, tInt32 aStep, tInt32 aOrientation, tInt32 aAngle, tBool aOverride)
			{
				Env._SetScale(aScale);
				Env.Dir = Env.Matrixes.GetLength(0) + Env.Matrixes.GetLength(0) / 2;
				Env.Angle = aAngle;
				Env._Update();
				Env.Camera.PixelStep = aStep;
				var Transformed = new tColor[Edge, Edge, Edge];
				ShareCustomColors(Data, Transformed);

				for (var X = 0; X < Edge; X++)
				{
					for (var Y = 0; Y < Edge; Y++)
					{
						for (var Z = 0; Z < Edge; Z++)
						{
							var P = V3(X, Y, Z);
							
							if ((aOrientation & 4) != 0)
							{
								P = V3(Edge - 1 - P.X, P.Y, P.Z);
							}
							
							if ((aOrientation & 8) != 0)
							{
								P = V3(P.X, Edge - 1 - P.Y, P.Z);
							}

							P = (aOrientation >> 4) switch
							{
								1 => V3(P.X, Edge - 1 - P.Z, P.Y),
								2 => V3(P.X, Edge - 1 - P.Y, Edge - 1 - P.Z),
								3 => V3(P.X, P.Z, Edge - 1 - P.Y),
								4 => V3(P.Z, P.Y, Edge - 1 - P.X),
								5 => V3(Edge - 1 - P.Z, P.Y, P.X),
								_ => P,
							};

							for (var R = 0; R < (aOrientation & 3); R++)
							{
								P = V3(Edge - 1 - P.Y, P.X, P.Z);
							}
							
							Transformed[P.X, P.Y, P.Z] = Data[X, Y, Z];
						}
					}
				}

				var Colors = aOverride ? new tCustomColors { First = RGB(0, 4, 0), Second = RGB(4, 0, 4) } : Defaults;
				var Bounds = Asset.Bounds(aOrientation);
				var Span = Bounds.Max - Bounds.Min;
				var Dimensions = Span + V3(1 - Span.X % 2, 1 - Span.Y % 2, 1 - Span.Z % 2);
				var Cropped = new tColor[Dimensions.X, Dimensions.Y, Dimensions.Z];
				ShareCustomColors(Data, Cropped);
				
				for (var X = 0; X < Span.X; X++)
				{
					for (var Y = 0; Y < Span.Y; Y++)
					{
						for (var Z = 0; Z < Span.Z; Z++)
						{
							Cropped[X, Y, Z] = Transformed[X + Bounds.Min.X, Y + Bounds.Min.Y, Z + Bounds.Min.Z];
						}
					}
				}
				
				var Block = CreateBlock(Cropped);
				Block.CustomColors = Colors;
				var Size = V2(97, 83);
				var Position = V3(2, -1, 1);
				var Cpu = CreateSprite(Size);
				var Shadow = CreateShadow(V2(101, 97), V2(4, -3));
				Env._DrawScene(Cpu, Shadow, [(Position - V3(Edge / 2) + Bounds.Min + Dimensions / 2, Block)]);
				var Reads = Gpu.BufferReadBytes;
				var Validations = Gpu.Statistics.ValidationReadBytes;
				Gpu.Begin(Env.Camera, Env.LightDirection, Size, Shadow.Size, Shadow.Offset, aShadowMode: Shadow.Mode);
				Gpu.Queue(Asset, aOrientation, Position - V3(Edge / 2), 23, Colors);
				Gpu.Render(0, tDebugRenderMode.None, false, V3(), 0, false);
				
				Check(
					Gpu.BufferReadBytes == Reads
					&& Gpu.Statistics.ValidationReadBytes == Validations
					&& Gpu.BufferCopyBytes == 0,
					"A smoothed render copied buffers or performed an implicit readback."
				);
				
				var Frame = Gpu.ReadbackForValidation();
				
				var Context =
				$"mode={Defaults.SmoothMode}, edge={Edge}, scale={aScale}, step={aStep}, orientation={aOrientation}, file={Env.PatternFileWatcher.File.Name}";

				for (var X = 0; X < Size.X; X++)
				{
					for (var Y = 0; Y < Size.Y; Y++)
					{
						if (
							Cpu.Color[X, Y] != Frame.Canvas.Color[X, Y]
							|| Cpu.Deep[X, Y] != Frame.Canvas.Deep[X, Y]
							|| (
								!Cpu.Color[X, Y].IsEmpty()
								&& (
									Cpu.Normal[X, Y] != Frame.Canvas.Normal[X, Y]
									|| Cpu.PosBits[X, Y] != Frame.Canvas.PosBits[X, Y]
									|| Cpu.Rgb[X, Y] != Frame.Canvas.Rgb[X, Y]
								)
							)
						)
						{
							throw new Exception(
								$"GPU smoothing mismatch at {X},{Y}, {Context}: CPU={Cpu.Color[X, Y].Value}/{Cpu.Deep[X, Y]}/{Cpu.Normal[X, Y]}/{Cpu.PosBits[X, Y]}/{Cpu.Rgb[X, Y]:X}; GPU={Frame.Canvas.Color[X, Y].Value}/{Frame.Canvas.Deep[X, Y]}/{Frame.Canvas.Normal[X, Y]}/{Frame.Canvas.PosBits[X, Y]}/{Frame.Canvas.Rgb[X, Y]:X}."
							);
						}
					}
				}

				Check(
					Shadow.Deep.Cast<tInt16>().SequenceEqual(Frame.Shadow.Deep.Cast<tInt16>()),
					"Smoothing changed original-voxel shadows: " + Context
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
				
				Check(Pixels.SequenceEqual(Frame.Pixels), "GPU smoothing lighting differs: " + Context);
				
				var Point = Enumerable
				.Range(0, Pixels.Length)
				.Select(a => V2(a % Size.X, a / Size.X))
				.First(a => !Cpu.Color[a.X, a.Y].IsEmpty());
				
				Reads = Gpu.BufferReadBytes;
				var Pick = Gpu.ReadPixel(Point);
				Gpu.ReadPixel(Point);
				
				Check(
					Gpu.BufferReadBytes - Reads == 32 && Pick.Position == Env.To3D(Cpu, Point) && Pick.Instance == 23,
					"Smoothing picking must read exactly one cached mouse-pixel record."
				);
			}
		}

		Console.WriteLine(
			$"GPU smoothing compute: {Gpu.Statistics.SmoothingBuilds} builds, {Gpu.Statistics.SmoothingDispatches} dispatches, {Gpu.BufferCopyBytes} copied bytes, {Gpu.Statistics.MetadataReadBytes} metadata read bytes."
		);
		
		Checks += SmoothingPositionChecks.Run();
		Tiled();
		TransferPolicy();
		return Checks;

		void Tiled()
		{
			using var Wide = new mGpuResidentRenderer.tRenderer();
			using var Tiles = new mGpuResidentRenderer.tRenderer(false, 128 * 1024 * 1024, 64 * 1024 * 1024, 17);
			var Data = new tColor[33, 33, 33];
			
			for (var X = 12; X <= 20; X++)
			{
				for (var Y = 12; Y <= 20; Y++)
				{
					for (var Z = 12; Z <= 20; Z++)
					{
						if (X > 16 && Y > 16 && Z > 16)
						{
							continue;
						}
						
						Data[X, Y, Z] = RGB((tNat8)(X % 5), (tNat8)(Y % 5), (tNat8)(Z % 5)).WithTransparency(X == 12);
					}
				}
			}
			
			Data[0, 0, 0] = Data[32, 32, 32] = RGB(4, 4, 4);
			CustomColors(Data).Smoothing = true;
			Env.PatternFileWatcher.SetFile(new(Path.Combine(AppContext.BaseDirectory, "Patterns4_6x9.txt")));
			Env._SetScale(2);
			Env.Dir = 3;
			Env.Angle = 2;
			Env._Update();

			foreach (var Mode in Enum.GetValues<tSmoothingMode>().Where(a => a != tSmoothingMode.Off))
			{
				CustomColors(Data).SmoothMode = Mode;
				
				foreach (var Renderer in new[] { Wide, Tiles })
				{
					var Reads = Renderer.BufferReadBytes;
					var Validations = Renderer.Statistics.ValidationReadBytes;
					var Asset = Renderer.GetAsset(Data, 0);
					Renderer.Begin(Env.Camera, Env.LightDirection, V2(137, 113), V2(151), V2());
					Renderer.Queue(Asset, 0, V3(-16), 7);
					Renderer.Render(0, tDebugRenderMode.None, false, V3(), 0, false);
				
					Check(
						Renderer.BufferReadBytes == Reads && Renderer.Statistics.ValidationReadBytes == Validations
						&& Renderer.BufferCopyBytes == 0,
						"Tiled smoothing performed an implicit readback or buffer copy."
					);
				}

				var A = Wide.ReadbackForValidation();
				var B = Tiles.ReadbackForValidation();
			
				Check(
					A.Pixels.SequenceEqual(B.Pixels)
					&& A.Canvas.Color.Cast<tColor>().SequenceEqual(B.Canvas.Color.Cast<tColor>())
					&& A.Canvas.Deep.Cast<tInt16>().SequenceEqual(B.Canvas.Deep.Cast<tInt16>())
					&& A.Canvas.Normal.Cast<(tInt8, tInt8)>().SequenceEqual(B.Canvas.Normal.Cast<(tInt8, tInt8)>()),
					"GPU smoothing produced seams across its temporary tile boundaries."
				);
			
				Check(
					Tiles.Statistics.SmoothingScratchBytes <= 16L * 19 * 19 * 10
					&& Tiles.Statistics.SmoothingDispatches > Wide.Statistics.SmoothingDispatches,
					"The forced small tiles did not bound temporary GPU memory independently of the sprite size."
				);
			}
		}

		void TransferPolicy()
		{
			using var GL = new tOpenGL();
			var Pixel = GL.NewBuffer();
			GL.Allocate(Pixel, 32);
			var Other = GL.NewBuffer();
			GL.Allocate(Other, 32);
			GL.RestrictReadbacksToPixel(Pixel);
			var Blocked = false;
			
			try
			{
				GL.Read(Other, new tInt32[6]);
			}
			catch (InvalidOperationException)
			{
				Blocked = true;
			}
			
			Check(
				Blocked && GL.BufferReadBytes == 0,
				"The production readback policy allowed a non-pixel GPU buffer read."
			);
			
			Blocked = false;
			
			try
			{
				GL.Read(Pixel, new tInt32[9]);
			}
			catch (InvalidOperationException)
			{
				Blocked = true;
			}
			
			Check(Blocked, "The production readback policy allowed more than one pixel record.");
			Blocked = false;
			Check(typeof(tOpenGL).GetMethod("Copy") == null, "The GPU API must not expose image-buffer copies.");
			GL.Read(Pixel, new tInt32[8]);
			Check(GL.BufferReadBytes == 32, "The readback policy did not permit the single mouse-pixel record.");
		}
	}
}