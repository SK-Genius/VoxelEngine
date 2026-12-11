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
using static mVoxelMouseTools;

internal static class MouseToolChecks
{
	internal static tInt32 Run(mUIContext.tUIContext Context, tText? Screenshots)
	{
		var Checks = 0;
		var Folder = Path.Combine(Path.GetTempPath(), "VoxelMouseTools-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);
		
		try
		{
			var Source = mVoxelSprite.Create(32);
			for (var X = 8; X < 24; X++) for (var Y = 8; Y < 24; Y++) for (var Z = 8; Z < 20; Z++) { Source[X, Y, Z] = RGB(2, 3, 1); }
			var Item = Path.Combine(Folder, "part_Block.van");
			mVoxelSprite.Save(Item, Source);
			mVoxelEnvironment.Save(Path.Combine(Folder, "group_Assembly.vgrp"), new() { Assets = ["part"], Instances = [new()] });
			
			foreach (var Native in new[] { false, true })
			{
				Console.WriteLine("Mouse tools, left-button gestures and cursors: " + (Native ? "GPU" : "Software"));
				SDL.SetWindowSize(Context.Window, (tInt32)(1280 * Context.Scale), (tInt32)(800 * Context.Scale));
				using var S = new tWindowState { Editor = mVoxelEditor.Create(V2(720, 640), 1), UIRenderer = Context.Renderer, ShowAssets = false };
				S.File.AssetsDirectory = S.Settings.Folder = S.Settings.FolderText = Folder;
				mVoxelDocuments.Add(S, mVoxelRenderer.CloneVoxels(Source), Item);
				var VoxelDocument = S.ActiveDocument;
				if (Native) { ToggleRenderer(S); Check(S.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer, S.RendererError); }
				void Draw(mUIInput.tSnapshot? Input = null) { mVoxelEditorUI.Draw(S, Context, Input ?? mUIInput.tSnapshot.Empty); NativeCapture.Read(S); }
				void Invoke(tText Id) { Context.QueueUIAutomationRequest(new(new(Id), mUIAutomationShared.tAction.Invoke, null)); Draw(); Draw(); }
				void Tool(tMode Mode) { Invoke("mouse-tool-" + Mode); Check(S.MouseTools.Mode == Mode, "A visible mode button did not select its tool: " + Mode); }
				
				void Key(SDL.Keycode Code, SDL.Keymod Mods = SDL.Keymod.None)
				{
					var E = new SDL.Event { Type = (tNat32)SDL.EventType.KeyDown };
					E.Key.Key = Code;
					E.Key.Mod = Mods;
					S.Events.Enqueue(E);
					Draw();
					Draw();
				}
				
				void Mouse(SDL.EventType Type, (tReal32 X, tReal32 Y) P, tNat8 Button = 1)
				{
					var E = new SDL.Event { Type = (tNat32)Type };
					SDL.RenderCoordinatesToWindow(Context.Renderer, P.X, P.Y, out var X, out var Y);
					
					if (Type == SDL.EventType.MouseMotion) { E.Motion.X = X; E.Motion.Y = Y; }
					else { E.Button.Button = Button; E.Button.X = X; E.Button.Y = Y; }
					
					S.Events.Enqueue(E);
					Draw();
				}
				
				void Click((tReal32 X, tReal32 Y) P, tNat8 Button = 1) { Mouse(SDL.EventType.MouseButtonDown, P, Button); Mouse(SDL.EventType.MouseButtonUp, P, Button); Draw(); }
				
				(tReal32 X, tReal32 Y) Hit(tInt32 Index = -1)
				{
					Draw();
					
					for (var Y = S.Editor.Canvas.Size.Y / 4; Y < S.Editor.Canvas.Size.Y * 3 / 4; Y++) for (var X = S.Editor.Canvas.Size.X / 4; X < S.Editor.Canvas.Size.X * 3 / 4; X++)
					{
						if (!S.Editor.Canvas.Color[X, Y].IsEmpty() && (Index < 0 || mVoxelSceneEditor.Pick(S, V2(X, Y)) == Index)) { return CanvasInput.At(Context, S, V2(X, Y)); }
					}
					
					throw new Exception("The mouse tool fixture is not visible.");
				}
				
				tNat8[] Bytes() => S.Editor.TargetBlock.Cast<tColor>().Select(C => C.Value).ToArray();
				Draw();
				Draw();
				var Original = Bytes();
				
				Invoke("edit-mode-Erase");
				Click(Hit());
				Check(Bytes().Count(B => B != 0) == Original.Count(B => B != 0) - 1 && S.History.CanUndo, "Erase with an unmodified left click failed.");
				Key(SDL.Keycode.Z, SDL.Keymod.LCtrl);
				Check(Bytes().SequenceEqual(Original), "Undo did not restore the erased voxel.");
				Key(SDL.Keycode.LCtrl);
				S.ControlDown = false;
				Invoke("edit-mode-Paint");
				S.Editor.SelectedColor = RGB(4, 0, 0);
				Click(Hit());
				Check(Bytes().Count(B => B == RGB(4, 0, 0).Value) == 1, "Paint requires a modifier key.");
				Key(SDL.Keycode.Z, SDL.Keymod.LCtrl);
				S.ControlDown = false;
				Invoke("edit-mode-Pick");
				Click(Hit());
				Check(S.Editor.SelectedColor == RGB(2, 3, 1), "Eyedropper requires a modifier or a different mouse button.");
				var Dir = S.Editor.RenderEnv.Dir;
				var Light = S.Editor.RenderEnv.LightDirection;
				foreach (var Button in new tNat8[] { 2, 3 }) { Click(Hit(), Button); }
				Check(Bytes().SequenceEqual(Original) && S.Editor.RenderEnv.Dir == Dir && S.Editor.RenderEnv.LightDirection == Light, "A secondary mouse button still edits or changes the view.");
				Invoke("edit-mode-Build");
				var Start = Hit();
				Mouse(SDL.EventType.MouseButtonDown, Start);
				Mouse(SDL.EventType.MouseMotion, (Start.X + 20, Start.Y + 15));
				Key(SDL.Keycode.Escape);
				Mouse(SDL.EventType.MouseButtonUp, Start);
				Check(Bytes().SequenceEqual(Original) && S.Pointer.Kind == mVoxelPointer.tKind.None, "Escape did not discard a voxel drag.");
				
				foreach (var Mode in new[] { tMode.Pan, tMode.Orbit, tMode.Light, tMode.Zoom })
				{
					Tool(Mode);
					var Center = mVoxelNavigation.Center(S);
					var Direction = S.Editor.RenderEnv.Dir;
					var Sun = S.Editor.RenderEnv.LightDirection;
					var Zoom = mVoxelZoomUI.Capture(S);
					var History = S.History.Index;
					Start = Hit();
					Mouse(SDL.EventType.MouseButtonDown, Start);
					Mouse(SDL.EventType.MouseMotion, (Start.X + 60, Start.Y - 48));
					Check(Mode switch { tMode.Pan => mVoxelNavigation.Center(S) != Center, tMode.Orbit => S.Editor.RenderEnv.Dir != Direction, tMode.Light => S.Editor.RenderEnv.LightDirection != Sun, _ => mVoxelZoomUI.Capture(S) != Zoom }, "Left drag did not perform the selected navigation tool: " + Mode);
					Key(SDL.Keycode.Escape);
					Mouse(SDL.EventType.MouseButtonUp, Start);
					Check(mVoxelNavigation.Center(S) == Center && S.Editor.RenderEnv.Dir == Direction && S.Editor.RenderEnv.LightDirection == Sun && mVoxelZoomUI.Capture(S) == Zoom && S.History.Index == History, "Escape did not restore navigation or navigation changed history: " + Mode);
				}
				
				Invoke("edit-mode-Build");
				Invoke("brush-ellipse");
				Invoke("brush-square");
				Check(S.MouseTools.Ellipse && S.MouseTools.Square && S.MouseTools.Mode == tMode.Edit, "Brush constraints have no mouse-accessible controls.");
				Capture("mouse-voxel-" + Native, () => Draw());
				mVoxelDocuments.Add(S, mVoxelSprite.Create(1), Path.Combine(Folder, "Scene.venv"), new() { Data = new() { Assets = ["group", "part"], Instances = [new(), new() { AssetIndex = 1, Position = [48, 0, 0] }] } });
				Draw();
				Draw();
				Tool(tMode.Edit);
				Click(Hit(0));
				Check(mVoxelSceneEditor.SelectedIndices(S.Scene!).Length == 1 && !S.History.CanUndo, "A plain click cannot select one scene object without changing history.");
				var Index = S.Scene!.Selected;
				Tool(tMode.Rotate);
				Start = Hit(Index);
				Mouse(SDL.EventType.MouseButtonDown, Start);
				Mouse(SDL.EventType.MouseMotion, (Start.X + 40, Start.Y));
				Check(S.Scene.Data.Instances[Index].Rotation == 1 && S.Scene.Data.Instances[Index].Yaw == 0, "Plain Rotate must turn by 90 degrees.");
				Key(SDL.Keycode.LShift, SDL.Keymod.LShift);
				Mouse(SDL.EventType.MouseMotion, (Start.X + 52, Start.Y));
				var Step = 90f / S.Editor.RenderEnv.Matrixes.GetLength(0);
				Check(S.Scene.Data.Instances[Index].Rotation == 1 && S.Scene.Data.Instances[Index].Yaw == 360 - Step, "Holding Shift mid-drag must add a fine turn in the same direction.");
				Key(SDL.Keycode.LShift);
				Mouse(SDL.EventType.MouseMotion, (Start.X + 92, Start.Y));
				Mouse(SDL.EventType.MouseButtonUp, (Start.X + 92, Start.Y));
				Check(S.Scene.Data.Instances[Index].Rotation == 2 && S.Scene.Data.Instances[Index].Yaw == 360 - Step && S.History.Index == 1, "Releasing Shift did not resume quarter turns in the same undo step.");
				Key(SDL.Keycode.Z, SDL.Keymod.LCtrl);
				S.ControlDown = false;
				Invoke("scene-grid-1");
				
				Tool(tMode.Move);
				Start = Hit(Index);
				var Before = S.Scene.Data.Instances[Index].Position.ToArray();
				var BeforeMove = S.History.Index;
				Mouse(SDL.EventType.MouseButtonDown, Start);
				Mouse(SDL.EventType.MouseMotion, (Start.X + 36, Start.Y - 36));
				var Moved = S.Scene.Data.Instances[Index].Position.ToArray();
				Check(!Moved.SequenceEqual(Before), "Left drag did not move the object.");
				Key(SDL.Keycode.Escape);
				Mouse(SDL.EventType.MouseButtonUp, Start);
				Check(S.Scene.Data.Instances[Index].Position.SequenceEqual(Before) && S.Scene.Selection.Contains(Index) && S.History.Index == BeforeMove, "Escape must restore the scene move, preserve selection and ignore release.");
				Mouse(SDL.EventType.MouseButtonDown, Start);
				Mouse(SDL.EventType.MouseMotion, (Start.X + 36, Start.Y - 36));
				Key(SDL.Keycode.KpEnter);
				Mouse(SDL.EventType.MouseButtonUp, Start);
				Check(S.Scene.Data.Instances[Index].Position.SequenceEqual(Moved) && S.History.Index == BeforeMove + 1, "Keypad Enter did not confirm one scene move.");
				Key(SDL.Keycode.Z, SDL.Keymod.LCtrl);
				Key(SDL.Keycode.LCtrl);
				Check(S.Scene.Data.Instances[Index].Position.SequenceEqual(Before), "One undo must restore the move confirmed with Enter.");
				
				var SceneTools = new[] { tMode.Edit, tMode.Move, tMode.Rotate, tMode.Pan, tMode.Orbit, tMode.Light, tMode.Place };
				var Other = 1 - Index;
				
				foreach (var Mode in SceneTools)
				{
					Tool(Mode);
					var Prior = mVoxelEnvironmentJNI.Format(S.Scene.Data);
					var PlacementAsset = S.Scene.AssetId;
					var History = S.History.Index;
					Key(SDL.Keycode.Escape);
					if (Mode != tMode.Place) { Click(Hit(Index)); }
					Key(SDL.Keycode.LCtrl, SDL.Keymod.LCtrl);
					
					if (Mode == tMode.Place)
					{
						Click(Hit(Index));
						Check(S.Scene.AssetId == PlacementAsset, "Ctrl+click changed the item to be placed.");
					}
					
					Click(Hit(Other));
					Check(S.Scene.Selection.SetEquals(new[] { Index, Other }), "Ctrl+click failed to extend the selection in " + Mode);
					Click(Hit(Index));
					Check(S.Scene.Selection.SetEquals(new[] { Other }), "Ctrl+click failed to remove an object in " + Mode);
					Key(SDL.Keycode.Escape);
					Check(S.Scene.Selection.Count == 0 && S.Scene.Selected == -1 && S.MouseTools.Mode == Mode && S.History.Index == History && mVoxelEnvironmentJNI.Format(S.Scene.Data) == Prior, "Selection edited data, changed tools or left a selection behind in " + Mode);
				}

				Tool(tMode.Move);
				var Last = Hit(1);
				Click(Last);
				Mouse(SDL.EventType.MouseButtonDown, Last);
				Key(SDL.Keycode.Delete);
				Mouse(SDL.EventType.MouseButtonUp, Last);
				Check(S.Scene.Data.Instances.Count == 1 && S.Scene.Selected == -1 && S.Pointer.Kind == mVoxelPointer.tKind.None, "Button-up reused the index of a deleted object.");
				Key(SDL.Keycode.Z, SDL.Keymod.LCtrl);
				Key(SDL.Keycode.LCtrl);

				Tool(tMode.Place);
				var Count = S.Scene.Data.Instances.Count;
				Click(Hit());
				Check(S.Scene.Data.Instances.Count == Count + 1, "The Place tool cannot place an item with a plain click.");
				Tool(tMode.Pan);
				Capture("mouse-scene-" + Native, () => Draw());
				SDL.SetWindowSize(Context.Window, (tInt32)(800 * Context.Scale), (tInt32)(700 * Context.Scale));
				Draw();
				Draw();
				var Status = Context.State.ElementRectsPrev[new("editor-status")];
				
				Check(new[] { "scene-multiple", "mouse-tool-Zoom", "mouse-tool-Height", "mouse-tool-Tilt" }.All(Id => !Context.State.ElementRectsPrev.ContainsKey(new(Id))), "The scene toolbar still contains separate controls for combined tools.");

				foreach (var Mode in SceneTools)
				{
					var R = Context.State.ElementRectsPrev[new("mouse-tool-" + Mode)];
					Check(R.Size.X >= 28 && R.Size.Y >= 28 && R.Pos.X + R.Size.X <= Status.Size.X && R.Pos.Y + R.Size.Y <= Status.Pos.Y, "A tool is clipped or too small in the compact layout: " + Mode);
				}
				
				SDL.SetWindowSize(Context.Window, (tInt32)(1280 * Context.Scale), (tInt32)(800 * Context.Scale));
				Draw();
				Draw();
				var DesktopCursor = SDL.CursorVisible();
				Check(!mVoxelCursor.OverCanvas(S, (10, 10)) && !mVoxelCursor.OverCanvas(S, (Status.Pos.X + 10, Status.Pos.Y + 5)), "The custom cursor covers panels or the status bar.");
				
				Capture(
					"mouse-cursors-" + Native,
					() => mUI.CreatePanel(
						mUIInput.tSnapshot.Empty,
						Context,
						new(62, 70, 79),
						Root =>
						{
							var I = 0;
							
							foreach (var Mode in SceneTools)
							{
								S.MouseTools.Mode = Mode;
								var Pos = (X: 340 + (I % 4) * 100f, Y: 100 + I / 4 * 100f);
								Root.Set(Root.RequireOpenPanel() with { Input = mUIInput.tSnapshot.Empty with { Mouse = Pos } });
								mVoxelCursor.Draw(Root, S, Context, true);
								Check(S.Cursor.Visible && !S.Cursor.Hidden && S.Cursor.Label == mVoxelMouseTools.Name(S), "A tool has no visible, matching cursor.");
								I++;
							}
						}
					)
				);
				
				Check(SDL.CursorVisible() == DesktopCursor, "Cursor previews changed the desktop cursor.");
				S.File.Dialog = mVoxelEditorFiles.tDialog.SaveAs;
				Check(!mVoxelCursor.OverCanvas(S, (350, 100)), "A dialog retains the custom canvas cursor.");
				S.File.Dialog = mVoxelEditorFiles.tDialog.None;
				mVoxelWorkspace.Show(S, mVoxelWorkspace.tTab.Library);
				Check(!mVoxelCursor.OverCanvas(S, (350, 100)), "The custom cursor leaked into the library.");
				mVoxelDocuments.Activate(S, VoxelDocument);
				Draw();
				Check(S.MouseTools.Ellipse && S.MouseTools.Square && S.MouseTools.Mode == tMode.Edit, "Switching documents lost their selected tools or brush options.");
				
				if (S.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer Gpu)
				{
					var Reads = Gpu.Statistics.ValidationReadBytes;
					mVoxelEditorUI.Draw(S, Context, mUIInput.tSnapshot.Empty);
					Check(Gpu.Statistics.ValidationReadBytes == Reads && Gpu.Statistics.MetadataReadBytes == 0 && Gpu.BufferCopyBytes == 0, "Mouse tools or cursor rendering added production GPU transfers.");
				}
				
				void Capture(tText Name, Action Render)
				{
					if (Screenshots == null) { Render(); return; }
					Directory.CreateDirectory(Screenshots);
					SDL.GetCurrentRenderOutputSize(Context.Renderer, out var W, out var H);
					var Target = SDL.CreateTexture(Context.Renderer, SDL.PixelFormat.ARGB8888, SDL.TextureAccess.Target, W, H);
					
					try
					{
						if (Target == IntPtr.Zero || !SDL.SetRenderTarget(Context.Renderer, Target)) { throw new Exception(SDL.GetError()); }
						SDL.SetRenderScale(Context.Renderer, Context.Scale, Context.Scale);
						Render();
						var Surface = SDL.RenderReadPixels(Context.Renderer, null);
						
						try { Check(Surface != IntPtr.Zero && SDL.SaveBMP(Surface, Path.Combine(Screenshots, Name + ".bmp")), "Mouse tools screenshot failed."); }
						finally { if (Surface != IntPtr.Zero) { SDL.DestroySurface(Surface); } }
					}
					finally { SDL.SetRenderTarget(Context.Renderer, IntPtr.Zero); SDL.DestroyTexture(Target); }
				}
			}
		}
		finally { Directory.Delete(Folder, true); }
		
		return Checks;
		void Check(tBool Good, tText Message) { if (!Good) { throw new Exception(Message); } Checks++; }
	}
}