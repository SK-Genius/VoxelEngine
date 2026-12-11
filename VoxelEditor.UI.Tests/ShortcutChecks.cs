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

internal static class ShortcutChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext, tText? aScreenshots)
	{
		var Checks = 0;
		var Folder = Path.Combine(Path.GetTempPath(), "VoxelShortcuts-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);

		try
		{
			foreach (var Orientation in Enumerable.Range(0, 96))
			{
				foreach (var Axis in new[] { 0, 1, 2 })
				{
					foreach (var Turns in new[] { -1, 1 })
					{
						var P = mVoxelOrientation.Direction(V3(1, 2, 3), Orientation);
						
						var Expected = Axis switch
						{
							0 => V3(P.X, -Turns * P.Z, Turns * P.Y),
							1 => V3(Turns * P.Z, P.Y, -Turns * P.X),
							_ => V3(-Turns * P.Y, Turns * P.X, P.Z),
						};
						
						var Next = mVoxelOrientation.Turn(Orientation, Axis, Turns);
						
						Check(
							mVoxelOrientation.Direction(V3(1, 2, 3), Next) == Expected
							&& mVoxelOrientation.Direction(V3(1, 2, 3), mVoxelOrientation.Turn(Next, Axis, -Turns))
							== P,
							"Mixed 3D turns must compose in world space and be reversible."
						);
					}
				}
			}

			foreach (var Orientation in Enumerable.Range(0, 96))
			{
				foreach (var WorldX in new[] { false, true })
				{
					var P = mVoxelOrientation.Direction(V3(1, 2, 3), Orientation);
					var O = mVoxelOrientation.Mirror(Orientation, WorldX);
					
					Check(
						mVoxelOrientation.Direction(V3(1, 2, 3), O)
						== (WorldX ? V3(-P.X, P.Y, P.Z) : V3(P.X, -P.Y, P.Z))
						&& mVoxelOrientation.Direction(V3(1, 2, 3), mVoxelOrientation.Mirror(O, WorldX)) == P,
						"World reflections must remain reversible after mixed tilts."
					);
				}
			}

			var Source = mVoxelSprite.Create(16);
			
			for (var Z = 2; Z <= 6; Z++)
			{
				for (var Y = 2; Y <= 6; Y++)
				{
					for (var X = 2; X <= 6; X++)
					{
						Source[X, Y, Z] = RGB(4, 2, 1);
					}
				}
			}
			
			var ItemPath = Path.Combine(Folder, "cube_Cube.van");
			mVoxelSprite.Save(ItemPath, Source);

			foreach (var Native in new[] { false, true })
			{
				using var State = new tWindowState
				{
					ActiveDocument = -1,
					Editor = mVoxelEditor.Create(V2(720, 640), 1),
					UIRenderer = aContext.Renderer,
					ShowAssets = false,
				};
				
				State.File.AssetsDirectory = Folder;
				mVoxelDocuments.Add(State, CloneVoxels(Source), ItemPath);
				
				if (Native)
				{
					ToggleRenderer(State);
					
					Check(
						State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer,
						"Shortcut tests require the GPU."
					);
				}
				
				void Draw()
				{
					mVoxelEditorUI.Draw(State, aContext, mUIInput.tSnapshot.Empty);
					NativeCapture.Read(State);
				}

				void Key(SDL.Keycode aKey, SDL.Keymod aMods = SDL.Keymod.None, tBool aDown = true)
				{
					var E = new SDL.Event { Type = (tNat32)(aDown ? SDL.EventType.KeyDown : SDL.EventType.KeyUp) };
					E.Key.Key = aKey;
					E.Key.Mod = aMods;
					State.Events.Enqueue(E);
					Draw();
				}

				void Mods(SDL.Keymod aMods = SDL.Keymod.None) =>
				Key(SDL.Keycode.LCtrl, aMods, aMods != SDL.Keymod.None);

				void Button(tV2 aPixel, tBool aDown, tNat8 aButton = 1, tNat8 aClicks = 1)
				{
					var P = CanvasInput.At(aContext, State, aPixel);
					SDL.RenderCoordinatesToWindow(aContext.Renderer, P.X, P.Y, out var X, out var Y);
					
					var E = new SDL.Event
					{
						Type = (tNat32)(aDown ? SDL.EventType.MouseButtonDown : SDL.EventType.MouseButtonUp),
					};
					
					E.Button.Button = aButton;
					E.Button.Clicks = aClicks;
					E.Button.X = X;
					E.Button.Y = Y;
					State.Events.Enqueue(E);
					Draw();
				}

				void Click(tV2 aPixel, SDL.Keymod aMods = SDL.Keymod.None, tNat8 aButton = 1, tNat8 aClicks = 1)
				{
					Mods(aMods);
					Button(aPixel, true, aButton, aClicks);
					Button(aPixel, false, aButton, aClicks);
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

				void Wheel(tInt32 aAmount, SDL.Keymod aMods = SDL.Keymod.None)
				{
					Mods(aMods);
					var P = CanvasInput.At(aContext, State, State.Editor.Canvas.Size / 2);
					SDL.RenderCoordinatesToWindow(aContext.Renderer, P.X, P.Y, out var X, out var Y);
					var E = new SDL.Event { Type = (tNat32)SDL.EventType.MouseWheel };
					E.Wheel.MouseX = X;
					E.Wheel.MouseY = Y;
					E.Wheel.Y = aAmount;
					State.Events.Enqueue(E);
					Draw();
				}

				tV2 Hit(tInt32 aIndex = -1)
				{
					for (var Y = 0; Y < State.Editor.Canvas.Size.Y; Y++)
					{
						for (var X = 0; X < State.Editor.Canvas.Size.X; X++)
						{
							if (State.Editor.Canvas.Color[X, Y].IsEmpty())
							{
								continue;
							}
							
							var P = V2(X, Y);
							
							if (aIndex < 0 || mVoxelSceneEditor.Pick(State, P) == aIndex)
							{
								return P;
							}
						}
					}

					throw new Exception("Shortcut fixture is not visible.");
				}

				tNat8[] Colors() => State.Editor.TargetBlock.Cast<tColor>().Select(a => a.Value).ToArray();
				
				void CheckLightDrag()
				{
					Mods();
					var PreviousMode = State.MouseTools.Mode;
					mVoxelMouseTools.Select(State, mVoxelMouseTools.tMode.Light);
					var Start = State.Editor.Canvas.Size / 2;
					var End = Start + V2(48, 36);
					var Light = State.Editor.RenderEnv.LightDirection;
					var Direction = State.LightDirection;
					var Height = State.LightHeight;
					var Camera = (State.Editor.RenderEnv.Dir, State.Editor.RenderEnv.Angle);
					var Center = mVoxelNavigation.Center(State);
					var Zoom = State.ViewZoom;
					var Revision = State.Editor.Revision;
					var History = State.History.Index;
					var Voxels = Colors();
					var Data = State.Scene == null ? null : mVoxelEnvironmentJNI.Format(State.Scene.Data);
					var Selection = State.Scene == null ? [] : mVoxelSceneEditor.SelectedIndices(State.Scene);
					var Pixels = (tInt32[])State.Pixels.Clone();
					Click(Start, aButton: 1);
					Check(State.Editor.RenderEnv.LightDirection == Light, "Light-tool click must preserve the light.");
					Button(Start, true, 1);
					Motion(Start + V2(48, 0));
					
					Check(
						State.LightDirection != Direction && State.LightHeight == Height,
						"Horizontal light-tool drag must turn the light without changing its height."
					);
					
					var Turned = State.LightDirection;
					Motion(End);
					
					Check(
						State.LightDirection == Turned && State.LightHeight > Height && !Pixels.SequenceEqual(State.Pixels),
						"Vertical light-tool drag must raise the light and update the rendered illumination."
					);
					
					Key(SDL.Keycode.Escape);
					Button(End, false, 1);
					
					Check(
						State.Editor.RenderEnv.LightDirection == Light
						&& State.LightDirection == Direction && State.LightHeight == Height,
						"Escape must restore the exact original light and its controls."
					);
					
					Mods(SDL.Keymod.LCtrl);
					Button(Start, true, 1);
					Motion(End);
					State.Events.Enqueue(new SDL.Event { Type = (tNat32)SDL.EventType.WindowFocusLost });
					Draw();
					Button(End, false, 1);
					
					Check(
						State.Editor.RenderEnv.LightDirection == Light && State.Pointer.Kind == mVoxelPointer.tKind.None,
						"Losing focus must cancel a light-tool drag, including with Ctrl held."
					);
					
					Button(Start, true, 1);
					Motion(End);
					Button(End, false, 1);
					
					Check(
						State.Editor.RenderEnv.LightDirection != Light && State.Pointer.Kind == mVoxelPointer.tKind.None
						&& !Pixels.SequenceEqual(State.Pixels),
						"Releasing light-tool drag must retain the new rendered lighting."
					);
					
					Check(
						Camera == (State.Editor.RenderEnv.Dir, State.Editor.RenderEnv.Angle)
						&& mVoxelNavigation.Center(State) == Center && State.ViewZoom == Zoom
						&& State.History.Pending == null && Voxels.SequenceEqual(Colors()),
						"Light dragging must preserve the camera and voxels and finish any history transaction."
					);

					if (State.Scene is { Data.Lighting: not null } Scene)
					{
						Check(State.History.Index == History + 1 && Scene.Data.Lighting?.Direction == State.Editor.RenderEnv.LightDirection && mVoxelSceneEditor.SelectedIndices(Scene).SequenceEqual(Selection), "Scene lighting must commit one edit and keep the selection.");
						mVoxelHistory.Step(State);
						Check(State.Editor.RenderEnv.LightDirection == Light && mVoxelEnvironmentJNI.Format(Scene.Data) == Data, "Undo did not restore the light or preserve scene objects.");
					}
					else { Check(State.Editor.Revision == Revision && State.History.Index == History, "Light dragging changed asset history."); }
					
					mVoxelMouseTools.Select(State, PreviousMode);
				}
				
				Draw();
				var Initial = Colors();
				var H = Hit();
				
				Check(
					Enumerable.Range(1, 9).All(a => aContext.State.ElementRectsPrev.ContainsKey(new($"tool-slot-{a}")))
					&& Enum.GetValues<mVoxelEditor.tEditMode>()
					.All(a => aContext.State.ElementRectsPrev.ContainsKey(new($"edit-mode-{a}"))),
					"All tools and nine slots must be visible at the bottom."
				);
				
				Check(
					aContext.State.ElementRectsPrev[new("tool-shortcuts")].Pos.Y
					>= aContext.State.ElementRectsPrev[new("viewport")].Pos.Y
					+ aContext.State.ElementRectsPrev[new("viewport")].Size.Y,
					"The toolbar must not cover the viewport."
				);
				
				mVoxelMouseTools.Select(State, mVoxelMouseTools.tMode.Pan);
				Click(H);
				Check(Initial.SequenceEqual(Colors()) && State.History.Index == 0, "Clicking with the Pan tool must not edit voxels.");
				Button(H, true);
				Motion(H + V2(20, 12));
				Button(H + V2(20, 12), false);
				
				Check(
					State.Editor.ViewCenter != V3() && State.Editor.Revision == 0 && Initial.SequenceEqual(Colors()),
					"The Pan tool with left drag must pan without editing history."
				);
				
				var Zoom = State.ViewZoom;
				Key(SDL.Keycode.Home);
				
				Check(
					State.Editor.ViewCenter == V3() && State.ViewZoom == Zoom,
					"Home must reset position without changing zoom."
				);
				
				H = Hit();
				var Direction = State.Editor.RenderEnv.Dir;
				var Angle = State.Editor.RenderEnv.Angle;
				mVoxelMouseTools.Select(State, mVoxelMouseTools.tMode.Orbit);
				Button(H, true);
				Motion(H + V2(48, 24));
				Button(H + V2(48, 24), false);
				
				Check(
					State.Editor.RenderEnv.Dir != Direction && State.Editor.Revision == 0,
					"Orbit with left drag must rotate the view."
				);
				
				Key(SDL.Keycode.Home, SDL.Keymod.LCtrl);
				
				Check(
					State.Editor.RenderEnv.Dir == Direction && State.Editor.RenderEnv.Angle == Angle,
					"Ctrl+Home must restore the initial view angle."
				);
				
				CheckLightDrag();
				
				Key((SDL.Keycode)'2');
				Check(State.Editor.EditMode == mVoxelEditor.tEditMode.Paint, "Slot 2 must select Paint.");
				State.SettingsFile.Path = Path.Combine(Folder, "settings.jni");
				foreach (var Kind in Enum.GetValues<mVoxelDisplaySettings.tKind>()) { State.Settings.Profile(Kind).Pattern = Path.GetFullPath(State.Settings.Profile(Kind).Pattern, AppContext.BaseDirectory); }
				Key((SDL.Keycode)'9', SDL.Keymod.LCtrl);
				Key((SDL.Keycode)'1');
				Key((SDL.Keycode)'9');
				Check(State.Editor.EditMode == mVoxelEditor.tEditMode.Paint, "Ctrl+9 must bind the current tool.");
				using var Loaded = new tWindowState { ActiveDocument = -1 };
				mVoxelSettings.Load(Loaded, State.SettingsFile.Path);
				Check(Loaded.Tools.Slots[8] == mVoxelToolCatalog.tTool.Paint, "Shortcut bindings must survive reloading.");
				State.Editor.SelectedColor = RGB(0, 4, 1);
				H = Hit();
				Click(H);
				
				Check(
					!Initial.SequenceEqual(Colors()) && State.History.Index == 1,
					"The Paint tool with left click must apply Paint."
				);
				
				Key(SDL.Keycode.Z, SDL.Keymod.LCtrl);
				Check(Initial.SequenceEqual(Colors()), "Ctrl+Z must undo voxel edits.");
				Key(SDL.Keycode.Z, SDL.Keymod.LCtrl | SDL.Keymod.LShift);
				Check(!Initial.SequenceEqual(Colors()), "Ctrl+Shift+Z must redo voxel edits.");
				Key(SDL.Keycode.Z, SDL.Keymod.LCtrl);
				mVoxelEditorCommands.Tool(State, mVoxelEditor.tEditMode.Erase);
				Draw();
				Click(Hit());
				
				Check(
					Colors().Count(a => a != 0) < Initial.Count(a => a != 0)
					&& State.Editor.EditMode == mVoxelEditor.tEditMode.Erase,
					"The Erase tool with left click must delete a voxel."
				);
				
				Key(SDL.Keycode.Z, SDL.Keymod.LCtrl);
				Key((SDL.Keycode)'1');
				H = Hit();
				Click(H);
				
				Check(
					Colors().Count(a => a != 0) > Initial.Count(a => a != 0),
					"The Place voxels tool with left click must add a voxel."
				);
				
				Key(SDL.Keycode.Z, SDL.Keymod.LCtrl);
				mVoxelZoomUI.Toggle(State);
				Check(State.Editor.ZoomMode == mVoxelZoom.tZoomMode.Voxel, "Voxel zoom setup failed.");
				Key(SDL.Keycode.Space);
				
				Check(
					State.Editor.ZoomMode == mVoxelZoom.tZoomMode.Pixel && State.Editor.RenderEnv.PatternScale == 1,
					"Held Space must use smooth pixel zoom."
				);
				
				Zoom = State.ViewZoom;
				Wheel(1);
				Check(State.ViewZoom > Zoom, "Wheel must zoom without Ctrl.");
				Key(SDL.Keycode.Space, aDown: false);
				
				Check(
					State.Editor.ZoomMode == mVoxelZoom.tZoomMode.Voxel && State.HeldScaling == null,
					"Releasing Space must restore voxel zoom."
				);
				
				Key(SDL.Keycode.F, SDL.Keymod.LCtrl);
				Draw();
				
				Check(
					State.WorkspaceTab == mVoxelWorkspace.tTab.Document
					&& State.References.ShowDock
					&& aContext.State.Focus == new tUIId("dock-filter"),
					"Ctrl+F in the voxel editor must open and focus the reference item search."
				);
				
				var Tool = State.Editor.EditMode;
				Key((SDL.Keycode)'3');
				Check(State.Editor.EditMode == Tool, "Text input must have priority over tool hotkeys.");
				Key(SDL.Keycode.Space);
				
				Check(
					!State.Editor.ShowSmoothing && State.HeldScaling == null,
					"Space in a text field must not activate smoothing or change zoom."
				);
				
				Key(SDL.Keycode.Space, aDown: false);
				Key(SDL.Keycode.Escape);
				mVoxelDocuments.Activate(State, State.ActiveDocument);
				Draw();
				Key(SDL.Keycode.Home);
				Key(SDL.Keycode.Home, SDL.Keymod.LCtrl);
				Mods();
				
				if (aScreenshots != null)
				{
					Capture("shortcuts-voxel-" + Native);
				}
				
				var Scene = new mVoxelSceneEditor.tSceneState
				{
					NeedsFit = false,
					Center = V3(4),
					Zoom = 1,
					GridStep = 32,
					Data = new()
					{
						Assets = ["cube"],
						VoxelsPerMeter = 32,
						GridStep = 8,
						RoomHeight = 96,
						StoreyHeight = 104,
						Instances = [new(), new() { Position = [16, 0, 0] }],
					},
				};
				
				mVoxelDocuments.Add(State, mVoxelSprite.Create(1), Path.Combine(Folder, "scene.venv"), Scene);
				Draw();
				H = Hit(0);
				Click(H);
				
				Check(
					Scene.Selected == 0 && mVoxelSceneEditor.SelectedIndices(Scene).SequenceEqual(new[] { 0 }),
					"Plain scene click must select an object."
				);
				
				H = Hit(1);
				Click(H, SDL.Keymod.LCtrl);
				
				Check(
					mVoxelSceneEditor.SelectedIndices(Scene).SequenceEqual(new[] { 0, 1 }) && State.History.Index == 0,
					"Multiple selection click must add to selection without editing history."
				);
				
				var MultiBoxes = State.Pixels.Select(a => a == unchecked((tInt32)0xffe5b83c)).ToArray();
				
				if (Native)
				{
					var Renderer = State.Editor.RenderEnv.Renderer;
					State.Editor.RenderEnv.Renderer = null;
					Draw();
					
					Check(
						MultiBoxes.SequenceEqual(State.Pixels.Select(a => a == unchecked((tInt32)0xffe5b83c))),
						"Software/GPU multi-selection outlines differ."
					);
					
					State.Editor.RenderEnv.Renderer = Renderer;
					Draw();
				}
				
				mVoxelSceneEditor.Select(State, 0);
				Draw();
				var FirstBox = State.Pixels.Select(a => a == unchecked((tInt32)0xffe5b83c)).ToArray();
				mVoxelSceneEditor.Select(State, 1);
				Draw();
				var SecondBox = State.Pixels.Select(a => a == unchecked((tInt32)0xffe5b83c)).ToArray();
				
				Check(
					FirstBox.Any(a => a) && SecondBox.Any(a => a)
					&& MultiBoxes.SequenceEqual(FirstBox.Zip(SecondBox, (a, b) => a || b)),
					"Multi-selection must draw each object's own box, matching its single-selection outline."
				);
				
				mVoxelSceneEditor.ToggleSelection(State, 0);
				Draw();
				
				Check(
					State.Editor.Revision == 0 && State.History.Index == 0 && State.History.Pending == null,
					"Selection outlines must not change document history."
				);
				
				if (aScreenshots != null)
				{
					Capture("shortcuts-multiselect-" + Native);
				}
				
				Click(H, SDL.Keymod.LCtrl);
				
				Check(
					mVoxelSceneEditor.SelectedIndices(Scene).SequenceEqual(new[] { 0 }),
					"Multiple selection click must remove from selection."
				);
				
				CheckLightDrag();
				
				H = Hit(1);
				mVoxelSceneEditor.Select(State, 0);
				Click(H, SDL.Keymod.LCtrl);
				mVoxelMouseTools.Select(State, mVoxelMouseTools.tMode.Move);
				Wheel(1, SDL.Keymod.LShift);
				
				Check(
					Scene.Data.Instances.All(a => a.Position[2] == 8) && State.History.Index == 1,
					"Shift+wheel with Move must raise the whole selection by the fine grid step."
				);
				
				Key(SDL.Keycode.Z, SDL.Keymod.LCtrl);
				Check(Scene.Data.Instances.All(a => a.Position[2] == 0), "Undo must restore all selected objects.");
				var Positions = Scene.Data.Instances.Select(a => (tInt32[])a.Position.Clone()).ToArray();
				var Center = Scene.Center;
				var Revision = State.Editor.Revision;
				Key(SDL.Keycode.Right);
				var Delta = Scene.Center - Center;
				Key(SDL.Keycode.Left);
				
				Check(
					Scene.Center == Center
					&& Delta != V3()
					&& Scene.Data.Instances.Select((a, i) => a.Position.SequenceEqual(Positions[i])).All(a => a)
					&& State.Editor.Revision == Revision,
					"Arrows must move the view without moving objects."
				);
				
				Key(SDL.Keycode.Right, SDL.Keymod.LShift);
				Check((Scene.Center - Center).Abs().Max() == 8, "Shift+arrows must use the fine step.");
				Key(SDL.Keycode.Left, SDL.Keymod.LShift);
				Key(SDL.Keycode.Right, SDL.Keymod.LCtrl);
				
				Check(
					Scene.Data.Instances.All(a => a.Rotation == 1),
					"Ctrl+Right must yaw the selection by 90 degrees."
				);
				
				Key(SDL.Keycode.Left, SDL.Keymod.LCtrl);
				Check(Scene.Data.Instances.All(a => a.Rotation == 0), "Ctrl+Left must reverse yaw.");
				Key(SDL.Keycode.Up, SDL.Keymod.LCtrl);
				Check(Scene.Data.Instances.All(a => a.Tilt != 0), "Ctrl+Up must tip the items in 3D.");
				var RoundTrip = mVoxelEnvironmentJNI.Parse(mVoxelEnvironmentJNI.Format(Scene.Data), "tilt-test");
				
				Check(
					RoundTrip
					.Instances.Select(mVoxelEnvironment.Orientation)
					.SequenceEqual(Scene.Data.Instances.Select(mVoxelEnvironment.Orientation)),
					"Scene persistence must retain every tilt."
				);
				
				Key(SDL.Keycode.Down, SDL.Keymod.LCtrl);
				Check(Scene.Data.Instances.All(a => a.Tilt == 0 && a.Rotation == 0), "Ctrl+Down must reverse the tip.");
				var Base = Scene.BaseHeight;
				Center = Scene.Center;
				Revision = State.Editor.Revision;
				Key(SDL.Keycode.Pageup);
				
				Check(
					Scene.Center.Z == Center.Z + 104 && Scene.BaseHeight == Base && State.Editor.Revision == Revision,
					"PageUp must navigate the view to the next floor."
				);
				
				Key(SDL.Keycode.Pagedown);
				Key(SDL.Keycode.Pageup, SDL.Keymod.LCtrl);
				
				Check(
					Scene.BaseHeight == Base + 104 && State.Editor.Revision == Revision,
					"Ctrl+PageUp must move the placement floor without editing history."
				);
				
				Key(SDL.Keycode.Pagedown, SDL.Keymod.LCtrl);
				Key(SDL.Keycode.Home);
				Mods();
				mVoxelMouseTools.Select(State, mVoxelMouseTools.tMode.Edit);
				mVoxelSceneEditor.Select(State, 0);
				mVoxelNavigation.Frame(State);
				Draw();
				Check(Scene.Center != V3() && State.Scene == Scene, "Fit must center the selected object without opening a tab.");
				H = Hit(0);
				Click(H, aClicks: 2);
				Check(State.Scene == null && State.Documents.Count == 2, "Double click with Select must open the object tab.");

				mVoxelDocuments.Activate(State, 1);
				Draw();
				mVoxelSceneEditor.Select(State, 0);
				mVoxelMouseTools.Select(State, mVoxelMouseTools.tMode.Move);
				H = Hit(0);
				Mods();
				Button(H, true);
				var End = H + (V3(32, 0, 0) * State.Editor.RenderEnv.Camera.M).XY();
				Motion(End);
				Button(End, false);
				
				Check(
					Scene.Data.Instances[0].Position.SequenceEqual(new[] { 32, 0, 0 })
					&& Scene.Data.Instances.Count == 2,
					$"The Move tool must move without duplicating. pos={tText.Join(',', Scene.Data.Instances[0].Position)}, count={Scene.Data.Instances.Count}, pointer={State.Pointer.Kind}"
				);
				
				Key(SDL.Keycode.Z, SDL.Keymod.LCtrl);
				Draw();
				H = Hit(0);
				Mods(SDL.Keymod.LShift);
				Button(H, true);
				End = H + (V3(8, 0, 0) * State.Editor.RenderEnv.Camera.M).XY();
				Motion(End);
				Button(End, false);
				
				Check(
					Scene.Data.Instances[0].Position.SequenceEqual(new[] { 8, 0, 0 }),
					"Shift+drag must temporarily use the fine grid."
				);
				
				Key(SDL.Keycode.Z, SDL.Keymod.LCtrl);
				Draw();
				H = Hit(0);
				Mods();
				Button(H, true);
				End = H + (V3(32, 0, 0) * State.Editor.RenderEnv.Camera.M).XY();
				Motion(End);
				Key(SDL.Keycode.Escape);
				Button(End, false);
				
				Check(
					Scene.Data.Instances[0].Position.SequenceEqual(new[] { 0, 0, 0 }) && Scene.Selected == 0 && State.History.Pending == null,
					"Escape must cancel the move and keep the selection."
				);
				
				Draw();
				H = Hit(0);
				mVoxelMouseTools.Select(State, mVoxelMouseTools.tMode.Rotate);
				Mods();
				Button(H, true);
				Motion(H + V2(80, 0));
				Button(H + V2(80, 0), false);
				
				Check(
					Scene.Data.Instances.Count == 2 && Scene.Data.Instances[0].Rotation != 0,
					"The Turn / tilt tool must rotate without deleting."
				);
				
				Key(SDL.Keycode.Z, SDL.Keymod.LCtrl);
				Draw();
				H = Hit(0);
				Click(H, aButton: 3);
				Check(Scene.Data.Instances.Count == 2, "Right click must preserve scene objects.");
				Draw();
				mVoxelSceneEditor.Select(State, 0);
				mVoxelSceneEditor.ToggleSelection(State, 1);
				Key(SDL.Keycode.Delete);
				Check(Scene.Data.Instances.Count == 0, "Delete must remove all selected objects.");
				Key(SDL.Keycode.Z, SDL.Keymod.LCtrl);
				Check(Scene.Data.Instances.Count == 2, "Undo must restore all removed items.");
				
				if (aScreenshots != null)
				{
					Mods();
					Capture("shortcuts-scene-" + Native);
				}
				
				// Save all includes inactive documents and retains the starting tab.
				mVoxelSceneEditor.Select(State, 0);
				Key(SDL.Keycode.Right, SDL.Keymod.LCtrl);
				mVoxelDocuments.Activate(State, 0);
				Draw();
				mVoxelHistory.Begin(State);
				State.Editor.TargetBlock[0, 0, 0] = RGB(1, 4, 2);
				mVoxelHistory.Commit(State);
				Draw();
				Key(SDL.Keycode.S, SDL.Keymod.LCtrl | SDL.Keymod.LShift);
				
				Check(
					State.ActiveDocument == 0
					&& State.Documents.All(a => a.Editor.Revision == a.SavedRevision)
					&& File.Exists(Path.Combine(Folder, "scene.venv"))
					&& mVoxelEnvironment.Load(Path.Combine(Folder, "scene.venv")).Instances[0].Rotation == 1,
					"Ctrl+Shift+S must save all changed documents and restore the active tab."
				);
				
				Key(SDL.Keycode.F4, SDL.Keymod.LCtrl);
				
				Check(
					State.Documents.Count == 1 && State.Scene != null,
					"Ctrl+F4 must close the current document tab."
				);
				
				mVoxelDocuments.Add(State, mVoxelSprite.Create(4), null);
				mVoxelHistory.Begin(State);
				State.Editor.TargetBlock[0, 0, 0] = RGB(4, 1, 2);
				mVoxelHistory.Commit(State);
				Draw();
				var FirstUnnamed = State.ActiveDocument;
				mVoxelDocuments.Add(State, mVoxelSprite.Create(4), null);
				mVoxelHistory.Begin(State);
				State.Editor.TargetBlock[1, 1, 1] = RGB(1, 2, 4);
				mVoxelHistory.Commit(State);
				Draw();
				var LastUnnamed = State.ActiveDocument;
				Key(SDL.Keycode.S, SDL.Keymod.LCtrl | SDL.Keymod.LShift);
				
				Check(
					State.ActiveDocument == FirstUnnamed && State.File.Dialog == mVoxelEditorFiles.tDialog.SaveAs,
					"Save all must ask for the first unnamed document."
				);
				
				aContext.QueueUIAutomationRequest(
					new(new("file-name"), mUIAutomationShared.tAction.SetValue, "unnamed-first-" + Native)
				);
				
				Draw();
				
				aContext.QueueUIAutomationRequest(
					new(new("file-save-confirm"), mUIAutomationShared.tAction.Invoke, null)
				);
				
				Draw();
				Draw();
				
				Check(
					State.ActiveDocument == LastUnnamed
					&& State.File.Dialog == mVoxelEditorFiles.tDialog.SaveAs
					&& State.Documents[FirstUnnamed].Path != null,
					"Save all must continue to the next unnamed document after saving."
				);
				
				Key(SDL.Keycode.Escape);
				
				Check(
					State.File.SaveAll == null
					&& State.File.Dialog == mVoxelEditorFiles.tDialog.None
					&& State.File.Path == null
					&& mVoxelEditorFiles.IsDirty(State),
					"Cancelling Save all must retain the remaining unnamed edits."
				);
				
				mVoxelWorkspace.Show(State, mVoxelWorkspace.tTab.Settings);
				Draw();
				Key(SDL.Keycode.F, SDL.Keymod.LCtrl);
				Draw();
				
				Check(
					State.WorkspaceTab == mVoxelWorkspace.tTab.Library
					&& aContext.State.Focus == new tUIId("library-item-filter"),
					"Ctrl+F from settings must focus the item search in the plus tab."
				);

				void Capture(tText aName)
				{
					Directory.CreateDirectory(aScreenshots!);
					SDL.GetCurrentRenderOutputSize(aContext.Renderer, out var W, out var HH);
					
					var Target = SDL.CreateTexture(
						aContext.Renderer,
						SDL.PixelFormat.ARGB8888,
						SDL.TextureAccess.Target,
						W,
						HH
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
		
		void Check(tBool aValue, tText aMessage)
		{
			if (!aValue)
			{
				throw new Exception(aMessage);
			}
			
			Checks++;
		}
	}
}