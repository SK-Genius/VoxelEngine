using System;
using System.IO;
using System.Linq;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mV3;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class SchoolChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext, tText? aScreenshots)
	{
		var Checks = 0;
		var Assets = EditorTestCommands.AssetDirectory("Schule_Japan.venv");
		var FileName = Path.Combine(Assets, "Schule_Japan.venv");
		var Original = File.ReadAllBytes(FileName);

		foreach (var Native in new[] { false, true })
		{
			Console.WriteLine($"School campus SDL: {(Native ? "GPU" : "Software")}");
			
			using var State = new tWindowState
			{
				Editor = mVoxelEditor.Create(V2(720, 640), 1),
				UIRenderer = aContext.Renderer,
				ShowAssets = false,
			};
			
			State.File.AssetsDirectory = Assets;
			
			if (Native)
			{
				InitializeRenderer(State, []);
			}
			
			mVoxelDocuments.Add(
				State,
				mVoxelSprite.Create(1),
				FileName,
				new()
				{
					Data = mVoxelEnvironment.Load(FileName),
					NeedsFit = false,
					Center = V3(30 * 27, 6 * 27, 36),
					Zoom = 1,
				}
			);
			
			SetIsometricView(State);
			var Scene = State.Scene!;
			
			void Draw()
			{
				Scene.LastScan = State.Clock.ElapsedMilliseconds;
				mVoxelEditorUI.Draw(State, aContext, mUIInput.tSnapshot.Empty);
				NativeCapture.Read(State);
			}
			
			Draw();
			
			Check(
				Scene.Error.Length == 0 && Scene.Linked.Count == Scene.Data.Assets.Count,
				"School dependency failed to load: " + Scene.Error
			);
			
			Check(
				!Native
				|| State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer
				&& State.RendererError.Length == 0,
				"School campus exceeded GPU cache or fell back: " + State.RendererError
			);
			
			Check(Scene.ShadowMode == tShadowMode.Soft, "School did not inherit soft shadows.");
			mVoxelSceneEditor.ToggleFloorCut(State);

			foreach (var Height in new[] { 0, 90, 180, 270 })
			{
				mVoxelSceneEditor.SetBaseHeight(State, Height);
				Scene.Center = V3(30 * 27, 6 * 27, Height + 27);
				Draw();
				
				Check(
					Scene.BaseHeight == Height && Scene.Data.FloorHeights!.Contains(Height),
					"School floor controls lost storey height."
				);

				foreach (var Item in Scene.Data.Instances)
				{
					if (mVoxelSceneEditor.VisibleAsset(Scene, Item) is not { } Linked)
					{
						continue;
					}
					
					var Bounds = mVoxelSceneEditor.AssetBounds(Linked, mVoxelEnvironment.Orientation(Item));
					Check(Item.Position[2] + Bounds.Max.Z <= Height + 81, "School roof/upper floor survived the cut.");
				}

				Check(
					State.Editor.Canvas.Color.Cast<tColor>().Any(a => !a.IsEmpty()),
					"School floor rendered no geometry."
				);
			}

			mVoxelSceneEditor.SetBaseHeight(State, 0);

			foreach (
				var (Name, Center) in new[]
				{
					("turnhalle", V3(12 * 27, 28 * 27, 27)),
					("schwimmhalle", V3(55 * 27, 6 * 27, 0)),
					("sportplatz", V3(54 * 27, 42 * 27, 0)),
					("mensa", V3(11 * 27, 49 * 27, 27)),
				}
			)
			{
				Scene.Center = Center;
				Draw();
				var Size = State.Editor.Canvas.Size;
				
				var Hits = Enumerable
				.Range(0, Size.X * Size.Y)
				.Where(a => !State.Editor.Canvas.Color[a % Size.X, a / Size.X].IsEmpty())
				.ToArray();
				
				Check(Hits.Length > 100, "Invisible school area: " + Name);
				var Pixel = Hits[Hits.Length / 2];
				
				Check(
					mVoxelSceneEditor.Pick(State, V2(Pixel % Size.X, Pixel / Size.X)) >= 0,
					"Picking missed school area: " + Name
				);
				
				if (Native && aScreenshots != null && Name == "schwimmhalle")
				{
					Capture("schule-schwimmhalle");
				}
			}

			if (State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer Gpu)
			{
				var Uploads = Gpu.Statistics.VoxelUploadBytes;
				Draw();
				Check(Gpu.Statistics.VoxelUploadBytes == Uploads, "Warm school frame uploaded voxel sources.");
			}

			// Scene thumbnails exercise the independent cache with every source,
			// mirror flags on the running track, transparent water and custom colors.
			State.Thumbnails.UseGpu(Native);

			foreach (var Name in new[] { "Japan", "Hauptgebaeude", "Turnhalle", "Schwimmhalle", "Sportplatz", "Mensa" })
			{
				var Thumb = State.Thumbnails.GetFileForValidation(
					aContext.Renderer,
					Path.Combine(Assets, "Schule_" + Name + ".venv")
				);
				
				Check(
					Thumb.Error == null
					&& !Thumb.Empty
					&& Thumb.ReadPixelsForValidation().Distinct().Take(2).Count() == 2,
					"School thumbnail failed: " + Name + ": " + Thumb.Error
				);
			}

			Check(
				!State.History.CanUndo && State.Editor.Revision == 0,
				"School view/picking changed document history."
			);
			
			Check(File.ReadAllBytes(FileName).SequenceEqual(Original), "School validation rewrote the scene.");

			if (Native)
			{
				foreach (var Name in new[] { "Hauptgebaeude", "Japan" })
				{
					var PathName = Path.Combine(Assets, "Schule_" + Name + ".venv");
					
					mVoxelDocuments.Add(
						State,
						mVoxelSprite.Create(1),
						PathName,
						new()
						{
							Data = mVoxelEnvironment.Load(PathName),
							NeedsFit = false,
							Center = V3(30 * 27, 6 * 27, 36),
							Zoom = 1,
						}
					);
					
					Scene = State.Scene!;
					Draw();
					
					Check(
						State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer
						&& State.RendererError.Length == 0
						&& Scene.Error.Length == 0,
						"Switching large school documents pinned the previous GPU source set."
					);
				}
			}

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