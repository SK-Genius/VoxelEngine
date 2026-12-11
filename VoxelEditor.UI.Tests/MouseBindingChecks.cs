using System;
using System.IO;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mVoxelEditorWin;
using static mVoxelRenderer;
using static mVoxelToolCatalog;

internal static class MouseBindingChecks
{
	internal static tInt32 Run(mUIContext.tUIContext Context)
	{
		var Checks = 0;
		var Folder = Path.Combine(Path.GetTempPath(), "VoxelMouseBindings-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);
		
		try
		{
			foreach (var Native in new[] { false, true })
			{
				Console.WriteLine("Mouse button bindings and gestures: " + (Native ? "GPU" : "Software"));
				SDL.SetWindowSize(Context.Window, (tInt32)(1280 * Context.Scale), (tInt32)(800 * Context.Scale));
				using var S = new tWindowState { Editor = mVoxelEditor.Create(V2(640), 1), UIRenderer = Context.Renderer, ActiveDocument = -1 };
				S.File.AssetsDirectory = S.Settings.Folder = S.Settings.FolderText = Folder;
				var Source = mVoxelSprite.Create(16);
				for (var X = 3; X < 13; X++) for (var Y = 3; Y < 13; Y++) for (var Z = 3; Z < 13; Z++) { Source[X, Y, Z] = RGB(2, 3, 1); }
				mVoxelDocuments.Add(S, Source, null);
				if (Native) { ToggleRenderer(S); Check(S.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer, S.RendererError); }
				void Draw(mUIInput.tSnapshot? Input = null) => mVoxelEditorUI.Draw(S, Context, Input ?? mUIInput.tSnapshot.Empty);
				void Settle() { Draw(); Draw(); }
				
				void Key(SDL.Keycode Key, SDL.Keymod Mod = SDL.Keymod.None)
				{
					var E = new SDL.Event { Type = (tNat32)SDL.EventType.KeyDown };
					E.Key.Key = Key;
					E.Key.Mod = Mod;
					S.Events.Enqueue(E);
					Settle();
				}
				
				void Mouse(SDL.EventType Type, (tReal32 X, tReal32 Y) At, tNat8 Button, tBool Ui = false)
				{
					var E = new SDL.Event { Type = (tNat32)Type };
					SDL.RenderCoordinatesToWindow(Context.Renderer, At.X, At.Y, out var X, out var Y);
					E.Button.Button = Button;
					E.Button.X = X;
					E.Button.Y = Y;
					if (Type == SDL.EventType.MouseMotion) { E.Motion.X = X; E.Motion.Y = Y; }
					S.Events.Enqueue(E);
					var Input = mUIInput.tSnapshot.Empty with { Mouse = At };
					if (Ui && Button == 1) { Input = Input with { MouseLeftDown = Type == SDL.EventType.MouseButtonDown, MouseLeftPressed = Type == SDL.EventType.MouseButtonDown, MouseLeftReleased = Type == SDL.EventType.MouseButtonUp }; }
					Draw(Input);
				}
				
				void Click((tReal32 X, tReal32 Y) At, tNat8 Button, tBool Ui = false)
				{
					Mouse(SDL.EventType.MouseButtonDown, At, Button, Ui);
					Mouse(SDL.EventType.MouseButtonUp, At, Button, Ui);
					Settle();
				}
				
				(tReal32 X, tReal32 Y) Center(tText Id)
				{
					var Rect = Context.State.ElementRectsPrev[new(Id)];
					return (Rect.Pos.X + Rect.Size.X / 2, Rect.Pos.Y + Rect.Size.Y / 2);
				}
				
				void Bind(tText Id, tNat8 Button, tTool Tool)
				{
					var History = S.History.Index;
					Click(Center(Id), Button, true);
					Check(S.MouseTools.Bindings[Button - 1]?.Tool == Tool && S.History.Index == History, "The clicked mouse button was not assigned without editing: " + Id);
				}
				
				(tReal32 X, tReal32 Y) Hit()
				{
					Settle();
					NativeCapture.Read(S);
					var Size = S.Editor.Canvas.Size;
					for (var Y = Size.Y / 4; Y < Size.Y * 3 / 4; Y++) for (var X = Size.X / 4; X < Size.X * 3 / 4; X++) { if (!S.Editor.Canvas.Color[X, Y].IsEmpty()) { return CanvasInput.At(Context, S, V2(X, Y)); } }
					throw new Exception("Mouse binding fixture is not visible.");
				}
				
				tInt32 Count() => S.Editor.TargetBlock.Cast<tColor>().Count(C => !C.IsEmpty());
				Settle();
				var Original = Count();
				var SettingsPath = Path.Combine(Folder, "old-slots.jni");
				File.WriteAllText(SettingsPath, "1=Planes\n2=Paint\n0=5\n");
				var Slots = new mVoxelTools.tTools();
				mVoxelTools.Load(Slots, SettingsPath);
				Check(Slots.Slots[0] == null && Slots.Slots[1] == tTool.Paint && Slots.Slots[9] == null, "Old plane-mode shortcut entries were loaded as mouse tools.");

				Bind("edit-mode-Build", 1, tTool.Build);
				Bind("edit-mode-Erase", 3, tTool.Erase);
				Bind("mouse-tool-Pan", 2, tTool.Pan);
				Check(S.MouseTools.Bindings[0]?.Tool == tTool.Build && S.MouseTools.Bindings[2]?.Tool == tTool.Erase, "Assigning middle changed the other buttons.");
				Check(S.Chrome.Hints[new("mouse-left")].Contains("Place voxels") && S.Chrome.Hints[new("mouse-middle")].Contains("Pan view") && S.Chrome.Hints[new("mouse-right")].Contains("Erase"), "The status bar does not describe the three bound tools.");
				Click(Hit(), 3);
				Check(Count() == Original - 1 && S.History.Index == 1 && S.MouseTools.Mode == mVoxelMouseTools.tMode.Pan, "Right-button Erase did not edit or changed the configured tool.");
				Key(SDL.Keycode.Z, SDL.Keymod.LCtrl);
				Check(Count() == Original, "Undo did not restore a right-button edit.");
				var At = Hit();
				Mouse(SDL.EventType.MouseButtonDown, At, 3);
				Mouse(SDL.EventType.MouseButtonUp, At, 1);
				Check(S.Pointer.Kind != mVoxelPointer.tKind.None && S.History.Index == 0, "A different button released the active gesture.");
				Key(SDL.Keycode.Escape);
				Mouse(SDL.EventType.MouseButtonUp, At, 3);
				Check(Count() == Original && !S.History.CanUndo, "Escape did not cancel right-button Erase.");
				var View = mVoxelNavigation.Center(S);
				At = Hit();
				Mouse(SDL.EventType.MouseButtonDown, At, 2);
				Mouse(SDL.EventType.MouseMotion, (At.X + 55, At.Y + 40), 2);
				Check(mVoxelNavigation.Center(S) != View, "Middle-button Pan did not pan.");
				Key(SDL.Keycode.Escape);
				Mouse(SDL.EventType.MouseButtonUp, At, 2);
				Check(mVoxelNavigation.Center(S) == View && !S.History.CanUndo, "Canceling middle-button Pan changed history or kept the movement.");
				Bind("edit-mode-Paint", 1, tTool.Paint);
				S.Editor.SelectedColor = RGB(4, 0, 0);
				Click(Hit(), 1);
				Check(S.Editor.TargetBlock.Cast<tColor>().Any(C => C == RGB(4, 0, 0)) && Count() == Original, "Left-button Paint did not run its own binding.");
				Key(SDL.Keycode.Z, SDL.Keymod.LCtrl);
				Bind("edit-mode-Pick", 2, tTool.Pick);
				Click(Hit(), 2);
				Check(S.Editor.SelectedColor == RGB(2, 3, 1) && S.MouseTools.Bindings[1]?.Tool == tTool.Pick && !S.History.CanUndo, "Middle-button Eyedropper did not retain its binding.");
				Key(SDL.Keycode.F11);
				Bind("mouse-tool-Orbit", 3, tTool.Orbit);
				var Direction = S.Editor.RenderEnv.Dir;
				At = Hit();
				Mouse(SDL.EventType.MouseButtonDown, At, 3);
				Mouse(SDL.EventType.MouseMotion, (At.X + 55, At.Y), 3);
				Check(S.Editor.RenderEnv.Dir != Direction, "Right-button Orbit did not rotate.");
				Key(SDL.Keycode.Escape);
				Mouse(SDL.EventType.MouseButtonUp, At, 3);
				Check(S.Editor.RenderEnv.Dir == Direction && Count() == Original, "Canceling right-button Orbit failed.");
				var Previous = S.MouseTools.Bindings[2];
				Mouse(SDL.EventType.MouseButtonDown, Center("edit-mode-Erase"), 3);
				Key(SDL.Keycode.Escape);
				Mouse(SDL.EventType.MouseButtonUp, Center("edit-mode-Erase"), 3);
				Check(S.MouseTools.Bindings[2] == Previous, "Escape failed to cancel a tool assignment.");
				Mouse(SDL.EventType.MouseButtonDown, Center("edit-mode-Erase"), 3);
				Mouse(SDL.EventType.MouseButtonUp, Center("edit-mode-Build"), 3);
				Check(S.MouseTools.Bindings[2] == Previous, "Releasing over another tile assigned a tool.");
				var BeforeMode = S.MouseTools.Bindings.ToArray();
				var BeforeTool = mVoxelToolCatalog.Current(S);
				Click(Center("voxel-layers"), 3, true);
				Check(!S.QuadView.Layers.Enabled && S.MouseTools.Bindings.SequenceEqual(BeforeMode), "The edit mode was assigned as a mouse tool.");
				Click(Center("voxel-layers"), 1, true);
				Check(S.QuadView.Layers.Enabled && mVoxelToolCatalog.Current(S) == BeforeTool && S.MouseTools.Bindings.SequenceEqual(BeforeMode), "Changing edit mode changed a mouse tool.");
				Check(!S.Chrome.ToolButtons.ContainsKey(new("voxel-layers")) && mVoxelToolCatalog.Available(S).All(T => T.Id != "voxel-layers"), "Edit planes remains in the mouse-tool registry.");
				S.QuadView.Layers.Position = mV3.V3(0, 0, 1);
				var PlanePosition = S.QuadView.Layers.Position;
				Bind("edit-mode-Paint", 1, tTool.Paint);
				Check(S.QuadView.Layers.Enabled && S.QuadView.Layers.Position == PlanePosition, "Selecting Paint changed edit mode or its plane.");
				S.Editor.SelectedColor = RGB(4, 0, 0);
				At = Center("voxel-view-" + S.QuadView.Active);
				Mouse(SDL.EventType.MouseButtonDown, At, 1);
				Check(S.Pointer.Kind == mVoxelPointer.tKind.VoxelLayer, "Paint did not use the global plane editing mode.");
				Mouse(SDL.EventType.MouseButtonUp, At, 1);
				Check(S.History.Index == 1, "Painting on the plane did not produce one edit.");
				Key(SDL.Keycode.Z, SDL.Keymod.LCtrl);
				Bind("edit-mode-Erase", 3, tTool.Erase);
				Mouse(SDL.EventType.MouseButtonDown, At, 3);
				Check(S.Pointer.Kind == mVoxelPointer.tKind.VoxelLayer, "The right-button tool did not use the same edit mode.");
				Key(SDL.Keycode.Escape);
				Mouse(SDL.EventType.MouseButtonUp, At, 3);
				Check(S.QuadView.Layers.Enabled && S.QuadView.Layers.Position == PlanePosition && !S.History.CanUndo, "Canceling a tool gesture changed edit mode.");
				Bind("mouse-tool-Pan", 2, tTool.Pan);
				Check(S.QuadView.Layers.Enabled, "Assigning navigation changed edit mode.");
				mVoxelSelection.ApplyMask(S, mVoxelSelection.Model(S).Occupied().Take(2).ToArray());
				Bind("voxel-selection", 1, tTool.Selection);
				var SelectionCount = mVoxelSelection.Model(S).SelectedCount;
				Check(S.QuadView.Layers.Enabled && SelectionCount == 2, "Selecting a selection tool disabled edit mode or cleared voxels.");
				BeforeMode = S.MouseTools.Bindings.ToArray();
				Click(Center("voxel-surface"), 1, true);
				Check(!S.QuadView.Layers.Enabled && S.MouseTools.Bindings.SequenceEqual(BeforeMode) && mVoxelSelection.Model(S).SelectedCount == SelectionCount && !S.History.CanUndo, "Changing edit mode altered tools, selection or history.");
				mVoxelSelection.Release(S);
				Bind("edit-mode-Pick", 2, tTool.Pick);
				Bind("edit-mode-Paint", 1, tTool.Paint);
				Bind("mouse-tool-Orbit", 3, tTool.Orbit);
				Mouse(SDL.EventType.MouseButtonDown, Center("edit-mode-Erase"), 3);
				mVoxelDocuments.Add(S, mVoxelSprite.Create(16), null);
				Settle();
				Check(S.Chrome.ToolPress == null && S.MouseTools.Bindings[0]?.Tool == tTool.Paint && S.MouseTools.Bindings[1]?.Tool == tTool.Pick && S.MouseTools.Bindings[2]?.Tool == tTool.Orbit, "A new document did not inherit the saved button defaults.");
				mVoxelDocuments.Activate(S, 0);
				Settle();
				Check(S.MouseTools.Bindings[0]?.Tool == tTool.Paint && S.MouseTools.Bindings[1]?.Tool == tTool.Pick && S.MouseTools.Bindings[2]?.Tool == tTool.Orbit, "Switching documents lost independent button bindings.");
				Key(SDL.Keycode.F11);
				Bind("tool-slot-3", 3, tTool.Erase);
				Check(S.MouseTools.Bindings[0]?.Tool == tTool.Paint && S.MouseTools.Bindings[1]?.Tool == tTool.Pick, "A shortcut tile changed other mouse bindings.");
				var ItemPath = Path.Combine(Folder, "part_Block.van");
				mVoxelSprite.Save(ItemPath, Source);
				mVoxelDocuments.Add(S, mVoxelSprite.Create(1), Path.Combine(Folder, "Scene.venv"), new() { Data = new() { Assets = ["part"], Instances = [new()] } });
				Settle();
				Bind("mouse-tool-Edit", 1, tTool.SelectObjects);
				Bind("mouse-tool-Move", 2, tTool.Move);
				Bind("mouse-tool-Rotate", 3, tTool.Rotate);
				At = Hit();
				Click(At, 1);
				Check(S.Scene!.Selected == 0 && !S.History.CanUndo, "Left-button scene selection failed.");
				S.Scene.GridStep = 1;
				var Position = S.Scene.Data.Instances[0].Position.ToArray();
				At = Hit();
				Mouse(SDL.EventType.MouseButtonDown, At, 2);
				Mouse(SDL.EventType.MouseMotion, (At.X + 80, At.Y + 40), 2);
				Check(!Position.SequenceEqual(S.Scene.Data.Instances[0].Position), "Middle-button Move did not move the selected object.");
				Mouse(SDL.EventType.MouseButtonUp, (At.X + 80, At.Y + 40), 2);
				Key(SDL.Keycode.Z, SDL.Keymod.LCtrl);
				Check(Position.SequenceEqual(S.Scene.Data.Instances[0].Position) && !S.History.CanUndo, "Undoing middle-button object movement failed.");
				At = Hit();
				Mouse(SDL.EventType.MouseButtonDown, At, 3);
				Mouse(SDL.EventType.MouseMotion, (At.X + 50, At.Y), 3);
				Check(S.Scene.Data.Instances[0].Rotation != 0, "Right-button Rotate did not rotate the object.");
				Mouse(SDL.EventType.MouseButtonUp, (At.X + 50, At.Y), 3);
				Key(SDL.Keycode.Z, SDL.Keymod.LCtrl);
				Check(S.Scene.Data.Instances[0].Rotation == 0 && !S.History.CanUndo, "Undoing right-button object rotation failed.");
				if (S.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer Gpu) { Check(Gpu.Statistics.MetadataReadBytes == 0 && Gpu.BufferCopyBytes == 0, "Mouse tool routing used forbidden GPU transfers."); }
			}
		}
		finally { Directory.Delete(Folder, true); }
		
		return Checks;
		void Check(tBool Value, tText Message) { if (!Value) { throw new Exception(Message); } Checks++; }
	}
}