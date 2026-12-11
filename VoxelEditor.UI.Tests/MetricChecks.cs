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

internal static class MetricChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext)
	{
		var Checks = 0;
		var Scratch = Path.Combine(Path.GetTempPath(), "VoxelMetric-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Scratch);

		try
		{
			foreach (var Edge in new[] { 8, 32, 128 })
			{
				var Voxels = mVoxelSprite.Create(Edge);
				var Min = Edge == 128 ? 32 : 0;
				var Width = Edge == 128 ? 32 : Edge;

				for (var Z = 0; Z < (Edge == 32 ? 8 : Edge); Z += 1)
				{
					for (var Y = Min; Y < Min + Width; Y += 1)
					{
						for (var X = Min; X < Min + Width; X += 1)
						{
							Voxels[X, Y, Z] = RGB(3, 3, 3);
						}
					}
				}

				mVoxelSprite.Save(
					Path.Combine(Scratch, $"m{Edge}_Fixture[{(Edge == 8 ? "mini" : "haus")}].van"),
					Voxels
				);
			}

			var ScenePath = Path.Combine(Scratch, "metric.venv");
			
			mVoxelEnvironment.Save(
				ScenePath,
				new()
				{
					VoxelsPerMeter = 32,
					GridStep = 8,
					RoomHeight = 128,
					StoreyHeight = 128,
					Assets = ["m32"],
					Instances = [new() { AssetIndex = 0, Position = [0, 0, 0] }],
				}
			);

			foreach (var Gpu in new[] { false, true })
			{
				using var State = new tWindowState
				{
					ShowView = true,
					ShowLighting = true,
					ShowDebug = true,
					ShowObjects = true,
					ShowColorDefaults = true,
					Editor = mVoxelEditor.Create(V2(976, 768), 1),
				};
				
				State.File.AssetsDirectory = Scratch;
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

				(tReal32 X, tReal32 Y) AtPixel(tV2 aPoint)
				{
					return CanvasInput.At(aContext, State, aPoint);
				}

				(tReal32 X, tReal32 Y) Card(tText aId)
				{
					Invoke("panel-Assets");
					
					if (!aContext.State.ElementRectsPrev.ContainsKey(new("dock-image-" + aId)))
					{
						State.Dock.Scroll = State.Dock.ScrollMax;
						Draw();
					}
					
					if (!aContext.State.ElementRectsPrev.ContainsKey(new("dock-image-" + aId)))
					{
						State.Dock.Scroll = 0;
						Draw();
					}
					
					var R = aContext
					.State.ElementRectsPrev[new("dock-image-" + aId)]
					.Intersect(aContext.State.ElementRectsPrev[new("dock-grid")]);
					
					if (R.Size.Y <= 1)
					{
						var Image = aContext.State.ElementRectsPrev[new("dock-image-" + aId)];
						var Grid = aContext.State.ElementRectsPrev[new("dock-grid")];
						State.Dock.Scroll = Math.Clamp(State.Dock.Scroll + Image.Pos.Y - Grid.Pos.Y, 0, State.Dock.ScrollMax);
						Draw();
						R = aContext.State.ElementRectsPrev[new("dock-image-" + aId)].Intersect(aContext.State.ElementRectsPrev[new("dock-grid")]);
					}
					
					Check(R.Size.Y > 1, "The target dock preview must be visible before starting a drag.");
					
					return (R.Pos.X + R.Size.X / 2, R.Pos.Y + R.Size.Y / 2);
				}

				void Button(tBool aDown, (tReal32 X, tReal32 Y) aPos, tNat8 aClicks = 1)
				{
					SDL.RenderCoordinatesToWindow(aContext.Renderer, aPos.X, aPos.Y, out var X, out var Y);
					
					var E = new SDL.Event
					{
						Type = (tNat32)(aDown ? SDL.EventType.MouseButtonDown : SDL.EventType.MouseButtonUp),
					};
					
					E.Button.Button = 1;
					E.Button.X = X;
					E.Button.Y = Y;
					E.Button.Clicks = aClicks;
					State.Events.Enqueue(E);
				}

				void Motion((tReal32 X, tReal32 Y) aPos)
				{
					SDL.RenderCoordinatesToWindow(aContext.Renderer, aPos.X, aPos.Y, out var X, out var Y);
					var E = new SDL.Event { Type = (tNat32)SDL.EventType.MouseMotion };
					E.Motion.X = X;
					E.Motion.Y = Y;
					State.Events.Enqueue(E);
				}

				void Key(tBool aDown, SDL.Keycode aKey, SDL.Keymod aMods = SDL.Keymod.None)
				{
					var E = new SDL.Event { Type = (tNat32)(aDown ? SDL.EventType.KeyDown : SDL.EventType.KeyUp) };
					E.Key.Key = aKey;
					E.Key.Mod = aMods;
					State.Events.Enqueue(E);
				}

				tV2 PickPoint(tInt32 aInstance)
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

					throw new Exception("Metric fixture instance is not visible.");
				}

				void Reset()
				{
					State.Scene!.Data.Instances = [new() { AssetIndex = 0, Position = [0, 0, 0] }];
					State.Scene.PlaceMode = false;
					State.Scene.Selected = -1;
					State.Scene.AssetId = "m32";
					State.Scene.GridStep = 0;
					State.Scene.Center = V3(16, 16, 4);
					State.Scene.Zoom = 1;
					State.ShiftDown = State.ControlDown = State.AltDown = false;
					Draw();
				}

				void Drag(tInt32 aDelta, SDL.Keymod aMods = SDL.Keymod.None, tBool aEscape = false, tBool aMidCtrl = false)
				{
					mVoxelMouseTools.Select(State, mVoxelMouseTools.tMode.Move);
					State.Scene!.GridStep = State.Scene.Metrics.Meter;
					var Point = PickPoint(0);
					var Start = AtPixel(Point);
					Key(true, SDL.Keycode.LAlt, aMods);
					Button(true, Start);
					var End = AtPixel(Point + (V3(aDelta, 0, 0) * State.Editor.RenderEnv.Camera.M).XY());
					Motion(End);
					
					if (aMidCtrl)
					{
						Key(true, SDL.Keycode.LCtrl, SDL.Keymod.LCtrl);
					}
					
					if (aEscape)
					{
						Key(true, SDL.Keycode.Escape, aMods);
					}
					
					Button(false, End);
					Draw();
					Key(false, SDL.Keycode.LAlt);
					Key(false, SDL.Keycode.LShift);
					Key(false, SDL.Keycode.LCtrl);
					Draw();
				}

				Draw();
				
				if (Gpu)
				{
					Invoke("renderer-toggle");
					Check(State.Editor.RenderEnv.Renderer != null, "Metric checks require OpenGL.");
				}
				
				mVoxelEditorFiles.Request(State, aContext, mVoxelEditorFiles.tAction.Open);
				Draw();
				Set("file-name", "metric.venv");
				Invoke("file-open-confirm");
				Reset();
				mVoxelSceneEditor.Select(State, 0);
				var Camera = State.Editor.RenderEnv.Dir;
				var Angle = State.Editor.RenderEnv.Angle;
				var RotationRevision = State.Editor.Revision;
				var Ctrl = mUIInput.tSnapshot.Empty with { KeysDown = ImmutableHashSet.Create(SDL.Keycode.LCtrl) };
				Invoke("scene-rotate", Ctrl);
				
				Check(
					State.Scene!.Data.Instances[0].Rotation == 1
					&& State.Scene.Rotation == 1
					&& State.Editor.RenderEnv.Dir == Camera
					&& State.Editor.RenderEnv.Angle == Angle
					&& State.Editor.Revision == RotationRevision + 1,
					"Ctrl + the rotation button must turn the selected instance by 90 degrees immediately, including the first Ctrl frame."
				);
				
				Invoke("file-save");
				
				Check(
					mVoxelEnvironment.Load(ScenePath).Instances[0].Rotation == 1,
					"The button rotation was not saved with the instance."
				);
				
				Invoke(
					"scene-rotate-left",
					mUIInput.tSnapshot.Empty with
					{
						KeysDown = ImmutableHashSet.Create(SDL.Keycode.RCtrl),
					}
				);
				
				Invoke("scene-rotate-left", Ctrl);
				
				Check(
					State.Scene.Data.Instances[0].Rotation == 3
					&& State.Scene.Data.Instances[0].Position.SequenceEqual(new[] { 0, 0, 0 })
					&& State.Scene.Data.Instances.Count == 1,
					"Counterclockwise rotation must wrap to 320 degrees without moving or copying the instance."
				);
				
				State.Scene.Selected = -1;
				RotationRevision = State.Editor.Revision;
				Invoke("scene-rotate", Ctrl);
				
				Check(
					State.Editor.RenderEnv.Dir == Camera && State.Editor.Revision == RotationRevision,
					"Ctrl + rotation without a selection changed the camera or document."
				);
				
				State.ControlDown = true;
				
				Invoke(
					"camera-right",
					mUIInput.tSnapshot.Empty with
					{
						KeysReleased = ImmutableHashSet.Create(SDL.Keycode.LCtrl),
					}
				);
				
				Check(
					State.Editor.RenderEnv.Dir != Camera && State.Scene.Data.Instances[0].Rotation == 3,
					"Releasing Ctrl must restore camera rotation in the same frame."
				);
				
				Reset();
				Invoke("panel-Assets");
				
				Check(
					State.Dock.Assets.Length == 3 && aContext.State.ElementRectsPrev.ContainsKey(new("dock-item-m128")),
					"The right dock did not list all voxel sizes."
				);
				
				Set("dock-filter", "[mi");
				Draw(mUIInput.tSnapshot.Empty with { KeysPressed = ImmutableHashSet.Create(SDL.Keycode.Tab) });
				Draw();
				
				Check(
					State.Dock.Query == "[mini] "
					&& aContext.State.ElementRectsPrev.ContainsKey(new("dock-item-m8"))
					&& !aContext.State.ElementRectsPrev.ContainsKey(new("dock-item-m128")),
					"Dock tag completion/filtering failed."
				);
				
				Invoke("dock-clear");

				foreach (var Edge in new[] { 8, 32, 128 })
				{
					State.Scene!.AssetId = "m" + Edge;
					mVoxelSceneEditor.Reload(State);
					var Step = Edge == 8 ? 8 : 32;
					var Snapped = mVoxelSceneEditor.Snap(State, V3(17, -17, 17));
					
					Check(
						mVoxelSceneEditor.Grid(State) == Step
						&& Snapped == V3(Step == 8 ? 16 : 32, Step == 8 ? -16 : -32, Step == 8 ? 16 : 32),
						"Metric snap used the cube size instead of the asset grid."
					);
				}

				Reset();
				Drag(32);
				
				Check(
					State.Scene!.Data.Instances[0].Position.SequenceEqual(new[] { 32, 0, 0 }),
					"A normal drag did not snap to 32 voxels."
				);
				
				Reset();
				Drag(3, SDL.Keymod.LAlt);
				
				Check(
					State.Scene.Data.Instances[0].Position.SequenceEqual(new[] { 3, 0, 0 }),
					"Alt did not temporarily enable one-voxel movement."
				);

				Reset();
				Drag(32, aMidCtrl: true);
				Check(State.Scene.Data.Instances.Count == 1 && State.Scene.Data.Instances[0].Position.SequenceEqual(new[] { 32, 0, 0 }), "Pressing Ctrl during a move must not duplicate or deselect the dragged object.");

				Reset();
				var Revision = State.Editor.Revision;
				Drag(32, aEscape: true);
				
				Check(
					State.Scene.Data.Instances.Count == 1
					&& State.Scene.Data.Instances[0].Position.SequenceEqual(new[] { 0, 0, 0 })
					&& State.Scene.Selected == 0 && State.Editor.Revision == Revision,
					"Escape did not restore the starting transform and preserve the selection."
				);
				
				Reset();
				var Destination = AtPixel(State.Editor.Canvas.Size / 2 + V2(45, 0));
				Button(true, Card("m8"));
				Motion(Destination);
				Key(true, SDL.Keycode.Escape);
				Button(false, Destination);
				Draw();
				
				Check(
					State.Scene.Data.Instances.Count == 1 && State.Dock.DragId == "",
					"Releasing a cancelled dock drag placed an asset."
				);

				foreach (var Edge in new[] { 8, 128 })
				{
					Button(true, Card("m" + Edge));
					Motion(Destination);
					Button(false, Destination);
					Draw();
					var Added = State.Scene.Data.Instances[^1];
					var Step = Edge == 8 ? 8 : 32;
					
					Check(
						State.Scene.Data.Assets[Added.AssetIndex] == "m" + Edge
						&& Added.Position.All(a => a % Step == 0)
						&& State.Dock.DragId == "",
						$"Dock drop did not create a grid-aligned instance: expected=m{Edge}, actual={State.Scene.Data.Assets[Added.AssetIndex]}, position={tText.Join(',', Added.Position)}, drag={State.Dock.DragId}"
					);
				}

				Check(State.Scene.Data.Instances.Count == 3, "One dock drag placed more than one asset.");
				Reset();
				State.Scene.AssetId = "m128";
				mVoxelSceneEditor.Reload(State);
				State.Scene.Data.Assets.Add("m128");
				
				State.Scene.Data.Instances =
				[
					new() { AssetIndex = State.Scene.Data.Assets.IndexOf("m128"), Position = [0, 0, 0] },
				];
				
				State.Scene.NeedsFit = true;
				Draw();
				State.Scene.Selected = -1;
				State.Scene.ShadowMode = tShadowMode.Off;
				Draw();
				var Unshadowed = State.Pixels.ToArray();
				State.Scene.ShadowMode = tShadowMode.Hard;
				Draw();
				Check(!Unshadowed.SequenceEqual(State.Pixels), "Enabling shadows produced no visible result.");
				
				Check(
					State.Pixels.Count(a => a == unchecked((tInt32)0xffc4ccd3)) > 10,
					"A tall asset did not cast a ground shadow."
				);
				
				State.Scene.Center += V3(320, -320, 0);
				Draw();
				
				Check(
					State.Editor.Shadow.Deep.Cast<tInt16>().Any(a => a != tInt16.MaxValue),
					$"Panning moved the scene out of its shadow map: GPU={Gpu}, center={State.Scene.Center}, size={State.Editor.Shadow.Size}, offset={State.Editor.Shadow.Offset}, light={State.Editor.RenderEnv.LightDirection}."
				);
				
				State.Scene.NeedsFit = true;
				Draw();
				var SceneIndex = State.ActiveDocument;
				Button(true, Card("m128"), 2);
				Button(false, Card("m128"), 2);
				Draw();
				var SpriteSize = GetSpriteSize(V3(32, 32, 128), State.Editor.RenderEnv.Camera.M);
				
				Check(
					State.Scene == null
					&& State.Editor.TargetBlock.GetLength(0) == 128
					&& State.VoxelViewScale <= 1
					&& SpriteSize.X * State.DisplayZoom <= State.ViewportSize.X
					&& SpriteSize.Y * State.DisplayZoom <= State.ViewportSize.Y,
					"Dock double click did not open and fit a .van asset tab."
				);
				
				mVoxelDocuments.Activate(State, SceneIndex);
				Draw();
				State.Scene!.PlaceMode = false;
				mVoxelMouseTools.Select(State, mVoxelMouseTools.tMode.Edit);
				var N = State.Documents.Count;
				var Visible = AtPixel(PickPoint(0));
				Key(false, SDL.Keycode.LCtrl);
				Button(true, Visible, 2);
				Button(false, Visible, 2);
				Draw();
				
				Check(
					State.Scene == null && State.Editor.TargetBlock.GetLength(0) == 128 && State.Documents.Count == N,
					"Viewport double click did not reuse the asset tab."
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