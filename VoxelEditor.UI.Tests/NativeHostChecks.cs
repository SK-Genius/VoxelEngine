using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mV3;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class NativeHostChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext, tText? aScreenshots, tBool aBenchmark = false)
	{
		var Checks = 0;
		var Scratch = Path.Combine(Path.GetTempPath(), "VoxelResident-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Scratch);

		try
		{
			var Data = mVoxelSprite.Create(32);
			
			for (var X = 10; X < 17; X += 1)
			{
				for (var Y = 10; Y < 17; Y += 1)
				{
					for (var Z = 0; Z < 7; Z += 1)
					{
						Data[X, Y, Z] = RGB(1, 3, 2);
					}
				}
			}
			
			CustomColors(Data).Smoothing = true;
			mVoxelSprite.Save(Path.Combine(Scratch, "native_Cube[test].vxx"), Data);
			
			using var State = new tWindowState
			{
				ShowView = true,
				ShowLighting = true,
				ShowDebug = true,
				ShowObjects = true,
				ShowColorDefaults = true,
				Editor = mVoxelEditor.Create(V2(976, 768), 1, false),
				UIRenderer = aContext.Renderer,
			};
			
			State.File.AssetsDirectory = Scratch;
			State.Editor.MousePos = V2(-1);
			SetIsometricView(State);
			// No NativeCapture here: this is the actual production path, including
			// direct shared-texture presentation, with zero validation readbacks.
			void Draw() => mVoxelEditorUI.Draw(State, aContext, mUIInput.tSnapshot.Empty);
			ToggleRenderer(State);
			Draw();
			var Gpu = State.Editor.RenderEnv.Renderer as mGpuResidentRenderer.tRenderer;
			Check(Gpu != null, "Native presentation unavailable: " + State.RendererError);
			
			Check(
				Gpu!.Statistics.MetadataReadBytes == 0
				&& Gpu.BufferReadBytes == Gpu.Statistics.PickReadBytes
				&& Gpu.BufferCopyBytes == 0,
				"The production renderer copied buffers or read GPU data beyond its mouse pixel."
			);
			
			Check(
				State.GpuSurface
				&& State.Pixels.Length == 0
				&& State.Editor.Canvas.Color.Length == 0
				&& State.Editor.Canvas.Deep.Length == 0
				&& State.Editor.Shadow.Deep.Length == 0,
				"The GPU editor retained CPU frame images."
			);
			
			var Source = State.Editor.TargetBlock;
			var Upload = Gpu!.Statistics.VoxelUploadBytes;
			
			for (var I = 0; I < 4; I += 1)
			{
				Draw();
			}
			
			Check(
				Gpu.Statistics.VoxelUploadBytes == Upload && ReferenceEquals(Source, State.Editor.TargetBlock),
				"An unchanged voxel source was uploaded each frame."
			);

			var OutlineBuilds = Gpu.Statistics.SpriteBuilds;
			State.Settings.DepthOutlines = false;
			Draw();
			State.Settings.DepthOutlines = true;
			Draw();
			
			Check(
				State.Editor.RenderEnv.DepthOutlineThreshold > 0 && Gpu.Statistics.SpriteBuilds == OutlineBuilds
				&& Gpu.Statistics.VoxelUploadBytes == Upload && Gpu.Statistics.ValidationReadBytes == 0
				&& Gpu.BufferReadBytes == Gpu.Statistics.PickReadBytes && Gpu.BufferCopyBytes == 0,
				"Depth outlines must use GPU shading without rebuilding sprites, uploading images or reading back frames."
			);

			var OutlineZoom = (State.Editor.ZoomMode, State.Editor.Zoom, State.VoxelViewScale, State.Editor.RenderEnv.PatternScale);
			State.Editor.ZoomMode = mVoxelZoom.tZoomMode.Voxel;
			State.Editor.Zoom = 1;
			State.VoxelViewScale = 1;
			State.Editor.RenderEnv._SetScale(36)._Update();
			Draw();
			OutlineBuilds = Gpu.Statistics.SpriteBuilds;
			State.Settings.DepthOutlines = false;
			Draw();
			State.Settings.DepthOutlines = true;
			Draw();
			
			Check(
				State.Editor.RenderEnv.DepthOutlineRadius256 == 2048 && Gpu.Statistics.SpriteBuilds == OutlineBuilds
				&& Gpu.Statistics.VoxelUploadBytes == Upload && Gpu.Statistics.ValidationReadBytes == 0
				&& Gpu.BufferReadBytes == Gpu.Statistics.PickReadBytes && Gpu.BufferCopyBytes == 0
				&& State.Pixels.Length == 0 && State.Editor.Canvas.Deep.Length == 0,
				"Thick high-zoom outlines must stay on the GPU without rebuilding sprites, copying buffers or reading frame data."
			);
			
			(State.Editor.ZoomMode, State.Editor.Zoom, State.VoxelViewScale, var OutlineScale) = OutlineZoom;
			State.Editor.RenderEnv._SetScale(OutlineScale)._Update();
			
			mVoxelDocuments.Add(
				State,
				mVoxelSprite.Create(1),
				null,
				new()
				{
					NeedsFit = false,
					Center = V3(54, 54, 4),
					Zoom = .5f,
					Data = new()
					{
						Assets = ["native"],
						Instances = Enumerable
						.Range(0, 256)
						.Select(
							a => new mVoxelEnvironment.tInstance
							{
								AssetIndex = 0,
								Position = [a % 4 * 27, a / 4 % 4 * 27, 0],
							}
						)
						.ToList(),
					},
				}
			);

			var SceneSmoothingBefore = Gpu.Statistics.SmoothingBuilds;
			Draw();
			
			Check(
				Gpu.Statistics.SmoothingBuilds > SceneSmoothingBefore && !State.Editor.ShowSmoothing && State.HeldScaling == null,
				"The native scene must smooth enabled items without Space or validation readbacks."
			);
			
			var Light = State.Editor.RenderEnv.LightDirection;
			State.Editor.RenderEnv._SetLightDirection(V3(-8, 3, -9));
			State.Scene!.LastScan = State.Clock.ElapsedMilliseconds;
			var Contexts = Gpu.ContextActivations;
			var ShadowBuilds = Gpu.Statistics.ShadowBuilds;
			RenderFrame(State, aContext, State.ViewportSize);
			Check(Gpu.Statistics.ShadowBuilds > ShadowBuilds && Gpu.ContextActivations - Contexts == 1, "Scene shadow creation and composition must share one renderer activation.");
			State.Editor.RenderEnv._SetLightDirection(Light);
			var Direction = State.Editor.RenderEnv.Dir;
			State.Editor.RenderEnv.Dir = (Direction + 1) % 36;
			var SpriteBuilds = Gpu.Statistics.SpriteBuilds;
			Contexts = Gpu.ContextActivations;
			RenderFrame(State, aContext, State.ViewportSize);
			Check(Gpu.Statistics.SpriteBuilds > SpriteBuilds && Gpu.ContextActivations - Contexts == 1, "Pattern upload, sprite creation and composition must share one renderer activation.");
			State.Editor.RenderEnv.Dir = Direction;
			Draw();
			var Builds = Gpu.Statistics.SpriteBuilds;
			var SceneSmoothing = Gpu.Statistics.SmoothingBuilds;
			var Shadows = Gpu.Statistics.ShadowBuilds;
			Upload = Gpu.Statistics.VoxelUploadBytes;
			var Batches = Gpu.Statistics.BatchDispatches;
			Draw();
			
			Check(
				Gpu.Statistics.BatchDispatches - Batches == 3,
				"256 scene instances were not submitted as three batches."
			);
			
			Check(
				Gpu.Statistics.SpriteBuilds == Builds && Gpu.Statistics.SmoothingBuilds == SceneSmoothing
				&& Gpu.Statistics.ShadowBuilds == Shadows
				&& Gpu.Statistics.VoxelUploadBytes == Upload,
				"A static scene rebuilt or uploaded cached GPU data."
			);
			
			Check(
				State.Scene!.Linked.Values.All(a => a.Blocks.Count == 0 && a.RenderBlocks.Count == 0)
				&& State.Editor.Canvas.Color.Length == 0
				&& State.Editor.Shadow.Deep.Length == 0
				&& State.Pixels.Length == 0,
				"The native scene created CPU raster/cropped voxel copies."
			);
			
			mVoxelSceneEditor.Select(State, 0);
			mVoxelSceneEditor.ToggleSelection(State, 1);
			Draw();
			
			Check(
				Gpu.BufferReadBytes == Gpu.Statistics.PickReadBytes
				&& Gpu.BufferCopyBytes == 0 && Gpu.Statistics.MetadataReadBytes == 0
				&& Gpu.Statistics.ValidationReadBytes == 0 && State.Pixels.Length == 0,
				"Multi-selection outlines must stay on the GPU without copying buffers or reading back bounds/images."
			);
			
			State.Scene.Data.Instances[0].Position[0] += 27;
			Draw();
			
			Check(
				Gpu.Statistics.VoxelUploadBytes == Upload
				&& Gpu.Statistics.SpriteBuilds == Builds
				&& Gpu.Statistics.ShadowBuilds == Shadows,
				"Moving an instance regenerated its atlas entries."
			);
			
			var SceneDocument = State.ActiveDocument;
			var Smoothed = mVoxelSprite.Create(16);
			
			for (var X = 2; X <= 6; X++)
			{
				for (var Y = 2; Y <= 6; Y++)
				{
					for (var Z = 2; Z <= 6; Z++)
					{
						Smoothed[X, Y, Z] = RGB(1, 3, 2);
					}
				}
			}
			
			CustomColors(Smoothed).Smoothing = true;
			mVoxelDocuments.Add(State, Smoothed, null);
			Draw();
			var SmoothingBefore = Gpu.Statistics.SmoothingBuilds;
			var OriginalUpload = Gpu.Statistics.VoxelUploadBytes;
			var SpaceDown = new SDL.Event { Type = (tNat32)SDL.EventType.KeyDown };
			SpaceDown.Key.Key = SDL.Keycode.Space;
			State.Events.Enqueue(SpaceDown);
			Draw();
			
			Check(
				Gpu.Statistics.SmoothingBuilds > SmoothingBefore
				&& Gpu.Statistics.SmoothingDispatches >= 6
				&& Gpu.Statistics.VoxelUploadBytes == OriginalUpload
				&& ReferenceEquals(State.Editor.TargetBlock, Smoothed),
				"A smoothed asset did not use GPU compute from its original source."
			);
			
			Check(
				State.GpuSurface
				&& State.Pixels.Length == 0
				&& State.Editor.Canvas.Color.Length == 0
				&& State.Editor.Canvas.Normal.Length == 0
				&& State.Editor.RenderEnv.SpriteBuffer.Count == 0
				&& State.Editor.RenderEnv.SpriteClips.Count == 0,
				"GPU smoothing created CPU images or software sprite caches."
			);
			
			Check(
				Gpu.BufferReadBytes == Gpu.Statistics.PickReadBytes
				&& Gpu.BufferCopyBytes == 0
				&& Gpu.Statistics.MetadataReadBytes == 0
				&& Gpu.Statistics.ValidationReadBytes == 0,
				"GPU smoothing copied buffers or read back data beyond the mouse pixel."
			);
			
			var SmoothBuilds = Gpu.Statistics.SmoothingBuilds;
			var SmoothUpload = Gpu.Statistics.VoxelUploadBytes;
			Draw();
			
			Check(
				Gpu.Statistics.SmoothingBuilds == SmoothBuilds && Gpu.Statistics.VoxelUploadBytes == SmoothUpload,
				"A warm smoothed asset rebuilt or uploaded its source."
			);
			
			var SpaceUp = new SDL.Event { Type = (tNat32)SDL.EventType.KeyUp };
			SpaceUp.Key.Key = SDL.Keycode.Space;
			State.Events.Enqueue(SpaceUp);
			Draw();
			State.Events.Enqueue(SpaceDown);
			Draw();
			
			Check(
				Gpu.Statistics.SmoothingBuilds == SmoothBuilds && Gpu.Statistics.VoxelUploadBytes == SmoothUpload
				&& Gpu.BufferReadBytes == Gpu.Statistics.PickReadBytes
				&& Gpu.Statistics.ValidationReadBytes == 0 && Gpu.BufferCopyBytes == 0,
				"Repeated Space previews must reuse GPU sprites and original voxels without extra readbacks or copies."
			);
			
			mVoxelDocuments.Activate(State, SceneDocument);
			Draw();
			var Before = Gpu.Statistics.PickReadBytes;
			Gpu.ReadPixel(State.Editor.Canvas.Size / 2);
			
			Check(
				Gpu.Statistics.PickReadBytes - Before == 32 && Gpu.Statistics.ValidationReadBytes == 0,
				"Picking or presentation read back a complete frame."
			);
			
			Check(
				State.Thumbnails.Statistics is { ValidationReadBytes: 0 },
				"Initial thumbnails were not generated on the GPU."
			);

			if (aBenchmark)
			{
				SDL.SetWindowSize(aContext.Window, 1600, 1000);
				State.File.AssetsDirectory = EditorTestCommands.AssetDirectory("Wohnhaus.venv");
				State.Dock.LastScan = -1000;
				
				mVoxelDocuments.Add(
					State,
					mVoxelSprite.Create(1),
					null,
					new() { Data = mVoxelEnvironment.Load(Path.Combine(State.File.AssetsDirectory, "Wohnhaus.venv")) }
				);
				
				Draw();
				var Times = new tReal64[40];
				var Cpu = new tReal64[40];
				var Point = State.Editor.Canvas.Size / 2;
				
				for (var I = -12; I < 40; I += 1)
				{
					var Start = Stopwatch.GetTimestamp();
					Draw();
					var End = Stopwatch.GetTimestamp();
					Gpu.ReadPixel(Point);
					var Complete = Stopwatch.GetTimestamp();
					
					if (I >= 0)
					{
						Cpu[I] = (End - Start) * 1000.0 / Stopwatch.Frequency;
						Times[I] = (Complete - Start) * 1000.0 / Stopwatch.Frequency;
					}
				}
				
				Array.Sort(Times);
				Array.Sort(Cpu);
				
				Console.WriteLine(
					$"Native editor: {State.Scene!.Data.Instances.Count} instances; GPU {State.Editor.Canvas.Size}; median incl. UI/presentation/pick {Times[20]:F3} ms, p95 {Times[38]:F3}; without final pick {Cpu[20]:F3} ms."
				);
				
				Console.WriteLine(
					$"Transfers: voxels {Gpu.Statistics.VoxelUploadBytes}, commands {Gpu.Statistics.CommandUploadBytes}, pixel reads {Gpu.Statistics.PickReadBytes}, metadata reads {Gpu.Statistics.MetadataReadBytes}, full readbacks {Gpu.Statistics.ValidationReadBytes} bytes."
				);

				if (aScreenshots != null)
				{
					Directory.CreateDirectory(aScreenshots);
					var Surface = SDL.RenderReadPixels(aContext.Renderer, null);

					try
					{
						if (
							Surface == IntPtr.Zero
							|| !SDL.SaveBMP(Surface, Path.Combine(aScreenshots, "native-environment.bmp"))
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

				Check(
					Gpu.Statistics.ValidationReadBytes == 0
					&& State.Editor.Canvas.Color.Length == 0
					&& State.Pixels.Length == 0,
					"The measured native scene used a CPU presentation buffer."
				);
				
				var NativeSize = State.Editor.Canvas.Size;
				ToggleRenderer(State);
				var Software = new tReal64[12];
				
				for (var I = -4; I < Software.Length; I += 1)
				{
					var Start = Stopwatch.GetTimestamp();
					Draw();
					
					if (I >= 0)
					{
						Software[I] = Stopwatch.GetElapsedTime(Start).TotalMilliseconds;
					}
				}
				
				Array.Sort(Software);
				Check(State.Editor.Canvas.Size == NativeSize, "CPU/GPU benchmark frame sizes differ.");
				
				Console.WriteLine(
					$"Software editor, same scene/viewport/frame: median {Software[Software.Length / 2]:F3} ms; native speedup {Software[Software.Length / 2] / Times[20]:F1}x."
				);
			}
		}
		finally
		{
			Directory.Delete(Scratch, true);
		}

		return Checks;
		
		void Check(tBool aValue, tText aMessage)
		{
			if (!aValue)
			{
				throw new Exception(aMessage);
			}
			
			Checks += 1;
		}
	}
}