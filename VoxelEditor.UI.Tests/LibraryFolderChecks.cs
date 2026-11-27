using System;
using System.Drawing;
using System.IO;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mVoxelEditorWin;

internal static class LibraryFolderChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext, tText? aScreenshots)
	{
		var Checks = 0;
		var Root = Path.Combine(Path.GetTempPath(), "VoxelLibraryFolders-" + Guid.NewGuid().ToString("N"));
		var AssetsRoot = Path.Combine(Root, "Assets");
		var First = Path.Combine(AssetsRoot, "First");
		var Second = Path.Combine(AssetsRoot, "Second");
		var Preview = Path.Combine(First, "Vorschau");
		var Images = Path.Combine(AssetsRoot, "Images");
		var Parts = Path.Combine(First, "Parts");
		var Empty = Path.Combine(AssetsRoot, "Empty");
		var Hidden = Path.Combine(AssetsRoot, ".hidden");
		var Custom = Path.Combine(Root, "Custom");
		var RealPreviewLibrary = Path.Combine(Custom, "Vorschau");
		foreach (var Folder in new[] { First, Second, Preview, Images, Parts, Empty, Hidden, Custom, RealPreviewLibrary }) { Directory.CreateDirectory(Folder); }
		
		try
		{
			var Data = mVoxelSprite.Create(4);
			Data[1, 1, 1] = mVoxelRenderer.RGB(4, 2, 1);
			var Item = Path.Combine(First, "a_Item.vxx");
			var Other = Path.Combine(Second, "b_Item.vxx");
			var Part = Path.Combine(Parts, "part_Part.vxx");
			foreach (var PathName in new[] { Item, Other, Part, Path.Combine(Hidden, "hidden_Item.vxx"), Path.Combine(RealPreviewLibrary, "real_Item.vxx") }) { mVoxelSprite.Save(PathName, Data); }
			mVoxelEnvironment.Save(Path.Combine(First, "Scene.venv"), new() { Assets = ["a"], Instances = [new()] });
			File.WriteAllText(Path.Combine(Preview, "preview.png"), "Preview-only directory");
			File.WriteAllText(Path.Combine(Images, "image.bmp"), "Image-only directory");
			Check(!File.Exists(Path.Combine(First, "Haus_Set.json")) && !File.Exists(Path.Combine(Second, "Haus_Set.json")), "The regression fixture must not depend on a catalog.");
			
			var SettingsPath = Path.Combine(Root, "settings.jni");
			File.WriteAllText(SettingsPath, "version=1\nassetFolder=" + Path.Combine(Root, "RemovedLibrary") + "\n");
			
			using (var Reloaded = new tWindowState())
			{
				mVoxelSettings.Load(Reloaded, SettingsPath);
				Check(Reloaded.SettingsFile.Error.Length == 0 && Reloaded.Settings.Folder == mVoxelEditorFiles.FindAssetsDirectory() && Reloaded.File.AssetsDirectory == Reloaded.Settings.Folder, "A moved or missing saved library folder did not fall back to the Assets root.");
			}
			
			foreach (var Native in new[] { false, true })
			{
				Console.WriteLine("Library folder discovery: " + (Native ? "GPU" : "Software"));
				using var State = new tWindowState { Editor = mVoxelEditor.Create(V2(720, 640), 1), UIRenderer = aContext.Renderer };
				State.File.AssetsDirectory = First;
				State.Settings.Folder = State.Settings.FolderText = First;
				InitializeRenderer(State, Native ? [] : ["--renderer=software"]);
				mVoxelWorkspace.Start(State);
				void Draw() => mVoxelEditorUI.Draw(State, aContext, mUIInput.tSnapshot.Empty);
				void Invoke(tText Id) { aContext.QueueUIAutomationRequest(new(new(Id), mUIAutomationShared.tAction.Invoke, null)); Draw(); Draw(); }
				void Set(tText Id, tText Text) { aContext.QueueUIAutomationRequest(new(new(Id), mUIAutomationShared.tAction.SetValue, Text)); Draw(); Draw(); }
				Draw();
				Draw();
				var Paths = mVoxelLibrary.Directories(State);
				Check(Paths.SequenceEqual(Directory.EnumerateDirectories(AssetsRoot).Order(StringComparer.OrdinalIgnoreCase)), "Library tabs must list every immediate Assets subfolder without hardcoded names or content filters.");
				Check(!Paths.Contains(Preview) && !Paths.Contains(Parts) && !Paths.Contains(AssetsRoot), "Nested folders or the Assets root became top-level library tabs.");
				Check(aContext.State.ElementRectsPrev.ContainsKey(new("library-folder-" + First)) && !aContext.State.ElementRectsPrev.ContainsKey(new("library-folder-" + Preview)), "The visible folder tabs do not match the discovered asset libraries.");
				var Libraries = mVoxelEditorFiles.AssetDirectories(State);
				Check(Libraries.SequenceEqual(Paths), "The file picker does not expose all sibling asset folders.");
				
				using (var Screenshot = new Bitmap(8, 8))
				using (var Capture = mVoxelBugReports.CaptureState(State, aContext, Screenshot))
				{
					Check(Capture.State.GetProperty("documents").GetArrayLength() == 0 && Capture.Files.Count == 0 && Capture.State.GetProperty("ui").GetProperty("activeDocument").GetInt32() == -1, "A report from the empty + tab fabricated an initial voxel document.");
				}
				
				if (Native && aScreenshots != null) { CaptureImage("library-roots-gpu"); }
				Set("library-item-filter", "a");
				SelectFolder(Second);
				Check(State.Library.Directory == Second && State.Library.Folders[Second].Items.Contains(Other) && !State.Library.Folders[Second].Items.Contains(Item), "Switching folders did not display its actual item files.");
				Set("library-item-filter", "b");
				SelectFolder(First);
				Check(State.Library.Folders[First].ItemQuery == "a" && State.Library.Folders[Second].ItemQuery == "b" && !State.History.CanUndo, "Switching libraries lost independent filters or changed document history.");
				mVoxelEditorFiles.OpenPath(State, Part);
				mVoxelWorkspace.Show(State, mVoxelWorkspace.tTab.Library);
				Draw();
				Libraries = mVoxelEditorFiles.AssetDirectories(State);
				Check(Libraries.Contains(First) && Libraries.Contains(Second), "Opening a nested asset folder hid the configured sibling libraries.");
				State.Settings.Folder = Custom;
				State.Library.Root = State.Library.Directory = Custom;
				Draw();
				Check(mVoxelLibrary.Directories(State).Contains(RealPreviewLibrary), "A directory named Vorschau containing real voxel items was hidden by name instead of content.");
				State.Settings.Folder = Empty;
				State.Library.Root = State.Library.Directory = Empty;
				Draw();
				Check(mVoxelLibrary.Directories(State).Contains(Empty) && State.Library.Directory == Empty, "An explicitly configured empty library cannot be used to create its first item.");
				State.Settings.Folder = First;
				State.Library.Root = First.ToUpperInvariant() + Path.DirectorySeparatorChar;
				State.Library.Directory = First;
				Draw();
				Paths = mVoxelLibrary.Directories(State);
				Check(Paths.Count(PathName => PathName.Equals(First, StringComparison.OrdinalIgnoreCase)) == 1, "Case or a trailing separator duplicated a folder tab.");
				var Added = Path.Combine(AssetsRoot, "Added-" + Native);
				Directory.CreateDirectory(Added);
				State.Library.Root = AssetsRoot;
				State.Library.LastDirectoryScan = -1000;
				Draw();
				Check(mVoxelLibrary.Directories(State).Contains(Added) && mVoxelEditorFiles.AssetDirectories(State).Contains(Added), "A new empty Assets subfolder was not discovered by the library and file picker.");
				Check(File.ReadAllBytes(Item).SequenceEqual(File.ReadAllBytes(Other)), "Browsing libraries modified an item file.");
				
				void SelectFolder(tText PathName)
				{
					while (State.Library.FolderPage > 0) { Invoke("library-folder-prev"); }
					var Id = "library-folder-" + PathName;
					for (var Page = 0; Page < Paths.Length && !aContext.State.ElementRectsPrev.ContainsKey(new(Id)); Page++) { Invoke("library-folder-next"); }
					Check(aContext.State.ElementRectsPrev.ContainsKey(new(Id)), "Folder paging did not expose the requested library tab.");
					Invoke(Id);
				}
				
				void CaptureImage(tText Name)
				{
					Directory.CreateDirectory(aScreenshots!);
					SDL.GetCurrentRenderOutputSize(aContext.Renderer, out var W, out var H);
					var Target = SDL.CreateTexture(aContext.Renderer, SDL.PixelFormat.ARGB8888, SDL.TextureAccess.Target, W, H);
					
					try
					{
						if (Target == IntPtr.Zero || !SDL.SetRenderTarget(aContext.Renderer, Target)) { throw new Exception(SDL.GetError()); }
						SDL.SetRenderScale(aContext.Renderer, aContext.Scale, aContext.Scale);
						Draw();
						var Surface = SDL.RenderReadPixels(aContext.Renderer, null);
						
						try { Check(Surface != IntPtr.Zero && SDL.SaveBMP(Surface, Path.Combine(aScreenshots!, Name + ".bmp")), "Library folder screenshot failed."); }
						finally { if (Surface != IntPtr.Zero) { SDL.DestroySurface(Surface); } }
					}
					finally { SDL.SetRenderTarget(aContext.Renderer, IntPtr.Zero); SDL.DestroyTexture(Target); }
				}
			}
		}
		finally { Directory.Delete(Root, true); }
		
		return Checks;
		void Check(tBool Value, tText Message) { if (!Value) { throw new Exception(Message); } Checks++; }
	}
}