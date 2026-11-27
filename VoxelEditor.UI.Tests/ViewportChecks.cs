using System;
using System.IO;
using System.Linq;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mV3;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class ViewportChecks
{
	internal static unsafe tInt32 Run(mUIContext.tUIContext aContext, tText? aScreenshots)
	{
		var Checks = 0;
		
		Check(
			!SpriteProjection(V2(83, 67), V2(2), V3(), 9).Visible,
			"An overview queued an empty sprite between its sample points."
		);
		
		// Compare coarse frames against independently rendered full-resolution
		// samples, including source phase, transparency, world positions and shade.
		// This is a renderer fixture, so use the occupied bounds as the block size.
		// Native rendering crops empty margins while CreateBlock keeps them.
		var Source = new tColor[27, 27, 27];
		
		for (var Y = 0; Y < 27; Y++)
		{
			for (var X = 0; X < 27; X++)
			{
				Source[X, Y, 0] = new() { Value = 126 };
			}
		}
		
		for (var Z = 1; Z < 27; Z++)
		{
			Source[0, 0, Z] = new() { Value = 127 };
			Source[26, 26, Z] = new() { Value = 127 };
		}
		
		for (var Y = 3; Y < 24; Y++)
		{
			for (var X = 3; X < 24; X++)
			{
				Source[X, Y, 9] = new() { Value = 255 };
			}
		}
		
		CustomColors(Source).First = RGB(4, 2, 1);
		CustomColors(Source).Second = RGB(1, 3, 4);
		var Env = CreateEnv();
		mVoxelView.Apply(ref Env);
		Env._SetScale(1)._Update();

		using (var Gpu = new mGpuResidentRenderer.tRenderer(true))
		{
			foreach (var Step in new[] { 3, 9 })
			{
				foreach (var Orientation in Enumerable.Range(0, 16))
				{
					var Size = V2(83, 67);
					var Origin = V3(Orientation % 5 - 2, Orientation % 7 - 3, -9);
					var Physical = mVoxelEnvironment.Transform(Source, Orientation);
					var Block = CreateBlock(Physical);
					var Commands = new[] { (Origin + V3(13), Block) };
					var ShadowLayout = GetShadowLayout(Origin, Origin + V3(27), Env.LightDirection, V3());
					var ReferenceShadow = CreateShadow(ShadowLayout.Size, ShadowLayout.Offset, tShadowMode.Soft);
					ReferenceShadow.Origin = ShadowLayout.Origin;
					Env.Camera.PixelStep = 1;
					var Reference = CreateSprite(Size * Step);
					Env._DrawScene(Reference, ReferenceShadow, Commands);
					var Expected = Enumerable.Repeat(-1, Reference.Size.X * Reference.Size.Y).ToArray();
					
					fixed (tInt32* P = Expected)
					{
						Env._RenderToBuffer(
							Reference,
							ReferenceShadow,
							(IntPtr)P,
							Reference.Size,
							tDebugRenderMode.None
						);
					}
					
					Env.Camera.PixelStep = Step;
					var Canvas = CreateSprite(Size);
					var Shadow = CreateShadow(ShadowLayout.Size, ShadowLayout.Offset, tShadowMode.Soft);
					Shadow.Origin = ShadowLayout.Origin;
					Env._DrawScene(Canvas, Shadow, Commands);
					var Pixels = Enumerable.Repeat(-1, Size.X * Size.Y).ToArray();
					
					fixed (tInt32* P = Pixels)
					{
						Env._RenderToBuffer(Canvas, Shadow, (IntPtr)P, Size, tDebugRenderMode.None);
					}
					
					Env.ParallelSoftware = false;
					var Serial = CreateSprite(Size);
					var SerialShadow = CreateShadow(ShadowLayout.Size, ShadowLayout.Offset, tShadowMode.Soft);
					SerialShadow.Origin = ShadowLayout.Origin;
					Env._DrawScene(Serial, SerialShadow, Commands);
					Env.ParallelSoftware = true;
					
					Check(
						Serial.Color.Cast<tColor>().SequenceEqual(Canvas.Color.Cast<tColor>())
						&& Serial.Deep.Cast<tInt16>().SequenceEqual(Canvas.Deep.Cast<tInt16>())
						&& Serial.Normal.Cast<(tInt8, tInt8)>().SequenceEqual(Canvas.Normal.Cast<(tInt8, tInt8)>())
						&& Serial.PosBits.Cast<tNat8>().SequenceEqual(Canvas.PosBits.Cast<tNat8>())
						&& SerialShadow.Deep.Cast<tInt16>().SequenceEqual(Shadow.Deep.Cast<tInt16>()),
						"Serial overview differs from tiled composition."
					);
					
					Gpu.Begin(
						Env.Camera,
						Env.LightDirection,
						Size,
						ShadowLayout.Size,
						ShadowLayout.Offset,
						ShadowLayout.Origin,
						tShadowMode.Soft
					);
					
					Gpu.Queue(Gpu.GetAsset(Source, 0), Orientation, Origin, 17);
					Gpu.Render(0, tDebugRenderMode.None, false, V3(), 0, false);
					Gpu.BeginAssetLoad();
					Gpu.GetAsset(Source, 0);
					var Native = Gpu.ReadbackForValidation();

					for (var Y = 0; Y < Size.Y; Y++)
					{
						for (var X = 0; X < Size.X; X++)
						{
							var RX = X * Step;
							var RY = Y * Step;
							var Index = Y * Size.X + X;
							
							Check(
								Canvas.Color[X, Y] == Reference.Color[RX, RY]
								&& Canvas.Deep[X, Y] == Reference.Deep[RX, RY]
								&& Canvas.Normal[X, Y] == Reference.Normal[RX, RY]
								&& Canvas.PosBits[X, Y] == Reference.PosBits[RX, RY],
								$"Software sample mismatch: step={Step}, orientation={Orientation}, pixel={X},{Y}."
							);
							
							Check(
								Pixels[Index] == Expected[RY * Reference.Size.X + RX]
								&& Native.Pixels[Index] == Pixels[Index],
								$"Coarse shade differs from reference: step={Step}, orientation={Orientation}, pixel={X},{Y}, reference={Expected[RY * Reference.Size.X + RX]:X8}, software={Pixels[Index]:X8}, GPU={Native.Pixels[Index]:X8}."
							);
							
							Check(
								Native.Canvas.Color[X, Y] == Canvas.Color[X, Y]
								&& Native.Canvas.Deep[X, Y] == Canvas.Deep[X, Y]
								&& Native.Canvas.Normal[X, Y] == Canvas.Normal[X, Y]
								&& Native.Canvas.PosBits[X, Y] == Canvas.PosBits[X, Y],
								"GPU sampling metadata differs from software."
							);

							if (!Canvas.Color[X, Y].IsEmpty())
							{
								var Camera = Env.Camera;
								Camera.PixelStep = 1;
								var RefPos = Env.HotReload.DLL.To3D(Camera, Reference, V2(RX, RY));
								
								Check(
									Env.To3D(Canvas, V2(X, Y)) == RefPos && Gpu.ReadPixel(V2(X, Y)).Position == RefPos,
									"Overview picking moved the source voxel."
								);
							}
						}
					}
				}
			}
		}

		var Assets = EditorTestCommands.AssetDirectory("Wohnhaus.venv");

		foreach (var Native in new[] { false, true })
		{
			foreach (var Voxel in new[] { false, true })
			{
				using var State = new tWindowState
				{
					Editor = mVoxelEditor.Create(V2(720, 640), 1),
					UIRenderer = aContext.Renderer,
					ShowAssets = false,
					ShowView = true,
				};
				
				State.File.AssetsDirectory = Assets;
				
				if (Native)
				{
					InitializeRenderer(State, []);
				}
				
				var SceneFile = Path.Combine(Assets, "Schule_Sportplatz.venv");
				
				mVoxelDocuments.Add(
					State,
					mVoxelSprite.Create(1),
					SceneFile,
					new() { Data = mVoxelEnvironment.Load(SceneFile) }
				);
				
				if (Voxel)
				{
					mVoxelZoomUI.Toggle(State);
				}
				
				void Draw()
				{
					State.Scene!.LastScan = State.Clock.ElapsedMilliseconds;
					mVoxelEditorUI.Draw(State, aContext, mUIInput.tSnapshot.Empty);
					NativeCapture.Read(State);
				}
				
				Draw();
				var Scene = State.Scene!;
				
				if (Native && Voxel && aScreenshots != null)
				{
					Capture("sport-viewport-overview");
				}
				
				var Bounds = mVoxelSceneEditor.Bounds(Scene);
				var Extent = GetSpriteSize(Bounds.Max - Bounds.Min + V3(1), State.Editor.RenderEnv.Camera.M);
				
				var InitialSpan =
				State.Editor.RenderEnv.Camera.SampleOffset(State.Editor.Canvas.Size) / State.Editor.RenderEnv.PatternScale;
				
				Check(
					InitialSpan.X * State.Editor.RenderEnv.PatternScale >= Extent.X
					&& InitialSpan.Y * State.Editor.RenderEnv.PatternScale >= Extent.Y,
					"Fitting the sport scene cropped the world at a fixed canvas limit."
				);
				
				Check(
					State.Editor.RenderEnv.Camera.Step > 1,
					"The distant sport scene allocated a full virtual frame."
				);
				
				var StartVisible = -1;
				var EndVisible = -1;

				foreach (var Scale in new[] { Scene.Zoom, .5f, 1f, 2f, 4f, 8f, 12f })
				{
					if (Scale != Scene.Zoom * State.Editor.RenderEnv.PatternScale)
					{
						mVoxelZoomUI.SetSceneScale(State, Scale);
						Draw();
					}
					
					var Frame = State.Editor.Canvas.Size;
					var Viewport = State.ViewportSize;
					var Rect = aContext.State.ElementRectsPrev[new("viewport")];
					
					Check(
						Rect.Size.X == Viewport.X && Rect.Size.Y == Viewport.Y,
						"Zoom resized the viewport clipping rectangle."
					);
					
					Check(
						Frame.X <= Viewport.X * 3 + 1 && Frame.Y <= Viewport.Y * 3 + 1,
						"Zoom rendered an oversized intermediate surface."
					);
					
					Check(
						Frame.X * State.DisplayZoom >= Viewport.X && Frame.Y * State.DisplayZoom >= Viewport.Y,
						"Zoom left a hidden/cropped world region around the viewport."
					);

					if (State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer Active)
					{
						Check(
							State.RendererError.Length == 0,
							"Sport scene overflowed the GPU atlas: " + State.RendererError
						);
						
						if (StartVisible < 0)
						{
							StartVisible = Active.Statistics.VisibleInstances;
						}
						
						EndVisible = Active.Statistics.VisibleInstances;
						
						if (StartVisible == EndVisible || Scale == 12f)
						{
							Console.WriteLine(
								$"Sport {(Voxel ? "voxel" : "pixel")} zoom {State.ViewZoom * State.Editor.RenderEnv.PatternScale:F2}: {Frame}, step {State.Editor.RenderEnv.Camera.Step}, {EndVisible} visible instances, {Active.Statistics.FrameSpritePixels * 16 / 1048576d:F2} MiB active sprites."
							);
						}
					}
				}

				var FinalSpan =
				State.Editor.RenderEnv.Camera.SampleOffset(State.Editor.Canvas.Size) / State.Editor.RenderEnv.PatternScale;
				
				Check(
					FinalSpan.X * 8 < InitialSpan.X && FinalSpan.Y * 8 < InitialSpan.Y,
					"Zoom kept rendering the same world extent."
				);
				
				Check(
					!Native
					|| State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer
					&& EndVisible < StartVisible / 4,
					"Zoom kept offscreen objects in the GPU sprite working set."
				);
				
				if (Native && Voxel && aScreenshots != null)
				{
					Capture("sport-viewport-close");
				}
				
				// Wheel events must keep their world anchor across resolution changes.
				State.ControlDown = true;
				Scene.NeedsFit = true;
				Draw();
				var MouseX = cSidebarWidth + State.ViewportSize.X / 2f;
				var MouseY = cTabHeight + State.ViewportSize.Y / 2f;

				for (var Turn = 0; Turn < 8; Turn++)
				{
					SDL.RenderCoordinatesToWindow(aContext.Renderer, MouseX, MouseY, out var WX, out var WY);
					var Motion = new SDL.Event { Type = (tNat32)SDL.EventType.MouseMotion };
					Motion.Motion.X = WX;
					Motion.Motion.Y = WY;
					State.Events.Enqueue(Motion);
					Draw();
					var Before = State.Editor.RenderEnv.To3D(State.Editor.Canvas, State.Editor.MousePos) + Scene.Center;
					var Wheel = new SDL.Event { Type = (tNat32)SDL.EventType.MouseWheel };
					Wheel.Wheel.MouseX = WX;
					Wheel.Wheel.MouseY = WY;
					Wheel.Wheel.Y = 1;
					State.Events.Enqueue(Wheel);
					Draw();
					var After = State.Editor.RenderEnv.To3D(State.Editor.Canvas, State.Editor.MousePos) + Scene.Center;
					
					Check(
						(After - Before).Abs().Max() <= 1,
						$"Wheel zoom moved its anchor: native={Native}, voxel={Voxel}, turn={Turn}, before={Before}, after={After}, step={State.Editor.RenderEnv.Camera.Step}, center={Scene.Center}, pixel={State.Editor.MousePos}."
					);
				}

				Check(!State.History.CanUndo && State.Editor.Revision == 0, "Changing the viewport edited the scene.");
				State.ControlDown = false;

				void Capture(tText aName)
				{
					Directory.CreateDirectory(aScreenshots!);
					SDL.GetCurrentRenderOutputSize(aContext.Renderer, out var W, out var H);
					
					var Target = SDL.CreateTexture(
						aContext.Renderer,
						SDL.PixelFormat.ARGB8888,
						SDL.TextureAccess.Target,
						W,
						H
					);

					try
					{
						SDL.SetRenderTarget(aContext.Renderer, Target);
						SDL.SetRenderScale(aContext.Renderer, aContext.Scale, aContext.Scale);
						Draw();
						var Surface = SDL.RenderReadPixels(aContext.Renderer, null);

						try
						{
							if (
								Surface == IntPtr.Zero
								|| !SDL.SaveBMP(Surface, Path.Combine(aScreenshots!, aName + ".bmp"))
							)
							{
								throw new Exception(SDL.GetError());
							}
						}
						finally
						{
							if (Surface != IntPtr.Zero)
							{
								SDL.DestroySurface(Surface);
							}
						}
					}
					finally
					{
						SDL.SetRenderTarget(aContext.Renderer, IntPtr.Zero);
						SDL.DestroyTexture(Target);
					}
				}
			}
		}

		return Checks;
		
		void Check(tBool aCondition, tText aMessage)
		{
			if (!aCondition)
			{
				throw new Exception(aMessage);
			}
			
			Checks++;
		}
	}
}