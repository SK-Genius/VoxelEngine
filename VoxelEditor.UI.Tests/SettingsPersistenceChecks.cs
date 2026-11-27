using System;
using System.IO;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mVoxelDisplaySettings;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class SettingsPersistenceChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext)
	{
		var Checks = 0;
		var Root = Path.Combine(Path.GetTempPath(), "VoxelSettings-" + Guid.NewGuid().ToString("N"));
		var Assets = Path.Combine(Root, "Assets Ä = Test");
		Directory.CreateDirectory(Assets);
		SDL.GetWindowSize(aContext.Window, out var Width, out var Height);
		SDL.SetWindowSize(aContext.Window, 1600, 1800);
		
		try
		{
			foreach (var Native in new[] { false, true })
			{
				Console.WriteLine("Settings persistence: " + (Native ? "GPU" : "Software"));
				var AppFolder = Path.Combine(Root, Native ? "GPU" : "Software");
				Directory.CreateDirectory(AppFolder);
				foreach (var Pattern in Directory.EnumerateFiles(AppContext.BaseDirectory, "Patterns*.txt")) { File.Copy(Pattern, Path.Combine(AppFolder, Path.GetFileName(Pattern))); }
				var SettingsPath = Path.Combine(AppFolder, mVoxelSettings.cFileName);
				using var State = NewState();
				State.File.AssetsDirectory = AppFolder;
				foreach (var Kind in Enum.GetValues<tKind>()) { State.Settings.Profile(Kind).Pattern = Path.Combine(AppFolder, "Patterns4_6x9.txt"); }
				mVoxelSettings.Load(State, SettingsPath);
				InitializeRenderer(State, Native ? [] : ["--renderer=software"]);
				mVoxelWorkspace.Defaults(State);
				
				void Draw() => mVoxelEditorUI.Draw(State, aContext, mUIInput.tSnapshot.Empty);
				void Invoke(tText Id) { aContext.QueueUIAutomationRequest(new(new(Id), mUIAutomationShared.tAction.Invoke, null)); Draw(); Draw(); }
				void Set(tText Id, tText Text) { aContext.QueueUIAutomationRequest(new(new(Id), mUIAutomationShared.tAction.SetValue, Text)); Draw(); Draw(); }
				Draw();
				Check(File.Exists(SettingsPath) && State.Settings.Edge == 32 && State.SettingsFile.Error.Length == 0, "First launch must create default settings in the application folder.");
				Invoke("tab-settings");
				
				foreach (var Kind in Enum.GetValues<tKind>())
				{
					Invoke("settings-profile-" + Kind);
					Invoke("settings-depth-outlines");
					Invoke("settings-shadow-" + (Kind == tKind.Scene ? tShadowMode.Hard : tShadowMode.Soft));
					Invoke("settings-zoom");
					Invoke("settings-pattern-Patterns" + ((tInt32)Kind + 1) + "_" + new[] { "2x5", "3x7", "4x7", "6x9" }[(tInt32)Kind] + ".txt");
					Check(mJNI.ParseTree(mJNI.ToLines(File.ReadAllText(SettingsPath)), SettingsPath).ContainsKey(Kind.ToString()), "A display profile was not saved immediately: " + Kind);
				}
				
				Set("settings-folder", Assets);
				Invoke("settings-folder-apply");
				Set("settings-edge", "128");
				Invoke("settings-edge-apply");
				var Expected = File.ReadAllText(SettingsPath);
				var Fields = mJNI.ParseTree(mJNI.ToLines(Expected), SettingsPath);
				Check(mJNI.ToText(Fields["renderer"].Lines) == (Native ? "GPU" : "Software") && mJNI.ToText(Fields["itemEdge"].Lines) == "128" && mJNI.ToText(Fields["assetFolder"].Lines) == Assets, "Renderer, edge or Unicode asset folder was not saved as JNI.");
				Check(!Expected.Contains(AppFolder, StringComparison.OrdinalIgnoreCase), "Bundled pattern paths must remain portable relative to the application folder.");
				
				Set("settings-folder", Path.Combine(Root, "Not Applied"));
				Set("settings-edge", "999");
				Invoke("settings-edge-apply");
				Check(File.ReadAllText(SettingsPath) == Expected, "Draft or invalid input overwrote applied settings.");
				var Stamp = new DateTime(2001, 2, 3, 4, 5, 6, DateTimeKind.Utc);
				File.SetLastWriteTimeUtc(SettingsPath, Stamp);
				Draw();
				Draw();
				Check(File.GetLastWriteTimeUtc(SettingsPath) == Stamp, "Unchanged frames rewrote the settings file.");
				
				using var Restart = NewState();
				mVoxelSettings.Load(Restart, SettingsPath);
				InitializeRenderer(Restart, []);
				mVoxelWorkspace.Defaults(Restart);
				Check(Restart.SettingsFile.Error.Length == 0 && mVoxelSettings.Format(Restart.Settings, AppFolder) == Expected, "Restart lost settings or changed their values.");
				Check(Enum.GetValues<tKind>().All(Kind => Restart.Settings.Profile(Kind).DepthOutlines == (Kind != tKind.Voxel)), "Restart lost an independent outline preference.");
				Check((Restart.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer) == Native, "Restart ignored the saved renderer.");
				Check(Restart.File.AssetsDirectory == Assets && Restart.Settings.FolderText == Assets && Restart.Settings.EdgeText == "128", "Restart restored drafts instead of applied defaults.");
				Check(Restart.Editor.ZoomMode == mVoxelZoom.tZoomMode.Voxel && Restart.Editor.Shadow.Mode == tShadowMode.Soft && Restart.Editor.RenderEnv.PatternFileWatcher.File.Name == "Patterns1_2x5.txt", "The first voxel tab ignored the restored profile.");
				mVoxelDocuments.Add(Restart, mVoxelSprite.Create(1), null, new() { NeedsFit = false });
				mVoxelEditorUI.Draw(Restart, aContext, mUIInput.tSnapshot.Empty);
				Check(Restart.Scene!.ShadowMode == tShadowMode.Hard && Restart.Editor.ZoomMode == mVoxelZoom.tZoomMode.Voxel && Restart.Editor.RenderEnv.PatternFileWatcher.File.Name == "Patterns2_3x7.txt", "A new scene ignored its restored profile.");
				Check(Restart.History.Index == 0 && Restart.Editor.Revision == 0 && State.History.Index == 0, "Settings persistence changed document history.");
				mVoxelWorkspace.Show(Restart, mVoxelWorkspace.tTab.Library);
				Check(Restart.Library.Root == Assets && Restart.Library.Edge == "128", "New item defaults were not restored to the library.");
				Check(!UseGpu([], false) && UseGpu(["--renderer=gpu"], false) && !UseGpu(["--renderer=software"], true), "Explicit renderer arguments must override saved preferences.");
				ToggleRenderer(Restart);
				mVoxelEditorUI.Draw(Restart, aContext, mUIInput.tSnapshot.Empty);
				Fields = mJNI.ParseTree(mJNI.ToLines(File.ReadAllText(SettingsPath)), SettingsPath);
				Check(mJNI.ToText(Fields["renderer"].Lines) == (Native ? "Software" : "GPU"), "Changing the renderer did not update persisted settings.");
				Check(!Directory.EnumerateFiles(AppFolder, "*.tmp").Any(), "A successful save left a temporary file behind.");
				// Both states share this test file; only the restarted instance owns it now.
				State.SettingsFile.Path = null;
			}
			
			var BrokenPath = Path.Combine(Root, "broken.jni");
			
			foreach (var Broken in new[] { "renderer=Software\nitemEdge=899\n", "version=999\n", "renderer=Other\n", "Voxel:\n|zoomMode=Unknown\n", "Preview:\n|shadowMode=99\n", "Scene:\n|depthOutlines=invalid\n", "Scene:\n|pattern=missing.txt\n", "itemEdge=8\nitemEdge=81\n", "this is not JNI" })
			{
				File.WriteAllText(BrokenPath, Broken);
				using var State = NewState();
				mVoxelSettings.Load(State, BrokenPath);
				Check(State.SettingsFile.Error.Length > 0 && State.Settings.Edge == 32 && State.Settings.UseGpu, "Invalid settings must preserve defaults without partially applying the file.");
				mVoxelEditorUI.Draw(State, aContext, mUIInput.tSnapshot.Empty);
				Check(File.ReadAllText(BrokenPath) == Broken, "Loading invalid settings silently overwrote the original file.");
			}
			
			File.WriteAllText(BrokenPath, "version=1\nrenderer=Software\nitemEdge=8\nfutureSetting=value\n");
			
			using (var State = NewState())
			{
				mVoxelSettings.Load(State, BrokenPath);
				Check(State.SettingsFile.Error.Length == 0 && State.Settings.Edge == 8 && !State.Settings.UseGpu && State.Settings.Scene.ShadowMode == tShadowMode.Soft, "Partial settings must use defaults for missing fields and tolerate unknown fields.");
			}
			
			foreach (var Legacy in new[] { false, true })
			{
				File.WriteAllText(BrokenPath, "version=1\ndepthOutlines=" + Legacy + "\n");
				using var State = NewState();
				mVoxelSettings.Load(State, BrokenPath);
				Check(State.SettingsFile.Error.Length == 0 && State.Settings.Voxel.DepthOutlines == Legacy && !State.Settings.Scene.DepthOutlines && !State.Settings.Thumbnails.DepthOutlines && !State.Settings.Preview.DepthOutlines, "A legacy outline setting changed another profile.");
				State.SettingsFile.Path = null;
			}
			
			File.WriteAllText(BrokenPath, "depthOutlines=false\nVoxel:\n|depthOutlines=true\nScene:\n|depthOutlines=true\n");
			
			using (var State = NewState())
			{
				mVoxelSettings.Load(State, BrokenPath);
				Check(State.SettingsFile.Error.Length == 0 && State.Settings.Voxel.DepthOutlines && State.Settings.Scene.DepthOutlines, "Profile values must take precedence over the legacy outline field.");
				State.SettingsFile.Path = null;
			}
			
			var BlockedPath = Path.Combine(Root, "blocked.jni");
			Directory.CreateDirectory(BlockedPath);
			
			using (var State = NewState())
			{
				mVoxelSettings.Load(State, BlockedPath);
				mVoxelSettings.Save(State);
				Check(State.SettingsFile.Error.Length > 0 && State.SettingsFile.Saved == null && Directory.Exists(BlockedPath), "Write failures must be reported without damaging the existing target.");
				Check(!Directory.EnumerateFiles(Root, "*.tmp").Any(), "A failed save left a temporary file behind.");
			}
		}
		finally
		{
			SDL.SetWindowSize(aContext.Window, Width, Height);
			Directory.Delete(Root, true);
		}
		
		return Checks;
		
		tWindowState NewState() => new() { ActiveDocument = -1, Editor = mVoxelEditor.Create(V2(720, 640), 1), UIRenderer = aContext.Renderer };
		void Check(tBool Value, tText Message) { if (!Value) { throw new Exception(Message); } Checks++; }
	}
}