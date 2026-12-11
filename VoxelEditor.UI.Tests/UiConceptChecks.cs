using System;
using System.IO;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class UiConceptChecks
{
	internal static tInt32 Run(mUIContext.tUIContext Context, tText? Screenshots)
	{
		var Checks = 0;
		var Folder = Path.Combine(Path.GetTempPath(), "VoxelUiConcept-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);
		
		try
		{
			foreach (var Native in new[] { false, true })
			{
				Console.WriteLine("UI concept layout, tool routing and input: " + (Native ? "GPU" : "Software"));
				SDL.SetWindowSize(Context.Window, (tInt32)(1280 * Context.Scale), (tInt32)(800 * Context.Scale));
				using var S = new tWindowState { Editor = mVoxelEditor.Create(V2(640, 640), 1), UIRenderer = Context.Renderer, ActiveDocument = -1 };
				S.File.AssetsDirectory = S.Settings.Folder = S.Settings.FolderText = Folder;
				var Source = mVoxelSprite.Create(16);
				for (var X = 3; X < 13; X++) for (var Y = 3; Y < 13; Y++) for (var Z = 3; Z < 13; Z++) { Source[X, Y, Z] = RGB(2, 3, 1); }
				mVoxelDocuments.Add(S, Source, null);
				if (Native) { ToggleRenderer(S); Check(S.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer, S.RendererError); }
				void Draw() => mVoxelEditorUI.Draw(S, Context, mUIInput.tSnapshot.Empty);
				void Settle() { Draw(); Draw(); }
				void Invoke(tText Id) { Context.QueueUIAutomationRequest(new(new(Id), mUIAutomationShared.tAction.Invoke, null)); Settle(); }
				
				void Key(SDL.Keycode Key, SDL.Keymod Mod = SDL.Keymod.None)
				{
					var E = new SDL.Event { Type = (tNat32)SDL.EventType.KeyDown };
					E.Key.Key = Key;
					E.Key.Mod = Mod;
					S.Events.Enqueue(E);
					Settle();
				}
				
				mUIMath.tUIRect Rect(tText Id) => Context.State.ElementRectsPrev[new(Id)];
				Settle();
				var Standard = Rect("viewport");
				Check(Standard.Pos.X == cSidebarWidth && Standard.Size.X == 1280 - cSidebarWidth - cAssetDockWidth, "Standard viewport geometry is incorrect.");
				Check(Rect("edit-mode-Build").Pos.X < Standard.Pos.X && Rect("edit-mode-Build").Pos.Y < 200, "Tools must occupy the top left.");
				Check(Rect("panel-tabs").Pos.X == Standard.Pos.X + Standard.Size.X, "Panel tabs must be on the right.");
				Check(Rect("tool-slot-0").Pos.Y >= Rect("editor-status").Pos.Y, "The tenth shortcut must be in the status bar.");
				Capture("standard-" + Native);
				Invoke("edit-mode-Paint");
				Check(S.Editor.EditMode == mVoxelEditor.tEditMode.Paint && Rect("paint-brush-size").Pos.X < Standard.Pos.X && Rect("paint-brush-size").Pos.Y + Rect("paint-brush-size").Size.Y <= Rect("editor-status").Pos.Y, "The active tool's parameters must appear on the left.");
				S.MouseTools.PaintDiameterText = "7";
				Settle();
				var Center = mVoxelNavigation.Center(S);
				var Direction = S.Editor.RenderEnv.Dir;
				var Zoom = S.ViewZoom;
				var History = S.History.Index;
				Key(SDL.Keycode.F11);
				var Compact = Rect("viewport");
				Check(S.Layout.Compact && Compact.Pos.X == mVoxelEditorLayout.RailWidth && Compact.Size.X > Standard.Size.X, "F11 did not expand the canvas.");
				Check(!Context.State.ElementRectsPrev.ContainsKey(new("paint-brush-size")) && Rect("panel-tabs").Size.X == mVoxelEditorLayout.RailWidth, "Compact mode must collapse parameters and keep panel tabs.");
				Check(mVoxelNavigation.Center(S) == Center && S.Editor.RenderEnv.Dir == Direction && S.ViewZoom == Zoom && S.History.Index == History && S.MouseTools.PaintDiameter == 7, "Collapsing UI changed document or view state.");
				Capture("compact-" + Native);
				Invoke("edit-mode-Erase");
				Check(S.Editor.EditMode == mVoxelEditor.tEditMode.Erase, "The compact tool rail cannot select tools.");
				// Use a real picked pixel in the expanded canvas, then undo.
				NativeCapture.Read(S);
				var Hit = Enumerable.Range(0, S.Editor.Canvas.Size.X * S.Editor.Canvas.Size.Y).Select(I => V2(I % S.Editor.Canvas.Size.X, I / S.Editor.Canvas.Size.X)).First(P => !S.Editor.Canvas.Color[P.X, P.Y].IsEmpty());
				var At = CanvasInput.At(Context, S, Hit);
				
				foreach (var Type in new[] { SDL.EventType.MouseButtonDown, SDL.EventType.MouseButtonUp })
				{
					var E = new SDL.Event { Type = (tNat32)Type };
					SDL.RenderCoordinatesToWindow(Context.Renderer, At.X, At.Y, out var X, out var Y);
					E.Button.Button = 1;
					E.Button.X = X;
					E.Button.Y = Y;
					S.Events.Enqueue(E);
					Draw();
				}
				
				Check(S.History.Index == History + 1, "Compact canvas picking did not edit the voxel under the mouse.");
				Key(SDL.Keycode.Z, SDL.Keymod.LCtrl);
				Check(S.History.Index == History, "Compact canvas edit could not be undone.");
				Invoke("panel-Lighting");
				Check(S.Layout.PanelExpanded && Rect("document-panel").Pos.X + Rect("document-panel").Size.X <= Rect("panel-tabs").Pos.X, "An expanded compact panel covers its rail.");
				Invoke("panel-Lighting");
				Check(!S.Layout.PanelExpanded, "Clicking the active rail tab must collapse its panel.");
				Key(SDL.Keycode.F11);
				Invoke("panel-Properties");
				Check(!S.Layout.Compact && Rect("viewport").Size == Standard.Size, "F11 did not restore standard geometry.");
				// Old keys retain their values while the new 0 key can bind navigation.
				var Bindings = Path.Combine(Folder, "tools.jni");
				File.WriteAllText(Bindings, "1=Erase\n2=Paint\n");
				foreach (var Kind in Enum.GetValues<mVoxelDisplaySettings.tKind>()) { S.Settings.Profile(Kind).Pattern = Path.GetFullPath(S.Settings.Profile(Kind).Pattern, AppContext.BaseDirectory); }
				mVoxelSettings.Load(S, Path.Combine(Folder, "settings-" + Native + ".jni"), Bindings);
				Invoke("mouse-tool-Pan");
				Key((SDL.Keycode)'0', SDL.Keymod.LCtrl);
				Invoke("edit-mode-Build");
				Key((SDL.Keycode)'0');
				Check(S.MouseTools.Mode == mVoxelMouseTools.tMode.Pan, "0 did not invoke the bound navigation tool.");
				using var Loaded = new tWindowState { ActiveDocument = -1 };
				mVoxelSettings.Load(Loaded, S.SettingsFile.Path!);
				Check(Loaded.Tools.Slots[0] == mVoxelToolCatalog.tTool.Erase && Loaded.Tools.Slots[9] == mVoxelToolCatalog.tTool.Pan, "Old and new shortcut bindings did not persist.");
				Invoke("edit-mode-Paint");
				Context.QueueUIAutomationRequest(new(new("paint-brush-size"), mUIAutomationShared.tAction.Focus, null));
				Settle();
				Key((SDL.Keycode)'1');
				Key(SDL.Keycode.F11);
				Check(S.Editor.EditMode == mVoxelEditor.tEditMode.Paint && !S.Layout.Compact, "Global commands stole text input.");
				Key(SDL.Keycode.Escape);
				Invoke("panel-Display");
				mVoxelDocuments.Add(S, mVoxelSprite.Create(16), null);
				Settle();
				Check(S.Panels.Active == mVoxelPanels.tPanel.Properties, "A new document inherited another document's panel.");
				mVoxelDocuments.Activate(S, 0);
				Settle();
				Check(S.Panels.Active == mVoxelPanels.tPanel.Display, "Document switching lost the panel selection.");
				mVoxelQuadView.Toggle(S);
				Settle();
				Key(SDL.Keycode.F11);
				Check(Rect("viewport").Pos.X == mVoxelEditorLayout.RailWidth && S.QuadView.Extent == mVoxelEditorLayout.Viewport(S), "Four views did not adopt compact geometry.");
				Key(SDL.Keycode.F11);
				mVoxelQuadView.Toggle(S);
				Settle();
				// The same host serves scene assets and the selected object.
				var ItemPath = Path.Combine(Folder, "part_Block.van");
				mVoxelSprite.Save(ItemPath, Source);
				mVoxelDocuments.Add(S, mVoxelSprite.Create(1), Path.Combine(Folder, "Scene.venv"), new() { Data = new() { Assets = ["part"], Instances = [new()] } });
				Settle();
				Check(S.Panels.Active == mVoxelPanels.tPanel.Assets && Context.State.ElementRectsPrev.ContainsKey(new("dock-filter")), "Scenes must expose their asset browser through the panel host.");
				mVoxelSceneEditor.Select(S, 0);
				Settle();
				Check(S.Panels.Active == mVoxelPanels.tPanel.Properties && Context.State.ElementRectsPrev.ContainsKey(new("selected-object")), "Selecting a scene object must expose its properties.");
				Key(SDL.Keycode.F11);
				mVoxelSceneEditor.Select(S, 0);
				Settle();
				Check(!S.Layout.PanelExpanded, "Scene selection must preserve collapsed panels.");
				Invoke("panel-Assets");
				Check(S.Layout.PanelExpanded && Rect("asset-dock").Pos.X + Rect("asset-dock").Size.X <= Rect("panel-tabs").Pos.X, "The compact scene browser overlaps its tabs.");
				Capture("scene-" + Native);
				Key(SDL.Keycode.F11);
				mVoxelDocuments.Activate(S, 0);
				mVoxelReferencesView.Open(S);
				Settle();
				Check(S.Panels.Active == mVoxelPanels.tPanel.Assets && Context.State.ElementRectsPrev.ContainsKey(new("reference-add")), "Reference browsing did not use the shared panel host.");
				Invoke("reference-close");
				Check(S.Panels.Active == mVoxelPanels.tPanel.Properties, "Closing reference browsing did not return to properties.");
				SDL.SetWindowSize(Context.Window, (tInt32)(800 * Context.Scale), (tInt32)(600 * Context.Scale));
				Settle();
				var Small = Rect("viewport");
				Check(Small.Size.X > 0 && Rect("tool-slot-0").Pos.X + Rect("tool-slot-0").Size.X <= Rect("editor-status").Size.X, "Small windows clip the shortcut slots.");
				Capture("small-" + Native);
				if (S.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer Gpu) { Check(Gpu.Statistics.MetadataReadBytes == 0, "UI operations violated GPU transfer rules."); }
				
				void Capture(tText Name)
				{
					if (Screenshots == null) { return; }
					Directory.CreateDirectory(Screenshots);
					SDL.GetCurrentRenderOutputSize(Context.Renderer, out var W, out var H);
					var Target = SDL.CreateTexture(Context.Renderer, SDL.PixelFormat.ARGB8888, SDL.TextureAccess.Target, W, H);
					
					try
					{
						if (Target == IntPtr.Zero || !SDL.SetRenderTarget(Context.Renderer, Target)) { throw new Exception(SDL.GetError()); }
						SDL.SetRenderScale(Context.Renderer, Context.Scale, Context.Scale);
						Draw();
						var Surface = SDL.RenderReadPixels(Context.Renderer, null);
						
						try { Check(Surface != IntPtr.Zero && SDL.SaveBMP(Surface, Path.Combine(Screenshots, "concept-" + Name + ".bmp")), "UI screenshot failed."); }
						finally { if (Surface != IntPtr.Zero) { SDL.DestroySurface(Surface); } }
					}
					finally { SDL.SetRenderTarget(Context.Renderer, IntPtr.Zero); SDL.DestroyTexture(Target); }
				}
			}
		}
		finally { Directory.Delete(Folder, true); }
		
		return Checks;
		void Check(tBool Value, tText Message) { if (!Value) { throw new Exception(Message); } Checks++; }
	}
}