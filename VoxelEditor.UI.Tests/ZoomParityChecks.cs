using System;
using System.IO;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mV3;
using static mVoxelEditorWin;
using static mVoxelRenderer;
using static mVoxelZoom;

internal static class ZoomParityChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext)
	{
		var Checks = 0;
		void Check(tBool Value, tText Message) { if (!Value) { throw new Exception(Message); } Checks++; }
		var Folder = Path.Combine(Path.GetTempPath(), "VoxelScale-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);
		
		try
		{
			var Source = mVoxelSprite.Create(16);
			
			for (var X = 0; X < 15; X++)
			{
				for (var Y = 0; Y < 13; Y++)
				{
					Source[X, Y, X < 8 ? 4 : (X + Y) % 6] = X < 8 || (X + Y) % 3 == 0 ? new() { Value = 255 } : RGB((tNat8)(1 + X % 4), (tNat8)(1 + Y % 4), 2);
				}
			}
			
			mVoxelSprite.Save(Path.Combine(Folder, "scale_Fixture.vxx"), Source);
			
			foreach (var Native in new[] { false, true })
			{
				using var State = new tWindowState { Editor = mVoxelEditor.Create(V2(80), 1), UIRenderer = aContext.Renderer, ShowAssets = false };
				State.File.AssetsDirectory = Folder;
				mVoxelDocuments.Add(State, Source, null);
				if (Native) { ToggleRenderer(State); }
				State.Editor.ZoomMode = tZoomMode.Pixel;
				State.Editor.Zoom = 1;
				State.VoxelViewScale = 1;
				State.Editor.RenderEnv._SetScale(1)._Update();
				Update(State, new mEvents.tMouseScroll(1));
				Check(State.ViewZoom == 1.25f, "Pixel zoom for individual voxel assets changed.");
				State.VoxelViewScale = .03125f;
				RenderFrame(State, aContext, V2(81, 67));
				Check(State.Editor.RenderEnv.Camera.Step > 1 && State.Editor.Canvas.Size.X <= 81 * 3, "Model overview lost its bounded frame.");
				
				foreach (var Extension in new[] { ".venv", ".vgrp" })
				{
					var Scene = new mVoxelSceneEditor.tSceneState
					{
						NeedsFit = false,
						Center = V3(3, -2, 2),
						Data = new() {
							Assets = ["scale"],
							Instances = [
								new() { Position = [-7, -6, 0] },
								new() { Position = [8, 6, 1] },
								new() { Position = [-640, 0, 0] },
								new() { Position = [640, 0, 0] }
							]
						}
					};
					
					mVoxelDocuments.Add(State, mVoxelSprite.Create(1), Path.Combine(Folder, "view" + Extension), Scene);
					mVoxelSceneEditor.Reload(State);
					Scene.ShadowMode = tShadowMode.Soft;
					
					foreach (var Mode in new[] { tZoomMode.Pixel, tZoomMode.Voxel })
					{
						State.Editor.ZoomMode = Mode;
						mVoxelZoomUI.SetSceneScale(State, 1);
						
						for (var Level = 0; Level <= 35; Level++)
						{
							Check(State.ViewZoom * State.Editor.RenderEnv.PatternScale == Level + 1, "An integer enlargement was skipped.");
							Update(State, new mEvents.tMouseScroll(1));
						}
						
						Update(State, new mEvents.tMouseScroll(-35));
						
						for (var N = 1; N <= 81; N++)
						{
							Check(State.ViewZoom == 1f / N && State.Editor.RenderEnv.PatternScale == 1, "An integer reduction was skipped.");
							
							Update(State, new mEvents.tMouseScroll(-1));
						}
						
						mVoxelZoomUI.SetSceneScale(State, .42f, true);
						Check(State.ViewZoom == 1f / 3, "Fit picked a reduction that cropped the scene.");
						mVoxelZoomUI.Toggle(State);
						Check(State.ViewZoom == 1f / 3, "Switching modes changed the display scale.");
						mVoxelZoomUI.Toggle(State);

						mVoxelZoomUI.SetSceneScale(State, 1);
						RenderFrame(State, aContext, V2(161));
						var NativeRenderer = State.Editor.RenderEnv.Renderer as mGpuResidentRenderer.tRenderer;
						var SpriteBuilds = NativeRenderer?.Statistics.SpriteBuilds;
						var SoftwareSprites = State.Editor.RenderEnv.SpriteBuffer.Count;
						var Center = Scene.Center;
						
						foreach (var N in new[] { 2, 3, 5, 6, 8, 29, 81 })
						{
							var Size = V2(103, 75);
							var Renderer = State.Editor.RenderEnv.Renderer as mGpuResidentRenderer.tRenderer;
							var Frames = Renderer?.Statistics.Frames;
							var ReadBytes = Renderer?.BufferReadBytes;
							mVoxelZoomUI.SetSceneScale(State, 1f / N);
							Scene.Center = Center + V3(N % 5, N % 3, 0);
							RenderFrame(State, aContext, Size);
							
							Check(
								State.Editor.RenderEnv.Camera.Step == N && State.Editor.RenderEnv.Camera.Samples == 2
								&& State.Editor.Canvas.Size == Size * 2 && State.TextureSize == Size && State.DisplayZoom == .5f
								&& State.Editor.RenderEnv.Camera.SampleOffset(State.Editor.Canvas.Size) == Size * N,
								"The scene did not render at twice the output resolution."
							);
							
							if (Native)
							{
								Check(
									Renderer != null && ReferenceEquals(State.Editor.RenderEnv.Renderer, Renderer),
									"GPU reduction fell back: " + State.RendererError
								);
								
								Check(
									Renderer!.Statistics.Frames == Frames + 1 && Renderer.BufferReadBytes == ReadBytes,
									"Reduction did not use one resident render pass."
								);
								
								Check(Renderer.Statistics.SpriteBuilds == SpriteBuilds, "Changing scale or sample phase rebuilt GPU sprites.");
							}
							else
							{
								Check(
									State.Editor.RenderEnv.SpriteBuffer.Count == SoftwareSprites
									&& State.Editor.RenderEnv.SpriteClips.Count == 0,
									"Changing scale or sample phase rebuilt software sprites."
								);
							}

							var Presented = State.PresentationPixels;
							
							if (Native)
							{
								var Texture = (tNat32)SDL.GetNumberProperty(SDL.GetTextureProperties(State.Texture), SDL.Props.TextureOpenGLTextureNumber, 0);
								Presented = Renderer!.ReadTextureForValidation(Texture, Size);
								NativeCapture.Read(State);
							}
							
							var Canvas = State.Editor.Canvas;
							var Stride = Canvas.Size.X;
							tV2? DitheredGap = null;
							
							for (var Y = 0; Y < Size.Y; Y++)
							{
								for (var X = 0; X < Size.X; X++)
								{
									var U = X * 2;
									var V = Y * 2;
									var I = V * Stride + U;
									var A = State.Pixels[I];
									var B = State.Pixels[I + 1];
									var C = State.Pixels[I + Stride];
									var D = State.Pixels[I + Stride + 1];
									var Actual = Presented[Y * Size.X + X];
									
									for (var Shift = 0; Shift <= 24; Shift += 8)
									{
										var Mean = (((A >> Shift) & 255) + ((B >> Shift) & 255) + ((C >> Shift) & 255) + ((D >> Shift) & 255) + 2) / 4;
										Check(((Actual >> Shift) & 255) == Mean, "The output pixel differs from the mean of its four samples.");
									}
									
									Check(
										!Canvas.Color[U + 1, V].IsTransparent() && !Canvas.Color[U, V + 1].IsTransparent(),
										"A transparent material reached an odd checkerboard position."
									);
									
									if (
										Canvas.Color[U, V].IsTransparent() && Canvas.Color[U + 1, V + 1].IsTransparent()
										&& Canvas.Color[U + 1, V].IsEmpty() && Canvas.Color[U, V + 1].IsEmpty()
									)
									{
										DitheredGap ??= V2(U + 1, V);
									}
								}
							}
							
							if (N == 2)
							{
								Check(DitheredGap.HasValue, "The fixture did not cover a transparent 2x2 box.");
								
								Check(
									State.Editor.RenderEnv.GetPixel(Canvas, DitheredGap!.Value).Color.IsTransparent(),
									"Picking an empty subsample missed the transparent surface in the output pixel."
								);
							}
						}
						
						Scene.Center = Center;
					}
					
					Check(!State.History.CanUndo, "Scaling entered scene history.");
				}
			}
			
			return Checks;
		}
		finally { Directory.Delete(Folder, true); }
	}
}