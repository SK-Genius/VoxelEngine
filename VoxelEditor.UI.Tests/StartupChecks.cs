using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mVoxelEditorWin;

internal static class StartupChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext, tText? aScreenshots)
	{
		var Checks = 0;
		var Folder = Path.Combine(Path.GetTempPath(), "VoxelStartup-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);
		var AtlasPath = Path.Combine(AppContext.BaseDirectory, "UI", "EditorIcons.png");
		var MapPath = Path.ChangeExtension(AtlasPath, ".jni");
		var Fields = mJNI.ParseTree(mJNI.ToLines(File.ReadAllText(MapPath)), MapPath);
		var Icons = mJNI.ParseTree(Fields["icons"].Lines, MapPath);
		var Names = Enum.GetValues<mVoxelIcons.tIcon>().Where(Name => Name <= mVoxelIcons.tIcon.Check).ToArray();
		Check(mJNI.ToText(Fields["tileSize"].Lines) == "48" && Icons.Count == Names.Length, "The PNG map must describe a 48x48 tile for every atlas icon.");
		var Indices = Icons.Values.Select(Entry => tInt32.Parse(mJNI.ToText(Entry.Lines), CultureInfo.InvariantCulture)).ToArray();
		Check(Indices.Distinct().Count() == Names.Length && Names.All(Name => Icons.ContainsKey(Name.ToString())), "Icon names or cell indices are missing or duplicated.");
		
		using (var Image = new Bitmap(AtlasPath))
		{
			var Columns = tInt32.Parse(mJNI.ToText(Fields["columns"].Lines), CultureInfo.InvariantCulture);
			Check(Image.Width == Columns * 48 && Image.Height == (Names.Length + Columns - 1) / Columns * 48, "Icon PNG dimensions do not match the JNI map.");
			
			foreach (var Index in Indices)
			{
				var Pixels = Enumerable.Range(0, 48 * 48).Select(I => Image.GetPixel(Index % Columns * 48 + I % 48, Index / Columns * 48 + I / 48)).ToArray();
				Check(Pixels.Any(P => P.A == 255) && Pixels.Any(P => P.A == 0) && Pixels.All(P => P.A is 0 or 255), "An icon is empty, opaque in its whole cell, or blurred instead of pixel-aligned.");
			}
		}
		
		try
		{
			foreach (var Native in new[] { false, true })
			{
				Console.WriteLine("Startup and icon atlas: " + (Native ? "GPU" : "Software"));
				using var State = new tWindowState { Editor = mVoxelEditor.Create(V2(720, 640), 1), UIRenderer = aContext.Renderer };
				State.File.AssetsDirectory = Folder;
				State.Settings.Folder = State.Settings.FolderText = Folder;
				State.Settings.Edge = 16;
				State.Settings.EdgeText = "16";
				InitializeRenderer(State, Native ? [] : ["--renderer=software"]);
				mVoxelWorkspace.Defaults(State);
				mVoxelWorkspace.Start(State);
				void Draw(mUIInput.tSnapshot? Input = null) => mVoxelEditorUI.Draw(State, aContext, Input ?? mUIInput.tSnapshot.Empty);
				void Invoke(tText Id) { aContext.QueueUIAutomationRequest(new(new(Id), mUIAutomationShared.tAction.Invoke, null)); Draw(); Draw(); }
				Draw();
				Draw();
				Draw();
				Check(State.WorkspaceTab == mVoxelWorkspace.tTab.Library && State.ActiveDocument == -1 && State.Documents.Count == 0 && State.NextDocumentId == 0, "Startup created an unwanted initial document instead of opening +.");
				Check(!mVoxelEditorFiles.IsDirty(State) && !aContext.State.ElementRectsPrev.ContainsKey(new("viewport")) && !aContext.State.ElementRectsPrev.ContainsKey(new("tab-1")), "Startup retained a hidden document viewport or unsaved item.");
				Check(aContext.State.ElementRectsPrev.ContainsKey(new("library-new-item")) && aContext.State.ElementRectsPrev.ContainsKey(new("library-new-scene")) && State.Library.Root == Folder && State.Library.Edge == "16", "Startup did not apply the configured library folder and item size.");
				var Gear = aContext.State.ElementRectsPrev[new("tab-settings")];
				var Plus = aContext.State.ElementRectsPrev[new("tab-plus")];
				Check(Gear.Size.X == 32 && Gear.Size.Y == 28 && Plus.Pos.X >= Gear.Pos.X + Gear.Size.X && Plus.Pos.X < 80, "The gear and + tabs overlap or waste the old settings-text width.");
				Check(aContext.UIAutomation.Nodes.Any(Node => Node.Id == new tUIId("tab-settings") && Node.Text == "Settings" && Node.Role == mUIAutomationShared.tRole.Button), "The gear tab lost its accessible name or button role.");
				var Texture = State.Icons.Texture(aContext.Renderer, mVoxelIcons.tIcon.Settings);
				Check(Texture != IntPtr.Zero && State.Icons.Texture(aContext.Renderer, mVoxelIcons.tIcon.Settings) == Texture, "The settings atlas texture is missing or is recreated on every frame.");
				Check(Enum.GetValues<mVoxelIcons.tIcon>().All(Name => State.Icons.Texture(aContext.Renderer, Name) != IntPtr.Zero), "An atlas icon cannot be loaded into an SDL texture.");
				
				if (State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer Gpu)
				{
					Check(Gpu.Statistics.Frames == 0 && Gpu.Statistics.VoxelUploadBytes == 0 && Gpu.BufferReadBytes == 0 && Gpu.BufferCopyBytes == 0, "Empty startup rendered, uploaded or read back a hidden voxel model.");
				}
				
				if (Native && aScreenshots != null) { Capture("startup-library-gpu"); }
				aContext.QueueUIAutomationRequest(new(new("tab-settings"), mUIAutomationShared.tAction.Focus, null));
				Draw();
				Draw(mUIInput.tSnapshot.Empty with { KeysPressed = [SDL.Keycode.Return] });
				Draw();
				Check(State.WorkspaceTab == mVoxelWorkspace.tTab.Settings && State.Documents.Count == 0, "The gear tab cannot be opened by keyboard or created a document.");
				if (Native && aScreenshots != null) { Capture("startup-settings-gpu"); }
				var Tab = new SDL.Event { Type = (tNat32)SDL.EventType.KeyDown };
				Tab.Key.Key = SDL.Keycode.Tab;
				Tab.Key.Mod = SDL.Keymod.LCtrl;
				State.Events.Enqueue(Tab);
				Draw();
				Check(State.WorkspaceTab == mVoxelWorkspace.tTab.Library && State.Documents.Count == 0, "Ctrl+Tab introduced a phantom document in an empty workspace.");
				Invoke("library-new-item");
				Check(State.Documents.Count == 1 && State.Documents[0].Id == 1 && State.Editor.TargetBlock.GetLength(0) == 16 && State.Editor.TargetBlock.Cast<mVoxelRenderer.tColor>().All(Color => Color.IsEmpty()), "Creating the first item retained a startup model or ignored library defaults.");
				mVoxelEditorFiles.Request(State, aContext, mVoxelEditorFiles.tAction.CloseTab);
				Draw();
				Check(State.WorkspaceTab == mVoxelWorkspace.tTab.Library && State.Documents.Count == 0 && State.ActiveDocument == -1, "Closing the first item recreated the unwanted startup document.");
				Invoke("library-new-scene");
				Check(State.Documents.Count == 1 && State.Scene != null && State.Scene.Data.Instances.Count == 0, "Creating the first scene from + failed.");
				
				void Capture(tText Name)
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
						
						try { Check(Surface != IntPtr.Zero && SDL.SaveBMP(Surface, Path.Combine(aScreenshots!, Name + ".bmp")), "Startup screenshot failed."); }
						finally { if (Surface != IntPtr.Zero) { SDL.DestroySurface(Surface); } }
					}
					finally { SDL.SetRenderTarget(aContext.Renderer, IntPtr.Zero); SDL.DestroyTexture(Target); }
				}
			}
		}
		finally { Directory.Delete(Folder, true); }
		
		return Checks;
		void Check(tBool Value, tText Message) { if (!Value) { throw new Exception(Message); } Checks++; }
	}
}