using System;
using System.IO;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mV3;
using static mVoxelEditorWin;

internal static class WorkspaceChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext, tText? aScreenshots)
	{
		var Checks = 0;
		var RootFolder = Path.Combine(Path.GetTempPath(), "VoxelTabs-" + Guid.NewGuid().ToString("N"));
		var A = Path.Combine(RootFolder, "A");
		var B = Path.Combine(RootFolder, "B");
		Directory.CreateDirectory(A);
		Directory.CreateDirectory(B);

		try
		{
			var Data = mVoxelSprite.Create(4);
			Data[1, 1, 1] = mVoxelRenderer.RGB(3, 2, 1);

			foreach (var Folder in new[] { A, B })
			{
				for (var I = 0; I < 40; I++)
				{
					mVoxelSprite.Save(Path.Combine(Folder, $"a{I:D2}_Item.vxx"), Data);
					
					mVoxelEnvironment.Save(
						Path.Combine(Folder, $"Scene_{I:D2}.venv"),
						new()
						{
							VoxelsPerMeter = 32,
							Assets = ["a00"],
							Instances = [new() { AssetIndex = 0 }],
						}
					);
				}
			}

			SDL.SetWindowSize(aContext.Window, 1600, 1800);

			foreach (var Native in new[] { false, true })
			{
				using var State = new tWindowState
				{
					Editor = mVoxelEditor.Create(V2(720, 640), 1),
					UIRenderer = aContext.Renderer,
					ShowAssets = false,
				};
				
				State.File.AssetsDirectory = RootFolder;
				State.Editor.MousePos = V2(-1);
				SetIsometricView(State);
				
				if (Native)
				{
					ToggleRenderer(State);
				}
				
				void Draw(mUIInput.tSnapshot? aInput = null) =>
				mVoxelEditorUI.Draw(State, aContext, aInput ?? mUIInput.tSnapshot.Empty);
				
				void Invoke(tText aId)
				{
					aContext.QueueUIAutomationRequest(new(new(aId), mUIAutomationShared.tAction.Invoke, null));
					Draw();
					Draw();
				}
				
				void Set(tText aId, tText aValue)
				{
					aContext.QueueUIAutomationRequest(new(new(aId), mUIAutomationShared.tAction.SetValue, aValue));
					Draw();
					Draw();
				}
				
				mUIMath.tUIRect Rect(tText aId) => aContext.State.ElementRectsPrev[new(aId)];

				void Button(tBool aDown, (tReal32 X, tReal32 Y) aPos, tNat8 aClicks = 1)
				{
					var E = new SDL.Event
					{
						Type = (tNat32)(aDown ? SDL.EventType.MouseButtonDown : SDL.EventType.MouseButtonUp),
					};
					
					SDL.RenderCoordinatesToWindow(aContext.Renderer, aPos.X, aPos.Y, out E.Button.X, out E.Button.Y);
					E.Button.Button = 1;
					E.Button.Clicks = aClicks;
					State.Events.Enqueue(E);
				}

				(tReal32 X, tReal32 Y) Center(tText aId)
				{
					var R = Rect(aId);
					return (R.Pos.X + R.Size.X / 2, R.Pos.Y + R.Size.Y / 2);
				}
				
				void Key(SDL.Keycode aKey, SDL.Keymod aMod = SDL.Keymod.None)
				{
					var E = new SDL.Event { Type = (tNat32)SDL.EventType.KeyDown };
					E.Key.Key = aKey;
					E.Key.Mod = aMod;
					State.Events.Enqueue(E);
					Draw();
					Draw();
				}

				void Wheel(tText aId, tReal32 aY)
				{
					var P = Center(aId);
					var E = new SDL.Event { Type = (tNat32)SDL.EventType.MouseWheel };
					SDL.RenderCoordinatesToWindow(aContext.Renderer, P.X, P.Y, out E.Wheel.MouseX, out E.Wheel.MouseY);
					E.Wheel.Y = aY;
					State.Events.Enqueue(E);
					Draw();
					Draw();
				}

				void Open(tBool aScene, tText aPath)
				{
					var P = Center(mVoxelLibrary.Id(aScene, aPath) + "-preview");
					Button(true, P, 2);
					Button(false, P, 2);
					Draw();
					Draw();
				}
				
				Draw();
				var Original = State.Editor.TargetBlock;
				var InitialId = State.Documents[0].Id;
				
				Check(
					Rect("tab-settings").Pos.X < Rect("tab-" + InitialId).Pos.X
					&& Rect("tab-plus").Pos.X > Rect("tab-" + InitialId).Pos.X,
					"Permanent tabs are not anchored before and after document tabs."
				);
				
				Check(
					!aContext.State.ElementRectsPrev.ContainsKey(new("tab-close-settings"))
					&& !aContext.State.ElementRectsPrev.ContainsKey(new("tab-close-plus")),
					"Permanent tabs have close buttons."
				);
				
				Invoke("tab-settings");
				var Gpu = State.Editor.RenderEnv.Renderer as mGpuResidentRenderer.tRenderer;
				var Uploads = Gpu?.Statistics.VoxelUploadBytes;
				var Reads = Gpu?.BufferReadBytes;
				
				for (var I = 0; I < 3; I++)
				{
					Draw();
				}
				
				Check(
					State.WorkspaceTab == mVoxelWorkspace.tTab.Settings
					&& !aContext.State.ElementRectsPrev.ContainsKey(new("viewport"))
					&& (Gpu == null || Gpu.Statistics.VoxelUploadBytes == Uploads && Gpu.BufferReadBytes == Reads),
					"Settings rendered or read back a hidden document."
				);
				
				Key(SDL.Keycode.Delete);
				Key(SDL.Keycode.Z, SDL.Keymod.LCtrl);
				Key(SDL.Keycode.F4, SDL.Keymod.LCtrl);
				
				Check(
					State.WorkspaceTab == mVoxelWorkspace.tTab.Settings
					&& State.Documents.Count == 1
					&& State.Editor.Revision == 0
					&& ReferenceEquals(Original, State.Editor.TargetBlock),
					"Keys in settings edited or closed a document."
				);
				
				Set("settings-edge", "16");
				Invoke("settings-edge-apply");
				Invoke("settings-zoom");
				Invoke("settings-pattern-Patterns1_2x5.txt");
				Invoke(Native ? "settings-software" : "settings-gpu");
				Check((State.Editor.RenderEnv.Renderer != null) != Native, "The global renderer selection failed.");
				Invoke(Native ? "settings-gpu" : "settings-software");
				Invoke("tab-plus");
				Invoke("library-folder-" + A);
				var FolderState = State.Library.Folders[A];
				var Left = Rect("library-scenes");
				var Right = Rect("library-items");
				
				Check(
					State.WorkspaceTab == mVoxelWorkspace.tTab.Library
					&& Math.Abs(Left.Size.Y - Right.Size.Y) < .01f
					&& Left.Pos.Y + Left.Size.Y <= Right.Pos.Y
					&& Left.Pos.X == Right.Pos.X,
					"The + tab does not show scenes above items in equal halves."
				);
				
				Check(
					Rect("library-new-scene").Pos.Y < Left.Pos.Y
					&& Rect("library-new-item").Pos.Y < Right.Pos.Y
					&& State.Library.Edge == "16",
					"The creation row is missing or ignores global defaults."
				);
				
				Check(
					State.Thumbnails.CachedPaths.Length < 80
					&& !State.Thumbnails.CachedPaths.Any(a => a.Contains("a39_") || a.EndsWith("Scene_39.venv")),
					"The + tab eagerly loaded invisible previews."
				);
				
				var FirstTile = Rect(mVoxelLibrary.Id(false, Path.Combine(A, "a00_Item.vxx")) + "-preview");
				
				var FirstRows = Enumerable
				.Range(0, 40)
				.TakeWhile(
					I =>
					aContext.State.ElementRectsPrev.TryGetValue(
						new(mVoxelLibrary.Id(false, Path.Combine(A, $"a{I:D2}_Item.vxx")) + "-preview"),
						out var R
					)
					&& Math.Abs(R.Pos.X - FirstTile.Pos.X) < .01f
				)
				.Count();
				
				var NextColumn = Rect(
					mVoxelLibrary.Id(false, Path.Combine(A, $"a{FirstRows:D2}_Item.vxx")) + "-preview"
				);
				
				Check(
					FirstRows >= 2 && NextColumn.Pos.X > FirstTile.Pos.X && NextColumn.Pos.Y == FirstTile.Pos.Y,
					"Native-size tiles are not ordered top-to-bottom, then left-to-right."
				);
				
				Check(
					Math.Abs(FirstTile.Size.X * aContext.Scale - mVoxelThumbnails.cSize) < .01f
					&& FirstTile.Size.X == FirstTile.Size.Y,
					"Thumbnail tiles are rescaled instead of displaying at 100%."
				);
				
				Check(
					Rect("tab-plus").Pos.X - Rect("tab-" + InitialId).Pos.X < 200,
					"The + tab remains anchored to the right edge instead of the document row."
				);
				
				var Revision = State.Editor.Revision;
				Invoke(mVoxelLibrary.Id(false, Path.Combine(A, "a00_Item.vxx")) + "-select");
				
				Check(
					State.Documents.Count == 1
					&& State.Editor.Revision == Revision
					&& State.WorkspaceTab == mVoxelWorkspace.tTab.Library,
					"A single library click opened or edited a document."
				);
				
				Wheel("library-scene-grid", -1000);
				
				Check(
					FolderState.SceneScroll == FolderState.SceneScrollMax && FolderState.ItemScroll == 0,
					"Scene scrolling affected the item list."
				);
				
				Wheel("library-item-grid", -1000);
				
				Check(
					FolderState.ItemScroll == FolderState.ItemScrollMax,
					"Item scrolling did not reach the last row."
				);
				
				Invoke("library-folder-" + B);
				
				Check(
					State.Library.Folders[B].SceneScroll == 0 && State.Library.Folders[B].ItemScroll == 0,
					"Folder tabs shared scrolling state."
				);
				
				Invoke("library-folder-" + A);
				
				Check(
					FolderState.SceneScroll == FolderState.SceneScrollMax
					&& FolderState.ItemScroll == FolderState.ItemScrollMax,
					"Returning to a folder lost its scroll positions."
				);

				if (aScreenshots != null)
				{
					FolderState.SceneScroll = FolderState.ItemScroll = 0;
					Draw();
					
					foreach (var PathName in State.Thumbnails.CachedPaths.ToArray())
					{
						State.Thumbnails.GetFileForValidation(aContext.Renderer, PathName);
					}
					
					Capture("workspace-columns-" + (Native ? "gpu" : "cpu"));
				}

				Set("library-scene-filter", "Scene_00");
				Set("library-item-filter", "a00");
				
				if (aScreenshots != null)
				{
					Capture("workspace-library-" + (Native ? "gpu" : "cpu"));
				}
				
				Open(false, Path.Combine(A, "a00_Item.vxx"));
				
				Check(
					State.WorkspaceTab == mVoxelWorkspace.tTab.Document
					&& State.Documents.Count == 2
					&& State.File.Path == Path.Combine(A, "a00_Item.vxx")
					&& State.Editor.TargetBlock.GetLength(0) == 4,
					"Double-click did not load the item into its own tab."
				);
				
				Check(
					State.Editor.ZoomMode == mVoxelZoom.tZoomMode.Voxel
					&& State.Editor.RenderEnv.PatternFileWatcher.File.Name == "Patterns1_2x5.txt",
					"New tabs ignored global view defaults."
				);
				
				Invoke("tab-" + InitialId);
				
				Check(
					State.Editor.ZoomMode == mVoxelZoom.tZoomMode.Voxel
					&& State.Editor.RenderEnv.PatternFileWatcher.File.Name == "Patterns1_2x5.txt",
					"Existing tabs must share the global display settings."
				);
				
				Invoke("tab-plus");
				Open(true, Path.Combine(A, "Scene_00.venv"));
				
				Check(
					State.Scene?.Data.Instances.Count == 1 && State.File.AssetsDirectory == A,
					"Double-click did not load the scene from its folder."
				);
				
				Invoke("tab-plus");
				Invoke("library-folder-" + B);
				Invoke("library-new-item");
				
				Check(
					State.Scene == null
					&& State.Editor.TargetBlock.GetLength(0) == 16
					&& State.File.Path == null
					&& State.File.AssetsDirectory == B,
					"New item creation used the wrong folder or size."
				);
				
				Invoke("tab-plus");
				Set("library-edge", "bad");
				var Count = State.Documents.Count;
				Invoke("library-new-item");
				
				Check(
					State.Documents.Count == Count
					&& State.WorkspaceTab == mVoxelWorkspace.tTab.Library
					&& State.Library.Error.Length > 0,
					"An invalid item size created a document."
				);
				
				Invoke("library-new-scene");
				
				Check(
					State.Scene?.Data.Instances.Count == 0
					&& State.File.AssetsDirectory == B
					&& State.Scene.Metrics.Meter == 32,
					"New scene creation depends on item size or uses the wrong folder/grid."
				);
				
				State.ShowAssets = true;
				State.Dock.Query = "a00";
				State.Dock.LastScan = -1000;
				Invoke("dock-items");
				var Scene = State.Scene!;
				Scene.NeedsFit = false;
				Scene.Center = V3();
				Scene.Zoom = 1;
				Draw();
				var View = Center("viewport");
				var Card = Center("dock-image-a00");
				Button(true, Card);
				Button(false, Card);
				Draw();
				Draw();
				Button(true, View);
				Button(false, View);
				Draw();
				Scene.PlaceMode = true;
				Button(true, View);
				Button(false, View);
				Draw();
				
				Check(
					Scene.Data.Instances.Count == 0
					&& !State.History.CanUndo
					&& !aContext.State.ElementRectsPrev.ContainsKey(new("scene-add")),
					"Clicking an item, the scene or legacy placement mode added an instance."
				);
				
				Key(SDL.Keycode.Escape);
				Button(true, Card);
				SDL.RenderCoordinatesToWindow(aContext.Renderer, View.X, View.Y, out var VX, out var VY);
				var Move = new SDL.Event { Type = (tNat32)SDL.EventType.MouseMotion };
				Move.Motion.X = VX;
				Move.Motion.Y = VY;
				State.Events.Enqueue(Move);
				Button(false, View);
				Draw();
				Draw();
				
				Check(
					Scene.Data.Instances.Count == 1
					&& State.History.Index == 1
					&& !Scene.PlaceMode
					&& State.Dock.DragId.Length == 0,
					"Drag-and-drop did not create exactly one undoable instance."
				);
				
				Invoke("tab-plus");
				Count = State.Documents.Count;
				mVoxelEditorFiles.Request(State, aContext, mVoxelEditorFiles.tAction.Close);
				Draw();
				Invoke("library-new-scene");
				Invoke("tab-settings");
				
				Check(
					State.File.Dialog == mVoxelEditorFiles.tDialog.Unsaved
					&& State.Documents.Count == Count
					&& State.WorkspaceTab == mVoxelWorkspace.tTab.Library,
					"A modal close prompt allowed hidden library actions or a tab switch."
				);
				
				Invoke("file-cancel");
				Invoke("tab-settings");
				Key(SDL.Keycode.Tab, SDL.Keymod.LCtrl);
				
				Check(
					State.WorkspaceTab == mVoxelWorkspace.tTab.Document && State.ActiveDocument == 0,
					"Ctrl+Tab did not enter the first document after settings."
				);
				
				Invoke("tab-plus");
				Key(SDL.Keycode.Tab, SDL.Keymod.LCtrl);
				Check(State.WorkspaceTab == mVoxelWorkspace.tTab.Settings, "Ctrl+Tab did not wrap from + to settings.");
				
				if (aScreenshots != null)
				{
					Capture("workspace-settings-" + (Native ? "gpu" : "cpu"));
				}
				
				while (State.Documents.Count > 0)
				{
					mVoxelDocuments.Activate(State, State.Documents.Count - 1);
					mVoxelDocuments.RemoveActive(State);
				}
				
				Draw();
				
				Check(
					State.WorkspaceTab == mVoxelWorkspace.tTab.Library
					&& State.Documents.Count == 0
					&& Rect("tab-settings").Pos.X < Rect("tab-plus").Pos.X,
					"Closing the final document removed permanent tabs or created an unwanted model."
				);
				
				Invoke("library-new-scene");
				
				Check(
					State.Scene != null && State.Documents.Count == 1,
					"Creating a document after closing the last tab failed."
				);
				
				Check(
					!Native
					|| State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer
					&& State.Thumbnails.BufferCopyBytes == 0
					&& State.Thumbnails.Statistics!.ValidationReadBytes == 0,
					"The new workspace fell back from GPU or copied/read back preview buffers."
				);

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
			SDL.SetWindowSize(aContext.Window, 1280, 800);
			Directory.Delete(RootFolder, true);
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