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

internal static class InteractionChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext, tText? aScreenshots = null, tBool aClipboard = true)
	{
		var Checks = 0;
		var Folder = Path.Combine(Path.GetTempPath(), "VoxelInteraction-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);

		try
		{
			var Bed = mVoxelSprite.Create(128);
			
			for (var Z = 0; Z < 9; Z++)
			{
				for (var Y = 3; Y < 51; Y++)
				{
					for (var X = 3; X < 51; X++)
					{
						Bed[X, Y, Z] = RGB(2, 3, 1);
					}
				}
			}
			
			mVoxelSprite.Save(Path.Combine(Folder, "bed_Bett.vxx"), Bed);
			var Pillow = mVoxelSprite.Create(32);
			
			for (var Z = 0; Z < 5; Z++)
			{
				for (var Y = 0; Y < 9; Y++)
				{
					for (var X = 5; X < 22; X++)
					{
						Pillow[X, Y, Z] = RGB(4, 4, 4);
					}
				}
			}
			
			mVoxelSprite.Save(Path.Combine(Folder, "pillow_Kissen.vxx"), Pillow);
			var Wall = mVoxelSprite.Create(128);
			
			for (var Z = 0; Z < 81; Z++)
			{
				for (var X = 0; X < 81; X++)
				{
					Wall[X, 79, Z] = Wall[X, 80, Z] = RGB(3, 3, 3);
				}
			}
			
			mVoxelSprite.Save(Path.Combine(Folder, "wall_Wand.vxx"), Wall);
			var Mirror = mVoxelSprite.Create(32);
			
			for (var Z = 0; Z < 24; Z++)
			{
				for (var X = 0; X < 18; X++)
				{
					Mirror[X, 23, Z] = Mirror[X, 24, Z] = RGB(1, 3, 3);
				}
			}
			
			mVoxelSprite.Save(Path.Combine(Folder, "mirror_Spiegel.vxx"), Mirror);

			File.WriteAllText(
				Path.Combine(Folder, "Haus_Set.json"),
				"""
				{"voxelsPerMeter":27,"gridStep":9,"roomHeight":81,"storeyHeight":81,"assets":[
				 {"id":"bed","placement":{"kind":"floor","footprint":[54,54],"anchor":[0,0,0],"step":27,"surfaces":[9]}},
				 {"id":"pillow","placement":{"kind":"surface","footprint":[27,9],"anchor":[0,0,0],"step":9,"surfaces":[]}},
				 {"id":"wall","placement":{"kind":"finish","footprint":[81,81],"anchor":[0,0,0],"step":27,"surfaces":[]}},
				 {"id":"mirror","placement":{"kind":"wall","footprint":[18,27],"anchor":[9,24,9],"step":9,"surfaces":[]}}]}
				"""
			);

			foreach (var Native in new[] { false, true })
			{
				using var State = new tWindowState
				{
					Editor = mVoxelEditor.Create(V2(720, 640), 1),
					UIRenderer = aContext.Renderer,
				};
				
				State.File.AssetsDirectory = Folder;
				var Voxels = mVoxelSprite.Create(16);
				
				for (var Z = 3; Z < 6; Z++)
				{
					for (var Y = 3; Y < 6; Y++)
					{
						for (var X = 3; X < 6; X++)
						{
							Voxels[X, Y, Z] = new() { Value = 126 };
						}
					}
				}
				
				mVoxelDocuments.Add(State, Voxels, null);
				State.Editor.MousePos = V2(-1);
				
				if (Native)
				{
					ToggleRenderer(State);
					
					Check(
						State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer,
						"Interaction checks require native GPU rendering."
					);
				}
				
				void Draw(mUIInput.tSnapshot? aInput = null)
				{
					mVoxelEditorUI.Draw(State, aContext, aInput ?? mUIInput.tSnapshot.Empty);
					NativeCapture.Read(State);
				}
				
				void Invoke(tText aId)
				{
					if (EditorTestCommands.TryInvoke(State, aContext, aId, () => Draw())) { return; }
					aContext.QueueUIAutomationRequest(new(new(aId), mUIAutomationShared.tAction.Invoke, null));
					Draw();
					Draw();
				}
				
				void Set(tText aId, tText aValue)
				{
					aContext.QueueUIAutomationRequest(new(new(aId), mUIAutomationShared.tAction.SetValue, aValue));
					Draw();
				}

				void Key(SDL.Keycode aKey, SDL.Keymod aMod = SDL.Keymod.None)
				{
					var E = new SDL.Event { Type = (tNat32)SDL.EventType.KeyDown };
					E.Key.Key = aKey;
					E.Key.Mod = aMod;
					State.Events.Enqueue(E);
					var Down = ImmutableHashSet.Create(aKey);
					
					if ((aMod & SDL.Keymod.Ctrl) != 0)
					{
						Down = Down.Add(SDL.Keycode.LCtrl);
					}
					
					if ((aMod & SDL.Keymod.Shift) != 0)
					{
						Down = Down.Add(SDL.Keycode.LShift);
					}
					
					if ((aMod & SDL.Keymod.Alt) != 0)
					{
						Down = Down.Add(SDL.Keycode.LAlt);
					}
					
					Draw(
						mUIInput.tSnapshot.Empty with
						{
							KeysPressed = ImmutableHashSet.Create(aKey),
							KeysDown = Down,
						}
					);
				}

				(tReal32 X, tReal32 Y) At(tV2 aP) => CanvasInput.At(aContext, State, aP);

				void Button(tBool aDown, tV2 aP, tNat8 aButton = 1, tBool aControl = true)
				{
					State.ControlDown = aButton == 1 && aControl;
					var P = At(aP);
					SDL.RenderCoordinatesToWindow(aContext.Renderer, P.X, P.Y, out var X, out var Y);
					
					var E = new SDL.Event
					{
						Type = (tNat32)(aDown ? SDL.EventType.MouseButtonDown : SDL.EventType.MouseButtonUp),
					};
					
					E.Button.Button = aButton;
					E.Button.X = X;
					E.Button.Y = Y;
					State.Events.Enqueue(E);
				}

				void Click(tV2 aP, tNat8 aButton = 1)
				{
					Button(true, aP, aButton);
					Button(false, aP, aButton);
					Draw();
					Draw();
				}
				
				tNat8[] Bytes() => State.Editor.TargetBlock.Cast<tColor>().Select(a => a.Value).ToArray();
				
				tV2 Point()
				{
					State.Editor.MousePos = V2(-1);
					Draw();
					
					for (var Y = 0; Y < State.Editor.Canvas.Size.Y; Y++)
					{
						for (var X = 0; X < State.Editor.Canvas.Size.X; X++)
						{
							if (!State.Editor.Canvas.Color[X, Y].IsEmpty())
							{
								return V2(X, Y);
							}
						}
					}
					
					throw new Exception("Interaction fixture is invisible.");
				}
				
				Draw();
				
				Check(
					!aContext.State.ElementRectsPrev.ContainsKey(new("renderer-toggle"))
					&& !aContext.State.ElementRectsPrev.ContainsKey(new("camera-right"))
					&& aContext.State.ElementRectsPrev.ContainsKey(new("edit-mode-Erase")),
					"Compact UI must expose tools and collapse secondary settings."
				);
				
				Check(
					Enumerable
					.Range(0, 3)
					.All(
						c =>
						Enumerable
						.Range(0, 5)
						.All(v => aContext.State.ElementRectsPrev.ContainsKey(new($"color-{c}-{v}")))
					),
					"The RGB color picker must contain three rows of five swatches."
				);
				
				var DockViewport = State.ViewportSize;
				Key(SDL.Keycode.I, SDL.Keymod.LCtrl);
				
				Check(
					State.Scene == null
					&& State.ViewportSize == DockViewport
					&& !aContext.State.ElementRectsPrev.ContainsKey(new("dock-filter")),
					"Ctrl+I must not open an item dock in the voxel editor."
				);
				
				Key(SDL.Keycode.I, SDL.Keymod.LCtrl);
				SDL.GetCurrentRenderOutputSize(aContext.Renderer, out var WindowWidth, out _);
				
				Check(
					State.ViewportSize.X == (tInt32)(WindowWidth / aContext.Scale) - cSidebarWidth,
					"The voxel viewport must use all width beside the tool sidebar."
				);
				
				Invoke("color-0-3");
				Invoke("color-1-4");
				Invoke("color-2-4");
				
				Check(
					State.Editor.SelectedColor.Value == 100,
					"The RGB swatches did not retain the other selected channels."
				);
				
				var Initial = Bytes();
				Click(Point(), 3);
				
				Check(
					Bytes().SequenceEqual(Initial) && !State.History.CanUndo,
					"Right-click must not delete voxels or create history."
				);
				
				Invoke("edit-mode-Paint");
				Check(State.Editor.EditMode == mVoxelEditor.tEditMode.Paint, "Context tool selection failed.");
				Invoke("edit-mode-Erase");
				Click(Point());
				
				Check(
					Bytes().Count(a => a != 0) < Initial.Count(a => a != 0),
					"E and left-click did not erase voxels."
				);
				
				Key(SDL.Keycode.Z, SDL.Keymod.LCtrl);
				Check(Bytes().SequenceEqual(Initial), "Ctrl+Z did not undo the eraser stroke.");
				
				for (var Z = 3; Z < 6; Z++)
				{
					for (var Y = 3; Y < 6; Y++)
					{
						for (var X = 3; X < 6; X++)
						{
							State.Editor.TargetBlock[X, Y, Z] = new() { Value = 255 };
						}
					}
				}
				
				State.Editor.Revision++;
				Invoke("edit-mode-Pick");
				var PickAt = Point();
				Click(PickAt);
				
				Check(
					State.Editor.SelectedColor.Value == 255 && State.Editor.EditMode == mVoxelEditor.tEditMode.Erase,
					"Eyedropper lost the raw custom index, transparency flag, or previous tool."
				);
				
				Invoke("mouse-tool-Pan");
				var BeforeCenter = State.Editor.ViewCenter;
				var BeforeRevision = State.Editor.Revision;
				var PanAt = Point();
				var Delta = (V3(9, 0, 0) * State.Editor.RenderEnv.Camera.M).XY();
				Button(true, PanAt, aControl: false);
				var End = At(PanAt + Delta);
				SDL.RenderCoordinatesToWindow(aContext.Renderer, End.X, End.Y, out var EX, out var EY);
				var Motion = new SDL.Event { Type = (tNat32)SDL.EventType.MouseMotion };
				Motion.Motion.X = EX;
				Motion.Motion.Y = EY;
				State.Events.Enqueue(Motion);
				Button(false, PanAt + Delta, aControl: false);
				Draw();
				
				Check(
					V3(((State.Editor.ViewCenter - BeforeCenter) * State.Editor.RenderEnv.Camera.M).XY() + Delta, 0)
					.Abs()
					.Max() <= 1
					&& State.Editor.Revision == BeforeRevision,
					"Voxel panning moved geometry, entered history, or used the wrong screen direction."
				);
				
				Invoke("edit-mode-Pick");
				Click(Point());
				
				Check(
					State.Editor.SelectedColor.Value == 255,
					"Picking after panning uses frame coordinates instead of source voxel coordinates."
				);
				
				for (var Z = 3; Z < 6; Z++)
				{
					for (var Y = 3; Y < 6; Y++)
					{
						for (var X = 3; X < 6; X++)
						{
							State.Editor.TargetBlock[X, Y, Z] = new() { Value = 126 };
						}
					}
				}
				
				State.Editor.Revision++;
				BeforeRevision = State.Editor.Revision;
				Invoke("edit-mode-Paint");
				State.Editor.MousePos = V2(-1);
				Draw();
				
				var ZoomAt =
				State.Editor.Canvas.Size / 2
				+ ((V3(0, 0, 1) - State.Editor.ViewCenter) * State.Editor.RenderEnv.Camera.M).XY();
				
				State.Editor.MousePos = ZoomAt;
				var WorldBefore = State.Editor.Pick(ZoomAt);
				var ZP = At(ZoomAt);
				var Wheel = new SDL.Event { Type = (tNat32)SDL.EventType.MouseWheel };
				
				SDL.RenderCoordinatesToWindow(
					aContext.Renderer,
					ZP.X,
					ZP.Y,
					out Wheel.Wheel.MouseX,
					out Wheel.Wheel.MouseY
				);
				
				Wheel.Wheel.Y = 1;
				State.ControlDown = true;
				State.Events.Enqueue(Wheel);
				Draw();
				State.ControlDown = false;
				
				Check(
					(State.Editor.Pick(State.Editor.MousePos) - WorldBefore).Abs().Max() <= 1
					&& State.Editor.Revision == BeforeRevision,
					$"Wheel zoom did not keep the source voxel beneath the pointer: native={Native}, before={WorldBefore}, after={State.Editor.Pick(State.Editor.MousePos)}, center={State.Editor.ViewCenter}."
				);
				
				var Direction = State.Editor.RenderEnv.Dir;
				var HistoryIndex = State.History.Index;
				Key(SDL.Keycode.F, SDL.Keymod.LCtrl);
				Draw();
				var Search = State.Dock;
				Set("dock-filter", "abc");
				Key(SDL.Keycode.A, SDL.Keymod.LCtrl);
				Draw(mUIInput.tSnapshot.Empty with { TextInput = "ABCD".ToImmutableArray() });
				Check(Search.Query == "ABCD", "Ctrl+A did not replace a text field selection.");
				Key(SDL.Keycode.Home);
				Key(SDL.Keycode.Right);
				Draw(mUIInput.tSnapshot.Empty with { TextInput = "x".ToImmutableArray() });
				Check(Search.Query == "AxBCD", "Cursor insertion did not use the selected text position.");
				Key(SDL.Keycode.End, SDL.Keymod.LShift);
				Draw(mUIInput.tSnapshot.Empty with { TextInput = "Z".ToImmutableArray() });
				Check(Search.Query == "AxZ", "Shift+End did not replace the selected range.");
				Key(SDL.Keycode.Z, SDL.Keymod.LCtrl);
				
				Check(
					Search.Query == "AxBCD"
					&& State.History.Index == HistoryIndex
					&& State.Editor.RenderEnv.Dir == Direction,
					"Text undo entered document history or text navigation rotated the camera."
				);

				if (aClipboard)
				{
					var Clipboard = SDL.GetClipboardText();

					try
					{
						Key(SDL.Keycode.A, SDL.Keymod.LCtrl);
						Key(SDL.Keycode.X, SDL.Keymod.LCtrl);
						Check(Search.Query == "", "Cut did not remove the selected text.");
						var CopiedLength = SDL.GetClipboardText().Length;
						var ClipboardError = SDL.GetError();
						Key(SDL.Keycode.V, SDL.Keymod.LCtrl);
						
						Check(
							Search.Query == "AxBCD",
							$"Paste did not restore the copied selection: copiedLength={CopiedLength}, pastedLength={Search.Query.Length}, SDL={ClipboardError}."
						);
					}
					finally
					{
						SDL.SetClipboardText(Clipboard);
					}
				}
				else
				{
					Console.WriteLine("SKIP: OS clipboard checks (--skip-clipboard-checks).");
				}

				Key(SDL.Keycode.Escape);
				
				Check(
					aContext.Running && State.File.Dialog == mVoxelEditorFiles.tDialog.None,
					"Escape closed the editor instead of cancelling focus."
				);
				
				var Scene = new mVoxelSceneEditor.tSceneState
				{
					Data = new() { Assets = ["bed"], Instances = [new() { AssetIndex = 0 }] },
				};
				
				State.Dock.Query = "";
				mVoxelDocuments.Add(State, mVoxelSprite.Create(1), null, Scene);
				mVoxelSceneEditor.Select(State, 0);
				Draw();
				Set("scene-x", "9");
				Key(SDL.Keycode.Return);
				
				Check(
					Scene.Data.Instances[0].Position[0] == 9,
					"Enter did not apply an exact position independently of the coarse grid."
				);
				
				var OriginalRotation = Scene.Data.Instances[0].Rotation;
				Set("scene-x", "9");
				Key(SDL.Keycode.Right, SDL.Keymod.LCtrl);
				
				Check(
					Scene.Data.Instances[0].Rotation == OriginalRotation,
					"Typing in a position field rotated the object."
				);
				
				Key(SDL.Keycode.Escape);
				var SceneCenter = Scene.Center;
				var SceneRevision = State.Editor.Revision;
				Key(SDL.Keycode.Right);
				
				Check(
					(Scene.Center - SceneCenter).Abs().Max() == 27 && Scene.Data.Instances[0].Position[0] == 9,
					"The coarse view step is not 27 voxels."
				);
				
				SceneCenter = Scene.Center;
				Key(SDL.Keycode.Right, SDL.Keymod.LShift);
				Check((Scene.Center - SceneCenter).Abs().Max() == 9, "The fine view step is not 9 voxels.");
				SceneCenter = Scene.Center;
				Key(SDL.Keycode.Right, SDL.Keymod.LAlt);
				
				Check(
					(Scene.Center - SceneCenter).Abs().Max() == 1 && State.Editor.Revision == SceneRevision,
					"Precise view navigation must use one voxel without history."
				);
				
				Key(SDL.Keycode.LAlt);
				Invoke("scene-duplicate");
				
				Check(
					Scene.Data.Instances.Count == 2 && Scene.Data.Instances[1].Position[0] == 36,
					"The copy button did not duplicate the selected instance in one step."
				);
				
				var LogicalX = Scene.X;
				var LogicalY = Scene.Y;
				Key(SDL.Keycode.Right, SDL.Keymod.LCtrl);
				
				Check(
					Scene.Data.Instances[1].Rotation == 1 && Scene.X == LogicalX && Scene.Y == LogicalY,
					"Rotation moved the logical cell because the source file is 81 voxels wide."
				);
				
				var Camera = State.Editor.RenderEnv.Dir;
				var Steps = State.History.Index;
				Invoke("camera-left");
				
				Check(
					State.Editor.RenderEnv.Dir != Camera
					&& State.History.Index == Steps
					&& Scene.Data.Instances[1].Rotation == 1,
					"Camera controls rotated content or created history."
				);
				
				SetIsometricView(State);
				Scene.Data.Instances = [new() { AssetIndex = 0 }];
				Scene.Selected = -1;
				Scene.AssetId = "pillow";
				Scene.NeedsFit = true;
				mVoxelSceneEditor.Reload(State);
				Draw();
				
				State.Editor.MousePos =
				State.Editor.Canvas.Size / 2
				+ ((V3(18, 36, 8) - Scene.Center) * State.Editor.RenderEnv.Camera.M).XY();
				
				Check(
					mVoxelSceneEditor.Drop(State, "pillow") && Scene.Data.Instances[^1].Position[2] == 9,
					"Dropping a pillow did not use the 9-voxel mattress surface."
				);
				
				Scene.Data = new() { Assets = ["wall"], Instances = [new() { AssetIndex = 0 }] };
				Scene.Selected = -1;
				Scene.AssetId = "mirror";
				Scene.NeedsFit = true;
				mVoxelSceneEditor.Reload(State);
				Draw();
				
				State.Editor.MousePos =
				State.Editor.Canvas.Size / 2
				+ ((V3(27, 79, 45) - Scene.Center) * State.Editor.RenderEnv.Camera.M).XY();
				
				Check(
					mVoxelSceneEditor.Drop(State, "mirror")
					&& Scene.Data.Instances[^1].Position[1] == 54
					&& Scene.Data.Instances[^1].Position.All(a => a % 9 == 0),
					"Wall mounting did not leave the mirror immediately in front of the wall on the small grid."
				);
				
				mVoxelDocuments.Add(State, Bed, null);
				Draw();
				
				Check(
					State.Editor.ViewCenter == V3(-38, -38, -60) && !State.History.CanUndo,
					"Opening a large storage cube did not center the occupied model independently of its empty margin."
				);
				
				State.Editor.ViewCenter += V3(27, 9, 18);
				Invoke("view-fit");
				
				Check(
					State.Editor.ViewCenter == V3(-38, -38, -60) && !State.History.CanUndo,
					"The fit button did not frame the occupied model without changing document history."
				);

				if (aScreenshots != null)
				{
					State.File.AssetsDirectory = EditorTestCommands.AssetDirectory("Wohnhaus.venv");
					State.Dock.LastScan = -1000;
					
					mVoxelDocuments.Add(
						State,
						mVoxelSprite.Create(1),
						null,
						new()
						{
							Data = mVoxelEnvironment.Load(Path.Combine(State.File.AssetsDirectory, "Wohnhaus.venv")),
						}
					);
					
					State.ShowView = false;
					Draw();
					Capture("compact-scene-" + (Native ? "gpu" : "cpu"));
					var Desk = mVoxelAssets.Scan(State.File.AssetsDirectory).First(a => a.Id == "m025");
					mVoxelDocuments.Add(State, mVoxelSprite.Load(Desk.Path), Desk.Path);
					State.ShowAssets = false;
					State.Editor.SelectedColor = RGB(2, 3, 1);
					State.Editor.MousePos = V2(-1);
					mVoxelEditorCommands.Tool(State, mVoxelEditor.tEditMode.Paint);
					Draw();
					Capture("compact-model-" + (Native ? "gpu" : "cpu"));
					State.Editor.SelectedColor = new() { Value = 126 };
					Draw();
					Capture("custom-color-" + (Native ? "gpu" : "cpu"));
					State.ShowAssets = true;
					mVoxelEditorFiles.Request(State, aContext, mVoxelEditorFiles.tAction.Open);
					Draw();
					Capture("asset-browser-" + (Native ? "gpu" : "cpu"));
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
		}
		finally
		{
			Directory.Delete(Folder, true);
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