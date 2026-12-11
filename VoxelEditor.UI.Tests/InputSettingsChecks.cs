using System;
using System.IO;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mVoxelEditorWin;
using static mVoxelToolCatalog;

internal static class InputSettingsChecks
{
	internal static tInt32 Run(mUIContext.tUIContext Context)
	{
		var Checks = 0;
		var Root = Path.Combine(Path.GetTempPath(), "VoxelInputSettings-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Root);
		SDL.GetWindowSize(Context.Window, out var Width, out var Height);
		SDL.SetWindowSize(Context.Window, 1280, 800);
		
		try
		{
			foreach (var Native in new[] { false, true })
			{
				Console.WriteLine("Global input settings: " + (Native ? "GPU" : "Software"));
				var Folder = Path.Combine(Root, Native ? "GPU" : "Software");
				Directory.CreateDirectory(Folder);
				foreach (var Pattern in Directory.EnumerateFiles(AppContext.BaseDirectory, "Patterns*.txt")) { File.Copy(Pattern, Path.Combine(Folder, Path.GetFileName(Pattern))); }
				var PathName = Path.Combine(Folder, mVoxelSettings.cFileName);
				var Legacy = Path.Combine(Folder, "tool-shortcuts.jni");
				var Mesh = Path.Combine(Folder, "triangle.obj");
				File.WriteAllText(Legacy, "1=Erase\n5=Planes\n0=Paint\n");
				File.WriteAllText(Mesh, "v 0 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 3\n");
				using var S = NewState(Folder);
				if (Native) { File.WriteAllText(PathName, "version=1\nrenderer=GPU\n"); }
				mVoxelSettings.Load(S, PathName, Legacy);
				InitializeRenderer(S, [Native ? "--renderer=gpu" : "--renderer=software"]);
				mVoxelDocuments.Add(S, mVoxelSprite.Create(8), null);
				void Draw(tWindowState? State = null) { mVoxelEditorUI.Draw(State ?? S, Context, mUIInput.tSnapshot.Empty); }
				void Invoke(tText Id) { Context.QueueUIAutomationRequest(new(new(Id), mUIAutomationShared.tAction.Invoke, null)); Draw(); Draw(); }
				Draw();
				Check(S.SettingsFile.Error.Length == 0 && S.Tools.Slots[0] == tTool.Erase && S.Tools.Slots[4] == null && S.Tools.Slots[9] == tTool.Paint, "Legacy shortcut migration lost assignments or retained plane mode as a tool.");
				Invoke("edit-mode-Paint");
				var Key = new SDL.Event { Type = (tNat32)SDL.EventType.KeyDown };
				Key.Key.Key = (SDL.Keycode)'0';
				Key.Key.Mod = SDL.Keymod.LCtrl;
				S.Events.Enqueue(Key);
				Draw();
				mVoxelMouseBindings.Assign(S, tTool.Pan, 2);
				mVoxelMouseBindings.Assign(S, tTool.Selection, 3);
				mVoxelSelection.Tool(S, mVoxelSelection.tTool.Deselect);
				Draw();
				Invoke("mouse-middle");
				Check(S.Settings.MouseBindings.Voxel.SelectedButton == 2 && S.Settings.MouseBindings.Voxel.Bindings[2]?.Selection == mVoxelSelection.tTool.Deselect, "The selected button or selection variant was not remembered.");
				mVoxelDocuments.Add(S, mVoxelSprite.Create(8), null);
				Check(S.MouseTools.SelectedButton == 2 && S.MouseTools.Bindings[0]?.Tool == tTool.Paint && S.MouseTools.Bindings[1]?.Tool == tTool.Pan && S.MouseTools.Bindings[2]?.Selection == mVoxelSelection.tTool.Deselect, "A new voxel document ignored global input defaults.");
				mVoxelMouseBindings.Assign(S, tTool.Pick, 1);
				Draw();
				var Expected = File.ReadAllText(PathName);
				var Stamp = new DateTime(2001, 2, 3, 4, 5, 6, DateTimeKind.Utc);
				File.SetLastWriteTimeUtc(PathName, Stamp);
				mVoxelDocuments.Activate(S, 0);
				Draw();
				Draw();
				Check(S.MouseTools.SelectedButton == 2 && S.MouseTools.Bindings[0]?.Tool == tTool.Paint && S.MouseTools.Mode == mVoxelMouseTools.tMode.Pan, "Switching tabs lost document-local input state.");
				Check(File.ReadAllText(PathName) == Expected && File.GetLastWriteTimeUtc(PathName) == Stamp, "Unchanged frames or tab activation overwrote the latest global defaults.");
				mVoxelDocuments.Add(S, mVoxelSprite.Create(1), null, new() { NeedsFit = false });
				Check(S.MouseTools.Bindings[0]?.Tool == tTool.SelectObjects && S.MouseTools.Bindings[1] == null, "A scene inherited voxel tools.");
				mVoxelMouseBindings.Assign(S, tTool.Place, 1);
				mVoxelMouseBindings.Assign(S, tTool.Move, 2);
				mVoxelMouseBindings.Assign(S, tTool.Rotate, 3);
				Check(mVoxelMeshImport.Open(S, Mesh), S.File.Error);
				Check(S.MouseTools.Bindings[0]?.Tool == tTool.TransformMesh && S.MouseTools.Bindings[1] == null, "Mesh import inherited scene tools.");
				mVoxelMouseBindings.Assign(S, tTool.Orbit, 2);
				mVoxelMouseBindings.Assign(S, tTool.Pan, 3);
				Draw();
				Expected = File.ReadAllText(PathName);
				Check(Expected.Contains("toolShortcuts:\n") && Expected.Contains("mouseBindings:\n") && !Directory.EnumerateFiles(Folder, "*.tmp").Any(), "Input settings were not saved atomically in the global file.");
				File.WriteAllText(Legacy, "1=Build\n0=Erase\n");
				S.SettingsFile.Path = null;
				using var Restart = NewState(Folder);
				mVoxelSettings.Load(Restart, PathName, Legacy);
				InitializeRenderer(Restart, []);
				mVoxelWorkspace.Start(Restart);
				Draw(Restart);
				Check(Restart.SettingsFile.Error.Length == 0 && File.ReadAllText(PathName) == Expected && Restart.Tools.Slots[0] == tTool.Erase && Restart.Tools.Slots[9] == tTool.Paint, "Restart or legacy import replaced saved global shortcuts.");
				mVoxelDocuments.Add(Restart, mVoxelSprite.Create(8), null);
				Draw(Restart);
				Check(Restart.MouseTools.SelectedButton == 1 && Restart.Editor.EditMode == mVoxelEditor.tEditMode.Pick && Restart.MouseTools.Bindings[1]?.Tool == tTool.Pan && Restart.MouseTools.Bindings[2]?.Selection == mVoxelSelection.tTool.Deselect, "Restart lost voxel button assignments or their selection variant.");
				mVoxelDocuments.Add(Restart, mVoxelSprite.Create(1), null, new() { NeedsFit = false });
				Draw(Restart);
				Check(Restart.MouseTools.SelectedButton == 3 && Restart.MouseTools.Mode == mVoxelMouseTools.tMode.Rotate && Restart.MouseTools.Bindings[0]?.Tool == tTool.Place && Restart.MouseTools.Bindings[1]?.Tool == tTool.Move, "Restart lost scene input defaults.");
				Check(mVoxelMeshImport.Open(Restart, Mesh), Restart.File.Error);
				Draw(Restart);
				Check(Restart.MouseTools.SelectedButton == 3 && Restart.MouseTools.Mode == mVoxelMouseTools.tMode.Pan && Restart.MouseTools.Bindings[0]?.Tool == tTool.TransformMesh && Restart.MouseTools.Bindings[1]?.Tool == tTool.Orbit, "Restart lost mesh input defaults.");
				Check(Restart.Documents.All(D => !D.History.CanUndo) && S.Documents.All(D => !D.History.CanUndo), "Input settings changed document history.");
				Restart.SettingsFile.Path = null;
				
				// Validate the full file before installing any preference.
				foreach (var Invalid in new[] { "mouseBindings:\n|Voxel:\n||selectedButton=4\n", "mouseBindings:\n|Voxel:\n||left=Unknown\n", "mouseBindings:\n|Voxel:\n||left=Move\n", "toolShortcuts:\n|0=999\n", "mouseBindings:\n|Voxel:\n||left=Selection\n||leftSelection=Transform\n" })
				{
					var Broken = "renderer=Software\n" + Invalid;
					File.WriteAllText(PathName, Broken);
					using var Bad = NewState(Folder);
					mVoxelSettings.Load(Bad, PathName, Legacy);
					mVoxelSettings.Save(Bad);
					Check(Bad.SettingsFile.Error.Length > 0 && Bad.Settings.UseGpu && Bad.Tools.Slots[0] == tTool.Build && Bad.Settings.MouseBindings.Voxel.Bindings[0]?.Tool == tTool.Build && File.ReadAllText(PathName) == Broken, "Invalid input settings were applied partially or overwritten.");
					Bad.SettingsFile.Path = null;
				}
				
				File.WriteAllText(PathName, "version=1\ntoolShortcuts:\n|1=Empty\n|0=Planes\nmouseBindings:\n|Voxel:\n||selectedButton=3\n||left=Empty\n||right=Planes\n");
				using var Empty = NewState(Folder);
				mVoxelSettings.Load(Empty, PathName, Legacy);
				InitializeRenderer(Empty, [Native ? "--renderer=gpu" : "--renderer=software"]);
				mVoxelDocuments.Add(Empty, mVoxelSprite.Create(8), null);
				Draw(Empty);
				Draw(Empty);
				Check(Empty.SettingsFile.Error.Length == 0 && Empty.Tools.Slots[0] == null && Empty.Tools.Slots[9] == null && Empty.MouseTools.Bindings.All(B => B == null) && Empty.Settings.MouseBindings.Voxel.Bindings.All(B => B == null), "Empty or retired mappings were repopulated on load.");
			}
		}
		finally
		{
			SDL.SetWindowSize(Context.Window, Width, Height);
			Directory.Delete(Root, true);
		}
		
		return Checks;
		
		tWindowState NewState(tText Folder)
		{
			var S = new tWindowState { ActiveDocument = -1, Editor = mVoxelEditor.Create(V2(640), 1), UIRenderer = Context.Renderer };
			S.File.AssetsDirectory = S.Settings.Folder = S.Settings.FolderText = Folder;
			foreach (var Kind in Enum.GetValues<mVoxelDisplaySettings.tKind>()) { S.Settings.Profile(Kind).Pattern = Path.GetFullPath(S.Settings.Profile(Kind).Pattern, AppContext.BaseDirectory); }
			return S;
		}
		
		void Check(tBool Value, tText Message) { if (!Value) { throw new Exception(Message); } Checks++; }
	}
}