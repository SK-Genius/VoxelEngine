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

internal static class UndoChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext)
	{
		var Checks = 0;
		var Scratch = Path.Combine(Path.GetTempPath(), "VoxelUndo-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Scratch);

		try
		{
			foreach (var Gpu in new[] { false, true })
			{
				var Folder = Path.Combine(Scratch, Gpu ? "GPU" : "CPU");
				Directory.CreateDirectory(Folder);
				mVoxelSprite.Save(Path.Combine(Folder, "small_Empty[test].vxx"), mVoxelSprite.Create(8));
				var Solid = mVoxelSprite.Create(32);
				
				for (var X = 0; X < 8; X += 1)
				{
					for (var Y = 0; Y < 8; Y += 1)
					{
						for (var Z = 0; Z < 8; Z += 1)
						{
							Solid[X, Y, Z] = RGB(2, 3, 1);
						}
					}
				}
				
				mVoxelSprite.Save(Path.Combine(Folder, "cube_Solid[test].vxx"), Solid);
				
				var Fixture = new mVoxelEnvironment.tEnvironment
				{
					VoxelsPerMeter = 32,
					GridStep = 8,
					RoomHeight = 96,
					StoreyHeight = 96,
					Assets = ["cube"],
					Instances = [new() { AssetIndex = 0, Position = [0, 0, 0] }],
				};
				
				mVoxelEnvironment.Save(Path.Combine(Folder, "scene.venv"), Fixture);
				mVoxelEnvironment.Save(Path.Combine(Folder, "drag.venv"), Fixture);
				
				using var State = new tWindowState
				{
					ShowView = true,
					ShowLighting = true,
					ShowDebug = true,
					ShowObjects = true,
					ShowColorDefaults = true,
					Editor = mVoxelEditor.Create(V2(976, 768), 1),
				};
				
				State.File.AssetsDirectory = Folder;
				State.Editor.MousePos = V2(-1);
				SetIsometricView(State);
				
				void Draw(mUIInput.tSnapshot? aInput = null)
				{
					mVoxelEditorUI.Draw(State, aContext, aInput ?? mUIInput.tSnapshot.Empty);
					NativeCapture.Read(State);
				}
				
				void Invoke(tText aId, mUIInput.tSnapshot? aInput = null)
				{
					if (EditorTestCommands.TryInvoke(State, aContext, aId, () => Draw(aInput))) { return; }
					aContext.QueueUIAutomationRequest(new(new(aId), mUIAutomationShared.tAction.Invoke, null));
					Draw(aInput);
				}
				
				void Set(tText aId, tText aValue)
				{
					aContext.QueueUIAutomationRequest(new(new(aId), mUIAutomationShared.tAction.SetValue, aValue));
					Draw();
				}
				
				void Open(tText aName)
				{
					Invoke("file-open");
					Set("file-name", aName);
					Invoke("file-open-confirm");
				}

				void Key(SDL.Keycode aKey, SDL.Keymod aMods = SDL.Keymod.LCtrl, tBool aRepeat = false)
				{
					var E = new SDL.Event { Type = (tNat32)SDL.EventType.KeyDown };
					E.Key.Key = aKey;
					E.Key.Mod = aMods;
					E.Key.Repeat = aRepeat;
					State.Events.Enqueue(E);
					Draw();
					
					if (aKey == SDL.Keycode.Z)
					{
						E.Type = (tNat32)SDL.EventType.KeyUp;
						E.Key.Mod = SDL.Keymod.None;
						State.Events.Enqueue(E);
						Draw();
					}
				}

				(tReal32 X, tReal32 Y) At(tV2 aPixel)
				{
					return CanvasInput.At(aContext, State, aPixel);
				}

				void Button(tBool aDown, (tReal32 X, tReal32 Y) aPos, tNat8 aButton = 1)
				{
					State.ControlDown = aButton == 1;
					SDL.RenderCoordinatesToWindow(aContext.Renderer, aPos.X, aPos.Y, out var X, out var Y);
					
					var E = new SDL.Event
					{
						Type = (tNat32)(aDown ? SDL.EventType.MouseButtonDown : SDL.EventType.MouseButtonUp),
					};
					
					E.Button.Button = aButton;
					E.Button.X = X;
					E.Button.Y = Y;
					State.Events.Enqueue(E);
				}

				void Motion((tReal32 X, tReal32 Y) aPos)
				{
					SDL.RenderCoordinatesToWindow(aContext.Renderer, aPos.X, aPos.Y, out var X, out var Y);
					var E = new SDL.Event { Type = (tNat32)SDL.EventType.MouseMotion };
					E.Motion.X = X;
					E.Motion.Y = Y;
					State.Events.Enqueue(E);
					Draw();
				}

				void Click(tNat8 aButton)
				{
					if (aButton == 3)
					{
						Invoke("edit-mode-Erase");
					}
					
					var P = At(State.Editor.Canvas.Size / 2);
					Button(true, P);
					Button(false, P);
					Draw();
					
					if (aButton == 3)
					{
						Invoke("edit-mode-Build");
					}
				}
				
				tNat8[] Voxels() => State.Editor.TargetBlock.Cast<tColor>().Select(a => a.Value).ToArray();

				tV2 Pick(tInt32 aInstance)
				{
					for (var Y = 0; Y < State.Editor.Canvas.Size.Y; Y += 1)
					{
						for (var X = 0; X < State.Editor.Canvas.Size.X; X += 1)
						{
							if (
								State.Editor.Canvas.Color[X, Y].Value != 0
								&& mVoxelSceneEditor.Pick(State, V2(X, Y)) == aInstance
							)
							{
								return V2(X, Y);
							}
						}
					}
					
					throw new Exception("Undo fixture is outside the viewport.");
				}

				Draw();
				
				if (Gpu)
				{
					Invoke("renderer-toggle");
					Check(State.Editor.RenderEnv.Renderer != null, "Undo checks require OpenGL.");
				}
				
				Open("small_Empty[test].vxx");
				var VoxelTab = State.ActiveDocument;
				Invoke("edit-undo");
				Invoke("edit-redo");
				Click(3);
				
				Check(
					!State.History.CanUndo && !State.History.CanRedo && !mVoxelEditorFiles.IsDirty(State),
					"An empty/no-op edit created history or marked the document dirty."
				);
				
				State.Editor.SelectedColor = RGB(4, 1, 2);
				Click(1);
				var Painted = Voxels();
				
				Check(
					Painted.Any(a => a != 0) && State.History.Index == 1,
					"Painting a voxel did not create an undo step."
				);
				
				Invoke("edit-undo");
				
				Check(
					Voxels().All(a => a == 0)
					&& !mVoxelEditorFiles.IsDirty(State)
					&& State.History.CanRedo
					&& State
					.Thumbnails.GetCurrent(aContext.Renderer, State.Editor.TargetBlock, State.Editor.Revision)
					.Empty,
					"Undo did not restore the empty sprite, its clean state and thumbnail."
				);
				
				Key(SDL.Keycode.Z, SDL.Keymod.LCtrl | SDL.Keymod.LShift);
				
				Check(
					Voxels().SequenceEqual(Painted) && mVoxelEditorFiles.IsDirty(State),
					"Ctrl+Shift+Z did not redo the byte-exact voxel edit."
				);
				
				Invoke("file-save");
				var SavedRevision = State.Editor.Revision;
				Click(3);
				Key(SDL.Keycode.Z);
				
				Check(
					Voxels().SequenceEqual(Painted) && !mVoxelEditorFiles.IsDirty(State),
					"Undoing deletion did not return to the saved state."
				);
				
				Key(SDL.Keycode.Z, SDL.Keymod.LCtrl | SDL.Keymod.LShift);
				
				Check(
					!Voxels().SequenceEqual(Painted) && mVoxelEditorFiles.IsDirty(State),
					"Ctrl+Shift+Z did not redo deletion."
				);
				
				Key(SDL.Keycode.Z);
				Key(SDL.Keycode.Z);
				Check(Voxels().All(a => a == 0), "Multiple undo steps did not reach the original voxel state.");
				State.Editor.SelectedColor = RGB(1, 4, 2);
				Click(1);
				var Branch = Voxels();
				
				Check(
					!State.History.CanRedo
					&& State.Editor.Revision > SavedRevision
					&& mVoxelEditorFiles.IsDirty(State)
					&& !Branch.SequenceEqual(Painted),
					"A new edit after Undo reused the saved revision or retained the abandoned redo branch."
				);
				
				Invoke("file-save");
				Key(SDL.Keycode.Z);
				Check(mVoxelEditorFiles.IsDirty(State), "Undo after Save was incorrectly clean.");
				Key(SDL.Keycode.Z, SDL.Keymod.LCtrl | SDL.Keymod.LShift);
				
				Check(
					!mVoxelEditorFiles.IsDirty(State) && Voxels().SequenceEqual(Branch),
					"Redo did not restore the saved branch."
				);
				
				var VoxelSteps = State.History.Index;
				var Camera = State.Editor.RenderEnv.Dir;
				Invoke("camera-right");
				Invoke("light-left");
				
				Check(
					State.History.Index == VoxelSteps && State.Editor.RenderEnv.Dir != Camera,
					"View controls entered the document history."
				);
				
				Key(SDL.Keycode.Z, aRepeat: true);
				Check(State.History.Index == VoxelSteps, "Key repeat unexpectedly repeated the undo shortcut.");
				Invoke("file-new");
				Key(SDL.Keycode.Z);
				
				Check(
					State.File.Dialog == mVoxelEditorFiles.tDialog.New && State.History.Index == VoxelSteps,
					"Undo changed a document beneath a modal dialog."
				);
				
				Invoke("file-cancel");
				Open("scene.venv");
				var SceneTab = State.ActiveDocument;
				
				Check(
					!State.History.CanUndo && !State.History.CanRedo,
					"A newly opened scene inherited another tab's history."
				);
				
				DockInput.Drag(State, aContext, "small", () => Draw(), V3(8, 16, 0));
				
				Check(
					State.Scene!.Data.Instances.Count == 2 && State.Scene.Data.Assets.Count == 2,
					"Scene setup did not place the second asset."
				);
				
				Key(SDL.Keycode.Z);
				
				Check(
					State.Scene.Data.Instances.Count == 1
					&& State.Scene.Data.Assets.SequenceEqual(new[] { "cube" })
					&& !mVoxelEditorFiles.IsDirty(State),
					"Undo placement did not restore the ID table and original instances."
				);
				
				Invoke("edit-redo");
				
				Check(
					State.Scene.Data.Instances[1].Position.SequenceEqual(new[] { 8, 16, 0 })
					&& State.Scene.Data.Assets[State.Scene.Data.Instances[1].AssetIndex] == "small",
					$"Redo placement lost its reference/coordinates: {string.Join(",", State.Scene.Data.Instances[1].Position)}."
				);
				
				var Ctrl = mUIInput.tSnapshot.Empty with { KeysDown = ImmutableHashSet.Create(SDL.Keycode.LCtrl) };
				Invoke("scene-rotate", Ctrl);
				Key(SDL.Keycode.Z);
				Check(State.Scene.Data.Instances[1].Rotation == 0, "Undo did not revert object rotation.");
				Key(SDL.Keycode.Z, SDL.Keymod.LCtrl | SDL.Keymod.LShift);
				Check(State.Scene.Data.Instances[1].Rotation == 1, "Redo did not restore Ctrl rotation.");
				Set("scene-x", "64");
				Invoke("scene-apply");
				Key(SDL.Keycode.Z);
				var Steps = State.History.Index;
				Invoke("scene-apply");
				
				Check(
					State.Scene.Data.Instances[1].Position[0] == 8
					&& State.History.Index == Steps
					&& State.History.CanRedo,
					"An unchanged Apply consumed the redo branch."
				);
				
				Key(SDL.Keycode.Z, SDL.Keymod.LCtrl | SDL.Keymod.LShift);
				Check(State.Scene.Data.Instances[1].Position[0] == 64, "Redo did not reapply the placement fields.");
				Invoke("scene-remove");
				Key(SDL.Keycode.Z);
				
				Check(
					State.Scene.Data.Instances.Count == 2
					&& State.Scene.Selected == 1
					&& State.Scene.Data.Instances[1].Position[0] == 64
					&& State.Scene.Data.Instances[1].Rotation == 1,
					"Undo removal lost instance order, transform or selection."
				);
				
				Key(SDL.Keycode.Z, SDL.Keymod.LCtrl | SDL.Keymod.LShift);
				Check(State.Scene.Data.Instances.Count == 1, "Redo removal failed.");
				Invoke("file-save");
				Key(SDL.Keycode.Z);
				Check(mVoxelEditorFiles.IsDirty(State), "Undoing a saved scene change did not mark the scene dirty.");
				Key(SDL.Keycode.Z, SDL.Keymod.LCtrl | SDL.Keymod.LShift);
				Check(!mVoxelEditorFiles.IsDirty(State), "Redoing a saved scene change did not clear its dirty state.");
				Open("drag.venv");
				mVoxelMouseTools.Select(State, mVoxelMouseTools.tMode.Move);
				State.Scene!.Zoom = .5f;
				State.Scene.Center = V3(4);
				State.Scene.NeedsFit = false;
				State.ControlDown = false;
				Draw();
				var P = Pick(0);
				var Origin = At(P);
				Button(true, Origin);
				Draw();
				var Delta = (V3(32, 0, 0) * State.Editor.RenderEnv.Camera.M).XY();
				Motion(At(P + Delta));
				Motion(At(P + Delta * 2));
				Button(false, At(P + Delta * 2));
				Draw();
				
				Check(
					State.History.Index == 1 && State.Scene.Data.Instances[0].Position[0] == 64,
					$"A multi-frame drag must create exactly one undo step: index={State.History.Index}, x={State.Scene.Data.Instances[0].Position[0]}, count={State.Scene.Data.Instances.Count}."
				);
				
				Key(SDL.Keycode.Z);
				
				Check(
					State.Scene.Data.Instances[0].Position.SequenceEqual(new[] { 0, 0, 0 }),
					"Undo drag did not restore its original position."
				);
				
				Key(SDL.Keycode.Z, SDL.Keymod.LCtrl | SDL.Keymod.LShift);
				Check(State.Scene.Data.Instances[0].Position[0] == 64, "Redo drag restored an intermediate position.");
				State.Scene.Center = V3(64, 0, 4);
				Draw();
				Key(SDL.Keycode.LCtrl);
				P = Pick(0);
				Button(true, At(P));
				Draw();
				Motion(At(P + Delta));
				Motion(At(P + Delta * 2));
				Button(false, At(P + Delta * 2));
				Draw();
				
				Check(
					State.History.Index == 2
					&& State.Scene.Data.Instances.Count == 1
					&& State.Scene.Data.Instances[0].Position[0] == 128,
					"A Ctrl drag must create one complete move action."
				);
				
				Key(SDL.Keycode.Z);
				
				Check(
					State.Scene.Data.Instances.Count == 1 && State.Scene.Data.Instances[0].Position[0] == 64,
					"Undo copy drag changed the original."
				);
				
				Steps = State.History.Index;
				var Revision = State.Editor.Revision;
				State.ControlDown = false;
				P = Pick(0);
				Button(true, At(P));
				Draw();
				Motion(At(P + Delta));
				State.Events.Enqueue(new SDL.Event { Type = (tNat32)SDL.EventType.WindowFocusLost });
				Draw();
				
				Check(
					State.History.Index == Steps
					&& State.History.CanRedo
					&& State.History.Pending == null
					&& State.Editor.Revision == Revision
					&& State.Scene.Data.Instances[0].Position[0] == 64,
					"Losing focus during a drag damaged history or the redo branch."
				);
				
				Key(SDL.Keycode.Z, SDL.Keymod.LCtrl | SDL.Keymod.LShift);
				
				Check(
					State.Scene.Data.Instances.Count == 1 && State.Scene.Data.Instances[0].Position[0] == 128,
					"Redo after cancelling a drag did not restore the move."
				);
				
				// Undo while a gesture is still running must finish that whole gesture,
				// then reverse it, without a later mouse release committing it again.
				var BeforeInterrupted = State.Scene.Data.Instances[0].Position.ToArray();
				State.ControlDown = false;
				P = Pick(0);
				Button(true, At(P));
				Draw();
				Motion(At(P + Delta));
				var AfterInterrupted = State.Scene.Data.Instances[0].Position.ToArray();
				Check(!AfterInterrupted.SequenceEqual(BeforeInterrupted), "Interrupted drag fixture did not move the object.");
				Key(SDL.Keycode.Z);
				Button(false, At(P + Delta));
				Draw();
				
				Check(
					State.Scene.Data.Instances[0].Position.SequenceEqual(BeforeInterrupted)
					&& !State.Scene.Dragging
					&& State.History.Pending == null,
					"Undo during an active drag left a pending edit."
				);
				
				Key(SDL.Keycode.Z, SDL.Keymod.LCtrl | SDL.Keymod.LShift);
				
				Check(
					State.Scene.Data.Instances[0].Position.SequenceEqual(AfterInterrupted),
					$"Redo could not restore an interrupted drag: x={State.Scene.Data.Instances[0].Position[0]}, history={State.History.Index}/{State.History.Changes.Count}, selection={State.Scene.Selected}."
				);
				
				var DragTab = State.ActiveDocument;
				mVoxelDocuments.Activate(State, VoxelTab);
				Draw();
				Key(SDL.Keycode.Z);
				Check(Voxels().All(a => a == 0), "Returning to a voxel tab lost its undo history.");
				mVoxelDocuments.Activate(State, DragTab);
				Draw();
				
				Check(
					State.Scene!.Data.Instances.Count == 1 && State.Scene.Data.Instances[0].Position.SequenceEqual(AfterInterrupted),
					"Undo in another tab altered the scene."
				);
				
				mVoxelDocuments.Activate(State, SceneTab);
				Draw();
				Check(!mVoxelEditorFiles.IsDirty(State), "Tab switching lost a scene's saved state.");
				mVoxelDocuments.Activate(State, VoxelTab);
				Draw();
				Key(SDL.Keycode.Z, SDL.Keymod.LCtrl | SDL.Keymod.LShift);
				
				Check(
					Voxels().SequenceEqual(Branch) && !mVoxelEditorFiles.IsDirty(State),
					"Returning to a voxel tab lost its redo or saved state."
				);
				
				Invoke("file-new");
				Invoke("file-size-128");
				Invoke("file-create");
				Click(1);
				var Large = Voxels();
				Invoke("edit-undo");
				
				Check(
					State.Editor.TargetBlock.GetLength(0) == 128 && Voxels().All(a => a == 0) && State.History.CanRedo,
					"Undo on a .vxx sprite changed its dimensions or lost its data."
				);
				
				Invoke("edit-redo");
				Check(Voxels().SequenceEqual(Large), "Redo on a .vxx sprite did not restore its voxel data.");
				
				for (var I = 0; I < 32; I++)
				{
					mVoxelHistory.Begin(State);
					State.Editor.TargetBlock[I, 0, 0].Value = (tNat8)(I + 1);
					mVoxelHistory.Commit(State);
				}
				
				Check(State.History.Changes.Count == 33 && State.History.Bytes < 128 * 1024, "Sparse edits in a 128 cube retained dense copies or lost undo steps.");
				var Root = State.History.Current!.VoxelSelection!.Original;
				for (var I = 0; I < 32; I++) { mVoxelHistory.Step(State); }
				Check(Voxels().SequenceEqual(Large) && Root.Get(31, 0, 0) == 32, "Undo mutated an immutable root or failed to restore sparse edits.");
				mVoxelHistory.Begin(State);
				mVoxelHistory.Commit(State);
				Check(State.History.CanRedo && State.History.Changes.Count == 33, "A no-op removed the redo branch.");
				mVoxelDocuments.Activate(State, DragTab);
				Draw();
				State.History = new();
				mVoxelSceneEditor.Select(State, 0);
				
				for (var I = 0; I < 132; I += 1)
				{
					mVoxelSceneEditor.RotateSelected(State, 1);
				}
				
				Check(State.History.Changes.Count == 128, "Long sessions did not bound retained undo steps.");
				
				for (var I = 0; I < 128; I += 1)
				{
					mVoxelHistory.Step(State);
				}
				
				Check(
					!State.History.CanUndo && State.History.CanRedo,
					"The bounded history did not retain a valid undo/redo boundary."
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
	}
}