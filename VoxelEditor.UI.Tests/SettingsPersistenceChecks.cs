using System;
using System.IO;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mV3;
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
				
				void Draw(tWindowState? Window = null) => mVoxelEditorUI.Draw(Window ?? State, aContext, mUIInput.tSnapshot.Empty);
				void Invoke(tText Id, tWindowState? Window = null) { aContext.QueueUIAutomationRequest(new(new(Id), mUIAutomationShared.tAction.Invoke, null)); Draw(Window); Draw(Window); }
				void Set(tText Id, tText Text) { aContext.QueueUIAutomationRequest(new(new(Id), mUIAutomationShared.tAction.SetValue, Text)); Draw(); Draw(); }
				Draw();
				Check(File.Exists(SettingsPath) && State.Settings.Edge == 32 && State.SettingsFile.Error.Length == 0, "First launch must create default settings in the application folder.");
				Invoke("tab-settings");
				mPixelUpscale.tFilter Filter(tKind Kind) => Kind == tKind.VoxelSpace ? mPixelUpscale.tFilter.Bicubic : (mPixelUpscale.tFilter)(tInt32)Kind;
				
				foreach (var Kind in Enum.GetValues<tKind>())
				{
					Invoke("settings-profile-" + Kind);
					Invoke("settings-depth-outlines");
					Invoke("settings-smoothing");
					if (Kind is not (tKind.Voxel or tKind.VoxelSpace)) { Invoke("settings-point-lights"); }
					Invoke("settings-shadow-" + (Kind is tKind.Scene or tKind.VoxelSpace ? tShadowMode.Hard : tShadowMode.Soft));
					Invoke("settings-pixel-filter-" + Filter(Kind));
					if (Kind != tKind.VoxelSpace) { Invoke("settings-zoom"); }
					var Pattern = new[] { "1_2x5", "2_3x7", "3_4x7", "4_6x9", "4_6x9" }[(tInt32)Kind];
					Invoke("settings-pattern-Patterns" + Pattern + ".txt");
					Check(mJNI.ParseTree(mJNI.ToLines(File.ReadAllText(SettingsPath)), SettingsPath).ContainsKey(Kind.ToString()), "A display profile was not saved immediately: " + Kind);
				}
				
				Set("settings-folder", Assets);
				Invoke("settings-folder-apply");
				Set("settings-edge", "128");
				Invoke("settings-edge-apply");
				Invoke("lighting-ambient");
				Set("lighting-hex", "#183860");
				mVoxelEditorUI.Draw(State, aContext, mUIInput.tSnapshot.Empty with { KeysPressed = [SDL.Keycode.Return] });
				Invoke("lighting-directional");
				Set("lighting-hex", "#FF8030");
				Invoke("lighting-apply");
				var LightColors = new tLightColors(V3(24, 56, 96), V3(255, 128, 48));
				Check(State.Settings.LightColors == LightColors, "The lighting controls did not apply independent RGB colors.");
				Set("lighting-hex", "wrong");
				Invoke("lighting-apply");
				Check(State.Settings.LightPicker.Invalid && State.Settings.LightColors == LightColors, "Invalid color input replaced the directional light.");
				Invoke("lighting-directional");
				Invoke("viewport-background");
				Set("viewport-hex", "#203040");
				Invoke("viewport-apply");
				Invoke("viewport-grid");
				Set("viewport-hex", "#8090A0");
				Invoke("viewport-apply");
				Check(State.Settings.BackgroundColor == V3(32, 48, 64) && State.Settings.GridColor == V3(128, 144, 160), "Viewport color controls did not apply independent colors.");
				Invoke("viewport-grid");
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
				Check(Restart.Settings.BackgroundColor == V3(32, 48, 64) && Restart.Settings.GridColor == V3(128, 144, 160), "Restart lost viewport colors.");
				Check(Restart.Settings.LightColors == LightColors, "Restart lost the lighting colors.");
				Check(Enum.GetValues<tKind>().All(Kind => Restart.Settings.Profile(Kind).DepthOutlines == (Kind != tKind.Voxel)), "Restart lost an independent outline preference.");
				Check(Enum.GetValues<tKind>().All(Kind => Restart.Settings.Profile(Kind).Smoothing == (Kind == tKind.Voxel) && Restart.Settings.Profile(Kind).PointLights == (Kind is tKind.Voxel or tKind.VoxelSpace)), "Restart lost smoothing or point light preferences.");
				Check(Enum.GetValues<tKind>().All(Kind => Restart.Settings.Profile(Kind).PixelFilter == Filter(Kind)), "Restart lost the per-profile pixel filter.");
				Check((Restart.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer) == Native, "Restart ignored the saved renderer.");
				Check(Restart.File.AssetsDirectory == Assets && Restart.Settings.FolderText == Assets && Restart.Settings.EdgeText == "128", "Restart restored drafts instead of applied defaults.");
				Check(Restart.Editor.ZoomMode == mVoxelZoom.tZoomMode.Voxel && Restart.Editor.Shadow.Mode == tShadowMode.Soft && Restart.Editor.RenderEnv.PatternFileWatcher.File.Name == "Patterns1_2x5.txt", "The first voxel tab ignored the restored profile.");
				mVoxelDocuments.Add(Restart, mVoxelSprite.Create(1), null, new() { NeedsFit = false });
				mVoxelEditorUI.Draw(Restart, aContext, mUIInput.tSnapshot.Empty);
				Check(Restart.Scene!.ShadowMode == tShadowMode.Hard && Restart.Editor.ZoomMode == mVoxelZoom.tZoomMode.Voxel && Restart.Editor.RenderEnv.PatternFileWatcher.File.Name == "Patterns2_3x7.txt", "A new scene ignored its restored profile.");
				Check(aContext.State.ElementRectsPrev.ContainsKey(new("panel-Display")) && !aContext.State.ElementRectsPrev.ContainsKey(new("display-zoom")), "The item display settings must start collapsed.");
				mVoxelDocuments.Add(Restart, mVoxelSprite.Create(1), null, new() { NeedsFit = false });
				Invoke("panel-Display", Restart);
				Check(!aContext.State.ElementRectsPrev.ContainsKey(new("display-quad-view")), "The scene fold offered the voxel-only view setting.");
				Invoke("display-zoom", Restart);
				Invoke("display-shadow-Off", Restart);
				Invoke("display-depth-outlines", Restart);
				Invoke("display-pattern-Patterns3_4x7.txt", Restart);

				Check(
					Restart.Documents.All(
						Doc => Doc.Scene!.ShadowMode == tShadowMode.Off
						&& Doc.Editor.ZoomMode == mVoxelZoom.tZoomMode.Pixel
						&& Doc.Editor.RenderEnv.PatternFileWatcher.File.Name == "Patterns3_4x7.txt"
					),
					"The scene fold failed to update all open scene tabs."
				);

				Check(Restart.Settings.DisplayContext == tKind.VoxelSpace && !Restart.Settings.Scene.DepthOutlines && Restart.Settings.Preview.DepthOutlines, "The scene fold used the area selected in Settings.");
				mVoxelDocuments.Add(Restart, mVoxelSprite.Create(1), null);
				Draw(Restart);
				Invoke("panel-Display", Restart);
				Check(Restart.Editor.ZoomMode == mVoxelZoom.tZoomMode.Voxel && Restart.Editor.RenderEnv.PatternFileWatcher.File.Name == "Patterns1_2x5.txt", "The scene fold changed the voxel profile.");
				Invoke("display-profile-space", Restart);
				Invoke("display-pixel-filter-Hq3x", Restart);
				Check(Restart.Settings.Voxel.PixelFilter == mPixelUpscale.tFilter.Block && Restart.Settings.VoxelSpace.PixelFilter == mPixelUpscale.tFilter.Hq3x, "The voxel fold must edit the selected view.");
				Invoke("display-profile-editing", Restart);
				Invoke("display-quad-view", Restart);
				Check(mVoxelQuadView.Enabled(Restart) && Restart.QuadView.Initialized, "The voxel fold did not switch to four views.");
				mVoxelLayers.State(Restart).Enabled = true;
				mVoxelZoomUI.SetSceneScale(Restart, 3);
				Draw(Restart);
				var Editing = mVoxelZoomUI.Capture(Restart);
				var Panes = mVoxelQuadView.CaptureViewSettings(Restart)!;
				var Space = new SDL.Event { Type = (tNat32)SDL.EventType.KeyDown };
				Space.Key.Key = SDL.Keycode.Space;
				Restart.Events.Enqueue(Space);
				Draw(Restart);
				Check(Restart.HeldScaling.HasValue, "Space keydown did not enter preview.");
				Check(Restart.Editor.ZoomMode == mVoxelZoom.tZoomMode.Pixel, "The Space preview did not use pixel zoom.");
				Check(Restart.Editor.RenderEnv.PatternFileWatcher.File.Name == "Patterns4_6x9.txt", "The Space preview did not use its own pattern.");
				Check(Restart.Editor.Shadow.Mode == tShadowMode.Hard, "The Space preview did not use hard shadows.");
				Check(!Restart.Editor.ShowSmoothing, "The Space preview ignored its smoothing preference.");
				Check(Restart.Editor.RenderEnv.DepthOutlineThreshold > 0, "The Space preview ignored its outline preference.");
				Check(Restart.FilteredViews[Restart.QuadView.Active].Active && Restart.QuadView.Panes.All(P => P.ZoomMode == mVoxelZoom.tZoomMode.Pixel), "The held pixel filter or zoom mode did not reach the four-view editor.");
				Space.Type = (tNat32)SDL.EventType.KeyUp;
				Restart.Events.Enqueue(Space);
				Draw(Restart);
				Check(!Restart.HeldScaling.HasValue && Editing == mVoxelZoomUI.Capture(Restart) && Panes.SequenceEqual(mVoxelQuadView.CaptureViewSettings(Restart)!) && Restart.Editor.RenderEnv.PatternFileWatcher.File.Name == "Patterns1_2x5.txt" && Restart.Editor.Shadow.Mode == tShadowMode.Soft && Restart.Editor.ShowSmoothing && Restart.Editor.RenderEnv.DepthOutlineThreshold == 0, "Releasing Space did not restore the editing profile and pane scales.");
				Invoke("display-quad-view", Restart);
				Invoke("panel-Properties", Restart);
				Check(!aContext.State.ElementRectsPrev.ContainsKey(new("display-quad-view")), "Display controls remained visible after switching panels.");
				Check(File.ReadAllText(SettingsPath) == mVoxelSettings.Format(Restart.Settings, AppFolder), "Item display changes were not persisted as global settings.");
				Check(Restart.Documents.All(Doc => Doc.History.Index == 0 && Doc.Editor.Revision == 0) && State.History.Index == 0, "Display settings changed document history.");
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
				Check(State.Settings.LightColors == tLightColors.Default, "Legacy settings changed the default lighting.");
				Check(Enum.GetValues<tKind>().All(Kind => State.Settings.Profile(Kind).Smoothing == (Kind != tKind.Voxel) && State.Settings.Profile(Kind).PointLights), "Legacy settings changed the original smoothing defaults.");
				Check(Enum.GetValues<tKind>().All(Kind => State.Settings.Profile(Kind).PixelFilter == mPixelUpscale.tFilter.Block), "Legacy settings changed the default pixel filter.");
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