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

internal static class ObjectRotationInputChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext)
	{
		var Checks = 0;
		var Folder = Path.Combine(Path.GetTempPath(), "VoxelGroupRotationInput-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);
		
		try
		{
			var Source = mVoxelSprite.Create(16);
			for (var Z = 0; Z < 8; Z++) for (var Y = 0; Y < 5; Y++) for (var X = 0; X < 8; X++) { if (X < 3 || Z < 3) { Source[X, Y, Z] = RGB(3, 2, 1); } }
			mVoxelSprite.Save(Path.Combine(Folder, "part_Item.vxx"), Source);
			
			var Child = new mVoxelEnvironment.tEnvironment
			{
				Assets = ["part"],
				Instances = [new() { Position = [-9, 0, 0] }, new() { Position = [9, 3, 2], Rotation = 1 }, new() { AssetIndex = -1, Position = [2, -7, 12], Light = new() { Shadows = mPointLighting.tShadowMode.VoxelSpace } }],
			};
			
			mVoxelEnvironment.Save(Path.Combine(Folder, "child_Child.vgrp"), Child);
			var GroupPath = Path.Combine(Folder, "group_Group.vgrp");
			mVoxelEnvironment.Save(GroupPath, new() { Assets = ["child"], Instances = [new() { Position = [3, -2, 1] }] });
			var GroupContents = File.ReadAllText(GroupPath);
			tSprite? Software = null;
			tInt32[]? SoftwarePixels = null;
			
			foreach (var Native in new[] { false, true })
			{
				using var State = new tWindowState { Editor = mVoxelEditor.Create(V2(720, 640), 1), UIRenderer = aContext.Renderer, ShowAssets = false };
				State.File.AssetsDirectory = Folder;
				SetIsometricView(State);
				var ScenePath = Path.Combine(Folder, "rotation.venv");
				
				mVoxelDocuments.Add(
					State,
					mVoxelSprite.Create(1),
					ScenePath,
					new()
					{
						Data = new() { Assets = ["group"], Instances = [new() { Position = [-2, 2, 1] }] },
						Center = V3(0, 0, 5),
						NeedsFit = false,
					}
				);
				
				if (Native) { ToggleRenderer(State); Check(State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer, State.RendererError); }
				void Draw(mUIInput.tSnapshot? Input = null) { mVoxelEditorUI.Draw(State, aContext, Input ?? mUIInput.tSnapshot.Empty); NativeCapture.Read(State); }
				
				void Key(SDL.Keycode Key, SDL.Keymod Mods = SDL.Keymod.None)
				{
					var E = new SDL.Event { Type = (tNat32)SDL.EventType.KeyDown };
					E.Key.Key = Key;
					E.Key.Mod = Mods;
					State.Events.Enqueue(E);
					Draw();
				}
				
				void Mouse(SDL.EventType Type, (tReal32 X, tReal32 Y) P)
				{
					SDL.RenderCoordinatesToWindow(aContext.Renderer, P.X, P.Y, out var X, out var Y);
					var E = new SDL.Event { Type = (tNat32)Type };
					
					if (Type == SDL.EventType.MouseMotion) { E.Motion.X = X; E.Motion.Y = Y; }
					else { E.Button.Button = 1; E.Button.X = X; E.Button.Y = Y; }
					
					State.Events.Enqueue(E);
					Draw();
				}
				
				(tReal32 X, tReal32 Y) Hit()
				{
					var Canvas = State.Editor.Canvas;
					
					for (var Y = Canvas.Size.Y / 4; Y < Canvas.Size.Y * 3 / 4; Y++) for (var X = Canvas.Size.X / 4; X < Canvas.Size.X * 3 / 4; X++)
					{
						if (!Canvas.Color[X, Y].IsEmpty() && mVoxelSceneEditor.Pick(State, V2(X, Y)) == 0) { return CanvasInput.At(aContext, State, V2(X, Y)); }
					}
					
					throw new Exception("The group rotation input fixture is not visible.");
				}
				
				Draw();
				mVoxelSceneEditor.Select(State, 0);
				Draw();
				Draw();
				var Scene = State.Scene!;
				Check(mVoxelSceneEditor.CanRotateView(State), "A selected group in a scene has no fine rotation controls.");
				var Button = aContext.State.ElementRectsPrev[new("scene-yaw-right")];
				var Pane = aContext.State.ElementRectsPrev[new("selected-object")];
				Check(Button.Pos.Y >= Pane.Pos.Y && Button.Pos.Y + Button.Size.Y <= Pane.Pos.Y + Pane.Size.Y, "Fine rotation buttons are below the visible inspector area.");
				var Position = Scene.Data.Instances[0].Position.ToArray();
				var Before = mVoxelSceneEditor.RenderInstances(Scene).Select(I => I.Copy()).ToArray();
				var Pivot = V3(Position[0], Position[1], Position[2]) + mVoxelSceneEditor.RenderCenter(Scene.Linked["group"], 0);
				var Click = (X: Button.Pos.X + Button.Size.X / 2, Y: Button.Pos.Y + Button.Size.Y / 2);
				Draw(mUIInput.tSnapshot.Empty with { Mouse = Click, MouseLeftPressed = true, MouseLeftDown = true });
				Draw(mUIInput.tSnapshot.Empty with { Mouse = Click, MouseLeftReleased = true });
				var Step = 90f / State.Editor.RenderEnv.Matrixes.GetLength(0);
				Check(Scene.Data.Instances[0].Yaw == Step && Step < 90 && Scene.Data.Instances[0].Rotation == 0, "A real click did not rotate the group by one non-90-degree step.");
				Check(Position.SequenceEqual(Scene.Data.Instances[0].Position) && Scene.Data.Instances.Count == 1, "Fine rotation moved or dissolved its group instance.");
				var Rotation = mVoxelSceneEditor.View(Scene, Scene.Data.Instances[0])!.Value;
				var After = mVoxelSceneEditor.RenderInstances(Scene).ToArray();
				
				for (var I = 0; I < After.Length; I++)
				{
					var Center = Before[I].Light == null ? mVoxelSceneEditor.RenderCenter(mVoxelSceneEditor.FullAsset(Scene, After[I])!, mVoxelEnvironment.Orientation(After[I])) : V3();
					var Expected = Pivot + Rotation.ToWorld(V3(Before[I].Position[0], Before[I].Position[1], Before[I].Position[2]) + Center - Pivot) - Center;
					Check(Expected == V3(After[I].Position[0], After[I].Position[1], After[I].Position[2]), "A group member or light did not rotate around the shared group center.");
				}
				
				if (State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer Gpu)
				{
					var Validation = Gpu.Statistics.ValidationReadBytes;
					mVoxelEditorUI.Draw(State, aContext, mUIInput.tSnapshot.Empty);
					Check(Gpu.Statistics.ValidationReadBytes == Validation && Gpu.Statistics.MetadataReadBytes == 0 && Gpu.BufferCopyBytes == 0, "Rotating groups introduced a production GPU readback or buffer copy.");
					NativeCapture.Read(State);
				}
				
				var SunFrame = State.Editor.Canvas;
				
				if (!Native) { Software = mSpriteSmoothing.Crop(SunFrame, V2(), SunFrame.Size); SoftwarePixels = State.Pixels.ToArray(); }
				else
				{
					Check(Software!.Value.Deep.Cast<short>().SequenceEqual(SunFrame.Deep.Cast<short>()) && Software.Value.Color.Cast<tColor>().SequenceEqual(SunFrame.Color.Cast<tColor>()), "Software/GPU group rotation geometry differs.");
					Check(Enumerable.Range(0, State.Pixels.Length).Where(I => !SunFrame.Color[I % SunFrame.Size.X, I / SunFrame.Size.X].IsEmpty()).All(I => Software.Value.Normal[I % SunFrame.Size.X, I / SunFrame.Size.X] == SunFrame.Normal[I % SunFrame.Size.X, I / SunFrame.Size.X]), "Software/GPU rotated group normals differ.");
					Check(Enumerable.Range(0, State.Pixels.Length).Where(I => !SunFrame.Color[I % SunFrame.Size.X, I / SunFrame.Size.X].IsEmpty()).All(I => State.Pixels[I] == SoftwarePixels![I]), "Software/GPU rotated group lighting differs.");
				}
				
				Key(SDL.Keycode.Right, SDL.Keymod.LCtrl | SDL.Keymod.LShift);
				Check(Scene.Data.Instances[0].Yaw == 2 * Step && Scene.Data.Instances[0].Rotation == 0, "Ctrl+Shift+Right did not use fine rotation.");
				aContext.QueueUIAutomationRequest(new(new("scene-x"), mUIAutomationShared.tAction.Focus, null));
				Draw();
				var TypedYaw = Scene.Data.Instances[0].Yaw;
				Key(SDL.Keycode.Right, SDL.Keymod.LCtrl | SDL.Keymod.LShift);
				Check(Scene.Data.Instances[0].Yaw == TypedYaw, "Fine rotation shortcuts intercepted a position text field.");
				Key(SDL.Keycode.Escape);
				var History = State.History.Index;
				var StartYaw = Scene.Data.Instances[0].Yaw;
				var At = Hit();
				mVoxelMouseTools.Select(State, mVoxelMouseTools.tMode.Rotate);
				Key(SDL.Keycode.LShift, SDL.Keymod.LShift);
				Mouse(SDL.EventType.MouseButtonDown, At);
				Mouse(SDL.EventType.MouseMotion, (At.X + 24, At.Y));
				var FineYaw = (StartYaw - 2 * Step + 360) % 360;
				Check(State.Pointer.Kind == mVoxelPointer.tKind.RotateObjects && Scene.Data.Instances[0].Yaw == FineYaw, "Shift+drag with Rotate did not rotate in fine steps.");
				Mouse(SDL.EventType.MouseButtonUp, (At.X + 24, At.Y));
				Check(State.History.Index == History + 1 && !Scene.Dragging, "A fine rotation drag did not create one undo step.");
				mVoxelHistory.Step(State);
				Draw();
				Check(Scene.Data.Instances[0].Yaw == StartYaw, "Undo did not restore a fine rotation gesture.");
				History = State.History.Index;
				At = Hit();
				mVoxelMouseTools.Select(State, mVoxelMouseTools.tMode.Rotate);
				Key(SDL.Keycode.LShift, SDL.Keymod.LShift);
				Mouse(SDL.EventType.MouseButtonDown, At);
				Mouse(SDL.EventType.MouseMotion, (At.X + 24, At.Y));
				Key(SDL.Keycode.Escape);
				Mouse(SDL.EventType.MouseButtonUp, At);
				Check(Scene.Data.Instances[0].Yaw == FineYaw && State.History.Index == History + 1 && !Scene.Dragging && Scene.Selected == -1, "Escape did not finish the rotation and deselect in one step.");
				mVoxelHistory.Step(State);
				Draw();
				At = Hit();
				mVoxelMouseTools.Select(State, mVoxelMouseTools.tMode.Rotate);
				State.ControlDown = State.ShiftDown = false;
				Mouse(SDL.EventType.MouseButtonDown, At);
				Mouse(SDL.EventType.MouseButtonUp, At);
				Check(Scene.Data.Instances.Count == 1 && State.History.Index == History, "A fine-rotation left-click deleted the group or changed history.");
				mVoxelEnvironment.Save(ScenePath, Scene.Data);
				Check(mVoxelEnvironment.Load(ScenePath).Instances[0].Yaw == StartYaw && File.ReadAllText(GroupPath) == GroupContents, "Rotating a scene group changed its source group file or lost its angle.");
				using var Cache = new mVoxelThumbnails.tCache();
				Cache.UseGpu(Native);
				var Preview = Cache.GetFileForValidation(aContext.Renderer, ScenePath);
				Check(!Preview.Empty && Preview.Error == null, "A rotated group scene preview failed: " + Preview.Error);
				mVoxelSceneEditor.Select(State, -1);
				Draw();
				var Rotated = State.Pixels.ToArray();
				mVoxelSceneEditor.Select(State, 0);
				mVoxelSceneEditor.Ungroup(State);
				mVoxelSceneEditor.Select(State, -1);
				Draw();
				Check(Scene.Data.Instances.Count == 1, "Ungroup should preserve the direct nested group.");
				Check(Rotated.SequenceEqual(State.Pixels), "Ungroup changed the rotated nested group rendering.");
				mVoxelDocuments.Add(State, mVoxelSprite.Create(1), GroupPath, new() { Data = mVoxelEnvironment.Load(GroupPath) });
				Draw();
				mVoxelSceneEditor.Select(State, 0);
				Draw();
				Check(!mVoxelSceneEditor.CanRotateView(State) && !aContext.State.ElementRectsPrev.ContainsKey(new("scene-yaw-right")), "Fine rotation controls leaked into the Group Editor.");
			}
		}
		finally { Directory.Delete(Folder, true); }
		
		return Checks;
		void Check(tBool Value, tText Message) { if (!Value) { throw new Exception(Message); } Checks++; }
	}
}