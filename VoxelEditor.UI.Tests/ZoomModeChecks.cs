using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mV3;
using static mVoxelEditorWin;
using static mVoxelRenderer;
using static mVoxelZoom;

internal static class ZoomModeChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext, tText? aScreenshots = null)
	{
		var Checks = 0;
		var Scratch = Path.Combine(Path.GetTempPath(), "VoxelZoom-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Scratch);

		try
		{
			var Data = mVoxelSprite.Create(8);
			
			for (var Z = 1; Z < 8; Z += 1)
			{
				for (var Y = 2; Y < 7; Y += 1)
				{
					for (var X = 1; X < 8; X += 1)
					{
						if ((X + Y + Z) % 5 != 0)
						{
							Data[X, Y, Z] = RGB((tNat8)(X % 4 + 1), (tNat8)(Y % 4 + 1), (tNat8)(Z % 4 + 1));
						}
					}
				}
			}
			
			mVoxelSprite.Save(Path.Combine(Scratch, "zoom_Fixture.vxx"), Data);

			foreach (var Native in new[] { false, true })
			{
				using var State = new tWindowState
				{
					ShowView = true,
					ShowLighting = true,
					ShowDebug = true,
					ShowObjects = true,
					ShowColorDefaults = true,
					Editor = mVoxelEditor.Create(V2(720, 640), 1),
					UIRenderer = aContext.Renderer,
				};
				
				State.File.AssetsDirectory = Scratch;
				mVoxelDocuments.Add(State, Data, null);
				State.Editor.MousePos = V2(-1);
				State.Editor.RenderEnv._SetScale(1)._Update();
				State.Editor.Zoom = 2;
				
				if (Native)
				{
					ToggleRenderer(State);
					
					Check(
						State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer,
						"Native zoom renderer unavailable: " + State.RendererError
					);
				}
				
				void Draw(mUIInput.tSnapshot? aInput = null)
				{
					mVoxelEditorUI.Draw(State, aContext, aInput ?? mUIInput.tSnapshot.Empty);
					NativeCapture.Read(State);
				}
				
				void Click(tText aId)
				{
					if (EditorTestCommands.TryInvoke(State, aContext, aId, () => Draw())) { return; }
					aContext.QueueUIAutomationRequest(new(new(aId), mUIAutomationShared.tAction.Invoke, null));
					Draw();
					Draw();
				}
				
				void Space(tBool aDown, tBool aRepeat = false)
				{
					var E = new SDL.Event { Type = (tNat32)(aDown ? SDL.EventType.KeyDown : SDL.EventType.KeyUp) };
					E.Key.Key = SDL.Keycode.Space;
					E.Key.Repeat = aRepeat;
					State.Events.Enqueue(E);
					
					Draw(
						mUIInput.tSnapshot.Empty with
						{
							KeysDown = aDown ? ImmutableHashSet.Create(SDL.Keycode.Space) : [],
							KeysPressed = aDown ? ImmutableHashSet.Create(SDL.Keycode.Space) : [],
							KeysReleased = aDown ? [] : ImmutableHashSet.Create(SDL.Keycode.Space),
						}
					);
				}
				
				void CheckSpaceScaling()
				{
					aContext.QueueUIAutomationRequest(new(new("file-save"), mUIAutomationShared.tAction.Focus, null));
					Draw();
					var Mode = State.Editor.ZoomMode;
					var Pattern = State.Editor.RenderEnv.PatternScale;
					var Pixel = State.Editor.Zoom;
					var View = State.VoxelViewScale;
					var SceneZoom = State.Scene?.Zoom;
					var Size = State.Editor.Canvas.Size;
					var Frame = State.Pixels.ToArray();
					var Revision = State.Editor.Revision;
					
					for (var I = 0; I < 3; I++)
					{
						Space(true);
						Space(true, true);
						
						Check(
							State.Editor.ShowSmoothing == (State.Scene == null) && State.HeldScaling.HasValue == (State.Scene == null),
							"Held Space must activate the temporary smoothing preview only in the voxel editor."
						);
						
						if (State.Scene == null)
						{
							mVoxelZoomUI.StepScene(State, 1);
						}
						else
						{
							Check(Frame.SequenceEqual(State.Pixels), "Space must not change the scene frame or zoom mode.");
						}
						
						Draw();
						Space(false);
						
						for (var F = 0; F < 3; F++)
						{
							Draw();
							
							Check(
								State.Editor.ZoomMode == Mode && State.Editor.RenderEnv.PatternScale == Pattern
								&& State.Editor.Zoom == Pixel && State.VoxelViewScale == View && State.Scene?.Zoom == SceneZoom
								&& State.Editor.Canvas.Size == Size && Frame.SequenceEqual(State.Pixels)
								&& !State.Editor.ShowSmoothing && State.Editor.Revision == Revision,
								$"Space release must restore and retain the exact prior scaling/image: native={Native}, scene={State.Scene != null}, mode={Mode}, cycle={I}, frame={F}."
							);
						}
					}
				}
				
				Draw();
				var Revision = State.Editor.Revision;
				var Original = State.Editor.TargetBlock;
				var PixelSize = State.Editor.Canvas.Size;
				var PixelFrame = State.Pixels.ToArray();
				Check(State.Editor.ZoomMode == tZoomMode.Pixel, "Existing pixel zoom must remain the default.");
				CheckSpaceScaling();
				
				if (Native && aScreenshots != null)
				{
					Capture("zoom-pixel-2x", () => Draw());
				}
				
				Click("zoom-mode");
				
				Check(
					State.Editor.ZoomMode == tZoomMode.Voxel
					&& State.Editor.Zoom == 1
					&& State.Editor.RenderEnv.PatternScale == 2,
					"Switching to voxel zoom must move the integer factor into sprite creation."
				);
				
				Check(
					Math.Abs(State.Editor.Canvas.Size.X - PixelSize.X * 2) <= 1 && State.DisplayZoom == 1,
					"Voxel zoom still enlarges the final texture."
				);
				
				var Doubled = State.Pixels.ToArray();
				CheckSpaceScaling();
				
				if (Native && aScreenshots != null)
				{
					Capture("zoom-voxel-2x", () => Draw());
				}

				foreach (var Scale in new[] { 2, 3, 4, 6 })
				{
					if (Scale != 2)
					{
						Click("zoom-in");
					}
					
					Check(
						State.Editor.Zoom == 1 && State.Editor.RenderEnv.PatternScale == Scale,
						"Voxel zoom selected a pixel upscale instead of an integer projection."
					);
					
					var Visible = 0;

					for (var Y = 0; Y < State.Editor.Canvas.Size.Y; Y += 1)
					{
						for (var X = 0; X < State.Editor.Canvas.Size.X; X += 1)
						{
							var Color = State.Editor.Canvas.Color[X, Y];
							
							if (Color.Value == 0)
							{
								continue;
							}
							
							var P =
							State.Editor.RenderEnv.HotReload.DLL.To3D(
								State.Editor.RenderEnv.Camera,
								State.Editor.Canvas,
								V2(X, Y)
							) + V3(4);
							
							if (!P.IsInRange(V3(), V3(8)) || Data[P.X, P.Y, P.Z] != Color)
							{
								throw new Exception(
									$"Voxel zoom picking returned the wrong original voxel at factor {Scale}, pixel {X},{Y}: {P}."
								);
							}
							
							Visible += 1;
						}
					}

					Check(Visible > 0, "Voxel zoom drew no visible source voxels.");
				}

				foreach (var _ in new[] { 0, 1, 2 })
				{
					Click("zoom-out");
				}
				
				Check(Doubled.SequenceEqual(State.Pixels), "A voxel zoom round trip changed the frame.");
				Click("zoom-mode");
				
				Check(
					State.Editor.ZoomMode == tZoomMode.Pixel
					&& State.ViewZoom == 2
					&& State.Editor.RenderEnv.PatternScale == 1,
					"Switching back did not restore the original pixel zoom factor."
				);
				
				Check(PixelFrame.SequenceEqual(State.Pixels), "Returning to pixel zoom changed the original image.");
				
				Check(
					ReferenceEquals(Original, State.Editor.TargetBlock) && State.Editor.Revision == Revision,
					"Changing zoom modified or enlarged the source voxel data."
				);
				
				mVoxelDocuments.Add(
					State,
					mVoxelSprite.Create(1),
					null,
					new()
					{
						NeedsFit = false,
						Zoom = 2.5f,
						Data = new()
						{
							Assets = ["zoom"],
							Instances = [new() { AssetIndex = 0, Position = [-4, -4, 0] }],
						},
					}
				);
				
				State.Scene!.ShadowMode = tShadowMode.Soft;
				Draw();

				var Depths = State.Editor.Shadow.Deep.Cast<tInt16>().ToArray();
				CheckSpaceScaling();
				Click("zoom-mode");
				
				Check(
					State.DisplayZoom == 1 && State.Editor.Zoom == 1,
					"Switching scene zoom mode retained pixel scaling."
				);
				
				Check(
					State.Editor.RenderEnv.PatternScale == 3
					&& Depths.SequenceEqual(State.Editor.Shadow.Deep.Cast<tInt16>()),
					"Voxel zoom changed world-space shadow geometry."
				);
				
				var Fit = State.Scene.Zoom;
				CheckSpaceScaling();
				Click("zoom-in");
				
				Check(
					State.Editor.RenderEnv.PatternScale == 4 && State.Scene.Zoom == Fit,
					"Scene voxel zoom enlarged the final pixels."
				);
				
				State.Scene.Zoom = .125f;
				State.Editor.RenderEnv._SetScale(36)._Update();
				Draw();
				
				Check(
					State.Editor.RenderEnv.PatternScale == 5 && State.Scene.Zoom == 1 && State.DisplayZoom == 1,
					"A fitted scene rendered oversized sprites only to shrink their pixels afterward."
				);
				
				Check(
					State.Editor.Canvas.Size.X <= State.ViewportSize.X * 2
					&& State.Editor.Canvas.Size.Y <= State.ViewportSize.Y * 2,
					"Fitted voxel zoom kept an oversized intermediate frame."
				);
				
				State.Scene.Zoom = Fit;
				State.Editor.RenderEnv._SetScale(4)._Update();
				Draw();
				var SceneTab = State.ActiveDocument;
				mVoxelDocuments.Activate(State, SceneTab - 1);
				Draw();
				Check(State.Editor.ZoomMode == tZoomMode.Pixel, "Scene zoom settings leaked into a voxel tab.");
				mVoxelDocuments.Activate(State, SceneTab);
				Draw();
				
				Check(
					State.Editor.ZoomMode == tZoomMode.Voxel && State.Editor.RenderEnv.PatternScale == 4,
					"A tab switch lost voxel zoom."
				);
				
				ToggleRenderer(State);
				Draw();
				
				Check(
					State.Editor.ZoomMode == tZoomMode.Voxel && State.Editor.RenderEnv.PatternScale == 4,
					"A renderer switch lost voxel zoom."
				);
			}
		}
		finally
		{
			Directory.Delete(Scratch, true);
		}

		return Checks;
		
		void Check(tBool aCondition, tText aMessage)
		{
			if (!aCondition)
			{
				throw new Exception(aMessage);
			}
			
			Checks += 1;
		}

		void Capture(tText aName, Action aDraw)
		{
			Directory.CreateDirectory(aScreenshots!);
			SDL.GetCurrentRenderOutputSize(aContext.Renderer, out var W, out var H);
			var Target = SDL.CreateTexture(aContext.Renderer, SDL.PixelFormat.ARGB8888, SDL.TextureAccess.Target, W, H);

			try
			{
				if (Target == IntPtr.Zero || !SDL.SetRenderTarget(aContext.Renderer, Target))
				{
					throw new Exception(SDL.GetError());
				}
				
				SDL.SetRenderScale(aContext.Renderer, aContext.Scale, aContext.Scale);
				aDraw();
				var Surface = SDL.RenderReadPixels(aContext.Renderer, null);

				try
				{
					if (Surface == IntPtr.Zero || !SDL.SaveBMP(Surface, Path.Combine(aScreenshots!, aName + ".bmp")))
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