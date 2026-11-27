using System;
using System.IO;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mV3;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class WheelChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext)
	{
		var Checks = 0;
		var Folder = Path.Combine(Path.GetTempPath(), "VoxelWheel-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);

		try
		{
			var Source = mVoxelSprite.Create(16);
			
			for (var X = 2; X <= 6; X++)
			{
				for (var Y = 2; Y <= 6; Y++)
				{
					for (var Z = 2; Z <= 6; Z++)
					{
						Source[X, Y, Z] = RGB(4, 4, 4);
					}
				}
			}
			
			mVoxelSprite.Save(Path.Combine(Folder, "cube_Wheel.vxx"), Source);

			foreach (var Native in new[] { false, true })
			{
				foreach (var Meter in new[] { 27, 32 })
				{
					var Substep = Meter == 27 ? 9 : 8;
					
					using var State = new tWindowState
					{
						Editor = mVoxelEditor.Create(V2(720, 640), 1),
						UIRenderer = aContext.Renderer,
						ShowAssets = false,
					};
					
					State.File.AssetsDirectory = Folder;
					
					var Scene = new mVoxelSceneEditor.tSceneState
					{
						NeedsFit = false,
						Center = V3(4),
						Zoom = .5f,
						GridStep = Meter,
						ShadowMode = tShadowMode.Off,
						Data = new()
						{
							VoxelsPerMeter = Meter,
							GridStep = Substep,
							RoomHeight = 3 * Meter,
							StoreyHeight = 3 * Meter,
							Assets = ["cube"],
							Instances =
							[
								new() { AssetIndex = 0 },
								new()
								{
									AssetIndex = -1,
									Position = [12, 12, 4],
									Light = new() { Shadows = mPointLighting.tShadowMode.None },
								},
							],
						},
					};
					
					mVoxelDocuments.Add(State, mVoxelSprite.Create(1), null, Scene);
					State.Editor.MousePos = V2(-1);
					State.Editor.RenderEnv._SetScale(1)._Update();
					
					if (Native)
					{
						ToggleRenderer(State);
						
						Check(
							State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer,
							"Wheel checks require GPU rendering."
						);
					}
					
					void Draw()
					{
						mVoxelEditorUI.Draw(State, aContext, mUIInput.tSnapshot.Empty);
						NativeCapture.Read(State);
					}

					void Mods(SDL.Keymod aMods)
					{
						var E = new SDL.Event
						{
							Type = (tNat32)(aMods == SDL.Keymod.None ? SDL.EventType.KeyUp : SDL.EventType.KeyDown),
						};
						
						E.Key.Key = (aMods & SDL.Keymod.Ctrl) != 0 ? SDL.Keycode.LCtrl : SDL.Keycode.LShift;
						E.Key.Mod = aMods;
						State.Events.Enqueue(E);
					}

					void Wheel(tReal32 aY, SDL.Keymod aMods = SDL.Keymod.None, tV2? aPixel = null, tBool aFlipped = false)
					{
						Mods(aMods);
						var P = CanvasInput.At(aContext, State, aPixel ?? State.Editor.Canvas.Size / 2);
						SDL.RenderCoordinatesToWindow(aContext.Renderer, P.X, P.Y, out var X, out var Y);
						var E = new SDL.Event { Type = (tNat32)SDL.EventType.MouseWheel };
						E.Wheel.MouseX = X;
						E.Wheel.MouseY = Y;
						E.Wheel.Y = aY;
						E.Wheel.Direction = aFlipped ? SDL.MouseWheelDirection.Flipped : SDL.MouseWheelDirection.Normal;
						State.Events.Enqueue(E);
						Draw();
					}

					void Button(tBool aDown, tV2 aPixel)
					{
						var P = CanvasInput.At(aContext, State, aPixel);
						SDL.RenderCoordinatesToWindow(aContext.Renderer, P.X, P.Y, out var X, out var Y);
						
						var E = new SDL.Event
						{
							Type = (tNat32)(aDown ? SDL.EventType.MouseButtonDown : SDL.EventType.MouseButtonUp),
						};
						
						E.Button.Button = 1;
						E.Button.X = X;
						E.Button.Y = Y;
						State.Events.Enqueue(E);
						Draw();
					}

					void Motion(tV2 aPixel)
					{
						var P = CanvasInput.At(aContext, State, aPixel);
						SDL.RenderCoordinatesToWindow(aContext.Renderer, P.X, P.Y, out var X, out var Y);
						var E = new SDL.Event { Type = (tNat32)SDL.EventType.MouseMotion };
						E.Motion.X = X;
						E.Motion.Y = Y;
						State.Events.Enqueue(E);
						Draw();
					}

					tV2 ObjectPixel()
					{
						for (var Y = 0; Y < State.Editor.Canvas.Size.Y; Y++)
						{
							for (var X = 0; X < State.Editor.Canvas.Size.X; X++)
							{
								if (
									!State.Editor.Canvas.Color[X, Y].IsEmpty()
									&& (
										mPointLighting.PositionOf(
											State.Editor.RenderEnv.Camera,
											State.Editor.Canvas,
											V2(X, Y)
										) + Scene.Center
									).IsInRange(V3(2), V3(6))
									&& mVoxelSceneEditor.Pick(State, V2(X, Y)) == 0
								)
								{
									return V2(X, Y);
								}
							}
						}

						throw new Exception("Wheel fixture is not visible.");
					}

					Draw();
					mVoxelMouseTools.Select(State, mVoxelMouseTools.tMode.Move);
					mVoxelSceneEditor.Select(State, 0);
					var Zoom = Scene.Zoom;
					var Center = Scene.Center;
					Wheel(1);
					
					Check(
						Scene.Data.Instances[0].Position[2] == Meter
						&& State.History.Index == 1
						&& Scene.Zoom == Zoom
						&& Scene.Center == Center,
						"Wheel up must raise the object by the grid step without zooming."
					);
					
					Wheel(-1, SDL.Keymod.LShift);
					
					Check(
						Scene.Data.Instances[0].Position[2] == Meter - Substep
						&& State.History.Index == 2
						&& Scene.Zoom == Zoom,
						"Shift+wheel must use the scene substep."
					);
					
					mVoxelHistory.Step(State);
					
					Check(
						Scene.Data.Instances[0].Position[2] == Meter,
						"Undo did not restore the complete wheel step."
					);
					
					mVoxelHistory.Step(State);
					Check(Scene.Data.Instances[0].Position[2] == 0, "Undo did not restore the original height.");
					mVoxelHistory.Step(State, true);
					mVoxelHistory.Step(State, true);
					Check(Scene.Data.Instances[0].Position[2] == Meter - Substep, "Redo lost a wheel height step.");
					mVoxelHistory.Step(State);
					mVoxelHistory.Step(State);
					Draw();
					var Revision = State.Editor.Revision;
					var Steps = State.History.Index;
					mVoxelSceneEditor.Select(State, -1);
					Wheel(1);
					
					Check(
						State.Editor.Revision == Revision && State.History.Index == Steps && Scene.Zoom == Zoom,
						"Wheel without a selection must not edit or zoom."
					);
					
					mVoxelSceneEditor.Select(State, 0);
					Wheel(1, aFlipped: true);
					Check(Scene.Data.Instances[0].Position[2] == -Meter, "Flipped wheel direction was ignored.");
					mVoxelHistory.Step(State);
					Draw();
					Wheel(.25f, SDL.Keymod.LAlt);
					Check(Scene.Data.Instances[0].Position[2] == 0 && State.History.Index == Steps, "A fractional wheel delta created a complete step.");
					Wheel(1.75f, SDL.Keymod.LShift | SDL.Keymod.LAlt);
					Check(Scene.Data.Instances[0].Position[2] == 2 && Scene.GridStep == Meter, "Alt must use one voxel per detent without changing the configured grid.");
					mVoxelHistory.Step(State);
					mVoxelMouseTools.Select(State, mVoxelMouseTools.tMode.Pan);
					Wheel(1, SDL.Keymod.None);
					
					Check(
						Scene.Zoom > Zoom
						&& Scene.Data.Instances[0].Position[2] == 0
						&& State.History.Index == Steps
						&& State.Editor.Revision == Revision,
						"Plain wheel must zoom without moving content or recording history."
					);
					
					var Zoomed = Scene.Zoom;
					Wheel(-1, SDL.Keymod.LShift);
					
					Check(
						Scene.Zoom < Zoomed && Scene.Data.Instances[0].Position[2] == 0,
						"Shift with Navigate must still zoom."
					);

					var PanStart = State.Editor.Canvas.Size / 2;
					var PanCenter = Scene.Center;
					var PanZoom = mVoxelZoomUI.Capture(State);
					Button(true, PanStart);
					var MidPan = PanStart + V2(32, 16);
					Motion(MidPan);
					Wheel(1, aPixel: MidPan);
					Check(mVoxelZoomUI.Capture(State) != PanZoom && Scene.Center != PanCenter, "Navigate must allow wheel zoom while panning.");
					Mods(SDL.Keymod.None);
					var EndPan = new SDL.Event { Type = (tNat32)SDL.EventType.KeyDown };
					EndPan.Key.Key = SDL.Keycode.Escape;
					State.Events.Enqueue(EndPan);
					Draw();
					Button(false, MidPan);
					Check(Scene.Center == PanCenter && mVoxelZoomUI.Capture(State) == PanZoom && State.History.Index == Steps && Scene.Selected == -1, "Ending scene navigation must preserve history and Escape must deselect.");
					
					mVoxelMouseTools.Select(State, mVoxelMouseTools.tMode.Move);
					mVoxelSceneEditor.Select(State, 1);
					Wheel(1, SDL.Keymod.LShift);
					
					Check(
						Scene.Data.Instances[1].Position[2] == 4 + Substep,
						"Light voxels must support Shift+wheel height movement."
					);
					
					mVoxelHistory.Step(State);
					Mods(SDL.Keymod.None);
					Draw();
					mVoxelSceneEditor.Select(State, 0);
					var P = ObjectPixel();
					Steps = State.History.Index;
					Button(true, P);
					Wheel(1, aPixel: P);
					var Camera = State.Editor.RenderEnv.Camera;
					var End = P + (V3(Meter, 0, 0) * Camera.M).XY() * Camera.Samples / Camera.Step;
					Motion(End);
					Button(false, End);
					
					Check(
						Scene.Data.Instances[0].Position.SequenceEqual(new[] { Meter, 0, Meter })
						&& State.History.Index == Steps + 1,
						$"A height change during dragging was lost or split into multiple undo steps. pos={tText.Join(',', Scene.Data.Instances[0].Position)}, steps={State.History.Index}, before={Steps}"
					);
					
					mVoxelHistory.Step(State);
					Draw();
					
					Check(
						Scene.Data.Instances[0].Position.SequenceEqual(new[] { 0, 0, 0 }),
						"Undo did not restore XY and Z together."
					);
					
					P = ObjectPixel();
					Button(true, P);
					Wheel(1, SDL.Keymod.LShift, P);
					var Escape = new SDL.Event { Type = (tNat32)SDL.EventType.KeyDown };
					Escape.Key.Key = SDL.Keycode.Escape;
					State.Events.Enqueue(Escape);
					Draw();
					Button(false, P);
					
					Check(
						Scene.Data.Instances[0].Position.SequenceEqual(new[] { 0, 0, Substep })
						&& State.History.Index == Steps + 1 && Scene.Selected == -1 && Scene.Selection.Count == 0
						&& State.History.Pending == null,
						"Escape must finish a wheel height edit, deselect and consume its mouse release."
					);

					mVoxelHistory.Step(State);
					mVoxelMouseTools.Select(State, mVoxelMouseTools.tMode.Place);
					Scene.Z = "5";
					Revision = State.Editor.Revision;
					Wheel(1);
					Wheel(-1, SDL.Keymod.LShift);
					
					Check(
						Scene.Z == "5"
						&& State.Editor.Revision == Revision
						&& Scene.Data.Instances[0].Position[2] == 0,
						"Scrolling outside Move must not change the placement height or the previous selection."
					);
					
					mVoxelMouseTools.Select(State, mVoxelMouseTools.tMode.Move);
					State.ShowAssets = true;
					mVoxelSceneEditor.Select(State, 0);
					Mods(SDL.Keymod.None);
					Draw();
					aContext.QueueUIAutomationRequest(new(new("scene-z"), mUIAutomationShared.tAction.SetValue, "42"));
					Draw();
					aContext.QueueUIAutomationRequest(new(new("scene-z"), mUIAutomationShared.tAction.Focus, null));
					Draw();
					Wheel(1);
					
					Check(
						Scene.Data.Instances[0].Position[2] == 0 && State.Editor.Revision == Revision,
						"Scrolling while typing must not move the selected object."
					);
					
					State.Events.Enqueue(Escape);
					Draw();
					mVoxelDocuments.Add(State, mVoxelSprite.Create(16), null);
					Draw();
					var ModelZoom = State.ViewZoom;
					Wheel(1, SDL.Keymod.None);
					
					Check(
						State.ViewZoom > ModelZoom && !State.History.CanUndo,
						"Plain wheel in a voxel model must zoom without editing."
					);
					
					ModelZoom = State.ViewZoom;
					Wheel(1, SDL.Keymod.LCtrl);
					
					Check(
						State.ViewZoom > ModelZoom && !State.History.CanUndo,
						"Ctrl+wheel must zoom voxel models without editing them."
					);
				}
			}
		}
		finally
		{
			foreach (var File in Directory.GetFiles(Folder))
			{
				System.IO.File.Delete(File);
			}
			
			Directory.Delete(Folder);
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