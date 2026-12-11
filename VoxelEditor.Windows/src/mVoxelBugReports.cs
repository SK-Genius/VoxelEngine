using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class mVoxelBugReports
{
	internal sealed class tState
	{
		internal tBool Pending;
		internal tBool Open;
		internal tText LastSaved = "";
		internal tText Error = "";
		internal readonly Queue<object> Inputs = new();
		// Explicit test seams; production never calls GPU validation readbacks.
		internal Func<Bitmap>? ScreenshotForValidation;
		internal Action<tCapture>? PresentForValidation;
	}

	internal sealed class tCapture : IDisposable
	{
		internal required Bitmap Screenshot;
		internal required DateTimeOffset Created;
		internal required JsonElement State;
		internal readonly Dictionary<tText, tNat8[]> Files = new(StringComparer.OrdinalIgnoreCase);
		internal readonly List<tText> Errors = new();
		public void Dispose() => Screenshot.Dispose();
	}

	internal static readonly JsonSerializerOptions Json = new()
	{
		WriteIndented = true,
		IncludeFields = true,
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
	};

	internal static tBool Event(tWindowState aState, SDL.Event aEvent)
	{
		var Kind = (SDL.EventType)aEvent.Type;
		var Key = Kind is SDL.EventType.KeyDown or SDL.EventType.KeyUp;
		
		// Keep commands/button transitions, rather than filling the trace with
		// idle mouse motion. The current mouse/pointer state is captured separately.
		if (Key || Kind is SDL.EventType.MouseButtonDown or SDL.EventType.MouseButtonUp or SDL.EventType.MouseWheel or SDL.EventType.WindowFocusLost)
		{
			aState.BugReports.Inputs.Enqueue(
				new
				{
					milliseconds = aState.Clock.ElapsedMilliseconds,
					type = Kind.ToString(),
					key = Key ? aEvent.Key.Key.ToString() : null,
					modifiers = Key ? aEvent.Key.Mod.ToString() : null,
					repeat = Key && aEvent.Key.Repeat,
					button = Kind is SDL.EventType.MouseButtonDown or SDL.EventType.MouseButtonUp ? (tInt32?)aEvent.Button.Button : null,
					x = Kind is SDL.EventType.MouseButtonDown or SDL.EventType.MouseButtonUp ? (tReal32?)aEvent.Button.X : null,
					y = Kind is SDL.EventType.MouseButtonDown or SDL.EventType.MouseButtonUp ? (tReal32?)aEvent.Button.Y : null,
					wheel = Kind == SDL.EventType.MouseWheel ? (tReal32?)aEvent.Wheel.Y : null,
				}
			);
			
			while (aState.BugReports.Inputs.Count > 256) { aState.BugReports.Inputs.Dequeue(); }
		}
		
		if (!Key || aEvent.Key.Key != SDL.Keycode.F12) { return false; }
		if (Kind == SDL.EventType.KeyDown && !aEvent.Key.Repeat && !aState.BugReports.Open) { aState.BugReports.Pending = true; }
		return true;
	}

	internal static void DrawTools(mRef.tRef<tUIPanel> aPanel, tWindowState aState)
	{
		if (mVoxelChrome.Button(aPanel, aState, "bug-report", mVoxelIcons.tIcon.BugReport, "Capture bug report", "Capture bug report | F12", aCaption: "Capture report")) { aState.BugReports.Pending = true; }
		
		if (aState.BugReports.LastSaved.Length > 0)
		{
			if (mVoxelChrome.Button(aPanel, aState, "bug-report-folder", mVoxelIcons.tIcon.Folder, "Open report folder", "Open report folder"))
			{
				try { Process.Start(new ProcessStartInfo(aState.BugReports.LastSaved) { UseShellExecute = true }); }
				catch (Exception Error) { aState.BugReports.Error = Error.Message; }
			}
		}
		
		if (aState.BugReports.Error.Length > 0) { aPanel.AddText("Bug report: " + aState.BugReports.Error[..Math.Min(32, aState.BugReports.Error.Length)]); }
	}

	internal static void AfterFrame(tWindowState aState, mUIContext.tUIContext aContext)
	{
		var Report = aState.BugReports;
		if (!Report.Pending || Report.Open) { return; }
		mVoxelCursor.Restore(aState);
		Report.Pending = false;
		Report.Open = true;
		Report.Error = "";
		
		try
		{
			// CreatePanel has already presented the complete editor, including the
			// SDL GPU texture and any open dialog. Capture before opening the form.
			using var Image = Report.ScreenshotForValidation?.Invoke() ?? CaptureWindow(aContext.GetNativeWindowHandle());
			using var Capture = CaptureState(aState, aContext, Image);
			
			if (Report.PresentForValidation is { } Present) { Present(Capture); }
			else
			{
				using var Form = new mVoxelBugReportForm(Capture, ReportsDirectory());
				Form.ShowDialog(new tOwner(aContext.GetNativeWindowHandle()));
				if (Form.SavedDirectory is { } Saved) { Report.LastSaved = Saved; }
			}
		}
		catch (Exception Error)
		{
			Report.Error = Error.Message;
			
			if (Report.PresentForValidation == null)
			{
				System.Windows.Forms.MessageBox.Show(new tOwner(aContext.GetNativeWindowHandle()), "Could not capture bug report:\n" + Error.Message, "Bug report", System.Windows.Forms.MessageBoxButtons.OK, System.Windows.Forms.MessageBoxIcon.Error);
			}
		}
		finally
		{
			Report.Open = false;
			// Modal-dialog input must not leak into the document or leave Ctrl held.
			aState.Events.Clear();
			aState.Editor.Keys = mEvents.tKeys.None;
			aState.ShiftDown = aState.ControlDown = aState.AltDown = false;
		}
	}

	private sealed record tOwner(IntPtr Handle) : System.Windows.Forms.IWin32Window;
	[StructLayout(LayoutKind.Sequential)] private struct tRect {
		internal tInt32 Left;
		internal tInt32 Top;
		internal tInt32 Right;
		internal tInt32 Bottom;
	}
	[DllImport("user32.dll", SetLastError = true)] private static extern tBool GetClientRect(IntPtr aWindow, out tRect aRect);
	[DllImport("user32.dll", SetLastError = true)] private static extern tBool ClientToScreen(IntPtr aWindow, ref Point aPoint);

	internal static Bitmap CaptureWindow(IntPtr aWindow)
	{
		if (!GetClientRect(aWindow, out var Rect)) { throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()); }
		var Origin = new Point();
		if (!ClientToScreen(aWindow, ref Origin)) { throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()); }
		var Image = new Bitmap(Math.Max(1, Rect.Right - Rect.Left), Math.Max(1, Rect.Bottom - Rect.Top));
		
		try
		{
			using var Graphics = System.Drawing.Graphics.FromImage(Image);
			Graphics.CopyFromScreen(Origin, Point.Empty, Image.Size, CopyPixelOperation.SourceCopy);
			return Image;
		}
		catch { Image.Dispose();throw; }
	}

	internal static tText ReportsDirectory() => @"D:\Projekte\VoxelGames\.Tasks";

	private static tNat8[] VoxelBytes(tColor[,,] aSource) => mVoxelSprite.Encode(aSource);

	internal static tCapture CaptureState(tWindowState aState, mUIContext.tUIContext aContext, Bitmap aScreenshot)
	{
		var Capture = new tCapture { Screenshot = new(aScreenshot), Created = DateTimeOffset.Now, State = default };
		
		try
		{
			var Documents = new List<object>();
			var Count = aState.Documents.Count == 0 && aState.ActiveDocument >= 0 ? 1 : aState.Documents.Count;
			
			for (var I = 0; I < Count; I++)
			{
				var Active = I == aState.ActiveDocument || aState.Documents.Count == 0;
				var Doc = I < aState.Documents.Count ? aState.Documents[I] : null;
				var Editor = Active ? aState.Editor : Doc!.Editor;
				var Scene = Active ? aState.Scene : Doc!.Scene;
				var History = Active ? aState.History : Doc!.History;
				var PathName = Active ? aState.File.Path : Doc!.Path;
				var Library = Active ? aState.File.AssetsDirectory : Doc!.AssetsDirectory;
				var Prefix = $"documents/{I:000}/";
				var Name = PathName == null ? Scene == null ? "unsaved_Model.van" : "unsaved_Scene.venv" : Path.GetFileName(PathName);
				var VoxelSelection = Active ? aState.Selection : Doc!.Selection;
				var References = Active ? aState.References : Doc!.References;
				var Animation = Active ? aState.Animation : Doc!.Animation;
				
				// Diagnostic snapshots include transient aids so a report can be replayed.
				// Normal document and settings serializers never include references.
				foreach (var Reference in References.Session.Items)
				{
					foreach (var Node in Reference.Library.Nodes.Values)
					{
						var Destination = Prefix + "references/" + Reference.Id + "/" + Path.GetFileName(Node.Asset.Path);
						
						if (Node.Group != null) { AddScene(Destination, Node.Group); }
						else { Capture.Files[Destination] = Node.Animation == null ? VoxelBytes(Node.Voxels!) : mVoxelAnimation.Encode(Node.Animation); }
					}
				}
				
				if (Scene == null) { Name = Path.ChangeExtension(Name, Animation == null ? mVoxelSprite.cExtension : mVoxelAnimation.cExtension); }
				var Dependencies = new List<object>();
				
				if (Scene == null)
				{
					var Merged = VoxelSelection.Model is { SelectedCount: > 0 } Model ? Model.Merge() : Editor.TargetBlock;
					
					if (Animation == null) { Capture.Files[Prefix + Name] = VoxelBytes(Merged); }
					else
					{
						var Clip = Animation.Clip.CopySettings();
						for (var F = 0; F < Animation.Clip.Frames.Count; F++) { Clip.Frames.Add(new() { Voxels = F == Animation.Index ? Merged : Animation.Clip.Frames[F].Voxels, Reference = Animation.Clip.Frames[F].Reference }); }
						Capture.Files[Prefix + Name] = mVoxelAnimation.Encode(Clip);
					}
					
					if (VoxelSelection.Model is { } Grids)
					{
						Capture.Files[Prefix + "selection-original.van"] = VoxelBytes(Grids.Original);
						Capture.Files[Prefix + "selection-selected.van"] = VoxelBytes(Grids.Selected);
					}
				}
				else
				{
					AddScene(Prefix + Name, Scene.Data);
					var Seen = new HashSet<tText>(StringComparer.OrdinalIgnoreCase);
					foreach (var Id in Scene.Data.Assets.Append(Scene.AssetId).Where(a => a.Length > 0)) { AddDependency(Id); }
					
					void AddDependency(tText Id)
					{
						if (!Seen.Add(Id)) { return; }
						
						try
						{
							if (Scene.Linked.TryGetValue(Id, out var Linked))
							{
								var FileName = Path.GetFileName(Linked.Asset.Path);
								
								// The unsaved root group wins over its cached on-disk copy.
								if (!FileName.Equals(Name, StringComparison.OrdinalIgnoreCase))
								{
									if (Linked.Group is { } Group) { AddScene(Prefix + FileName, Group); }
									else { Capture.Files[Prefix + FileName] = Linked.Animation == null ? VoxelBytes(Linked.Voxels) : mVoxelAnimation.Encode(Linked.Animation); }
								}
								
								Dependencies.Add(new { id = Id, path = Linked.Asset.Path, snapshot = Prefix + FileName, Linked.Modified, Linked.Asset.Placement, cached = true });
								if (Linked.Group is { } Children) { foreach (var Child in Children.Assets) { AddDependency(Child); } }
							}
							else
							{
								var Asset = mVoxelAssets.Scan(Library).FirstOrDefault(a => a.Id.Equals(Id, StringComparison.OrdinalIgnoreCase));
								if (Asset == null) { throw new FileNotFoundException("Missing asset: " + Id); }
								Capture.Files[Prefix + Path.GetFileName(Asset.Path)] = File.ReadAllBytes(Asset.Path);
								Dependencies.Add(new { id = Id, path = Asset.Path, snapshot = Prefix + Path.GetFileName(Asset.Path), cached = false });
								if (Asset.IsGroup) { foreach (var Child in mVoxelEnvironment.Load(Asset.Path).Assets) { AddDependency(Child); } }
							}
						}
						catch (Exception Error) { Capture.Errors.Add(Id + ": " + Error.Message); }
					}
				}
				
				AddFile(Path.Combine(Library, "Haus_Set.json"), Prefix + "Haus_Set.json");
				var Pattern = Editor.RenderEnv.PatternFileWatcher.File;
				AddFile(Pattern.FullName, Prefix + Pattern.Name);
				var Env = Editor.RenderEnv;
				var Quad = Active ? aState.QuadView : Doc!.QuadView;
				
				Documents.Add(
					new
					{
						index = I,
						active = Active,
						path = PathName,
						assetsDirectory = Library,
						snapshot = Capture.Files.ContainsKey(Prefix + Name) ? Prefix + Name : Prefix + Name + ".invalid.jni",
						dirty = Editor.Revision != (Active ? aState.File.SavedRevision : Doc!.SavedRevision),
						Editor.Revision,
						savedRevision = Active ? aState.File.SavedRevision : Doc!.SavedRevision,
						animation = Animation == null ? null : new { frame = Animation.Index, fps = Animation.Clip.FramesPerSecond, mode = Animation.Clip.Mode.ToString(), Animation.Playing, Animation.Onion },
						view = new {
							Env.Dir,
							Env.Angle,
							Env.PatternScale,
							pattern = Pattern.FullName,
							camera = new { Env.Camera.M, Env.Camera.InvM, Env.Camera.Det, Env.Camera.DepthOffset, Env.Camera.PixelStep },
							Env.LightDirection,
							Env.ParallelSoftware,
							Editor.ViewCenter,
							Editor.Zoom,
							zoomMode = Editor.ZoomMode.ToString(),
							debugMode = Editor.DebugRenderMode.ToString(),
							Editor.ShowSmoothing,
							voxelViewScale = Active ? aState.VoxelViewScale : Doc!.VoxelViewScale,
							quad = new {
								enabled = aState.Settings.QuadView && Scene == null,
								Quad.Active,
								Quad.Extent,
								panes = Quad.Panes.Select(
									(Pane, Index) => new {
										label = mVoxelQuadView.Label(Quad, Index),
										Pane.Reverse,
										dir = Index == Quad.Active ? Env.Dir : Pane.Direction,
										angle = Index == Quad.Active ? Env.Angle : Pane.Angle,
										patternScale = Index == Quad.Active ? Env.PatternScale : Pane.Scale,
										zoom = Index == Quad.Active ? Editor.Zoom : Pane.Zoom,
										zoomMode = (Index == Quad.Active ? Editor.ZoomMode : Pane.ZoomMode).ToString(),
										viewCenter = Index == Quad.Active ? Editor.ViewCenter : Pane.Center,
										voxelViewScale = Index == Quad.Active ? (Active ? aState.VoxelViewScale : Doc!.VoxelViewScale) : Pane.ViewScale
									}
								).ToArray()
							}
						},
						selection = new { color = Editor.SelectedColor.Value, axis = Editor.SelectedAxis.ToString(), Editor.Pos3D, Editor.MousePos, Editor.StartPos3D, Editor.StartMousePos, keys = Editor.Keys.ToString(), tool = Editor.EditMode.ToString() },
						references = new {
							References.ShowDock,
							References.ShowList,
							selection = References.Session.Selection.ToArray(),
							items = References.Session.Items.Select(R => new { R.Id, R.Path, R.Position, R.Anchor, R.Orientation, R.Alpha, snapshot = Prefix + "references/" + R.Id + "/" + Path.GetFileName(R.Path) }).ToArray()
						},
						voxelSelection = new {
							count = VoxelSelection.Model?.SelectedCount ?? 0,
							original = VoxelSelection.Model == null ? null : Prefix + "selection-original.van",
							selected = VoxelSelection.Model == null ? null : Prefix + "selection-selected.van",
							pivot = VoxelSelection.Model?.Pivot,
							tool = VoxelSelection.Tool.ToString(),
							shape = VoxelSelection.Shape.ToString(),
							VoxelSelection.FrontOnly,
							VoxelSelection.MultiPlane,
							VoxelSelection.Intersection,
							combine = VoxelSelection.Combine.ToString(),
							VoxelSelection.Radius,
							stroke = VoxelSelection.Stroke == null ? null : new { plane = VoxelSelection.Stroke.Plane.ToString(), VoxelSelection.Stroke.Start, VoxelSelection.Stroke.Current, VoxelSelection.Stroke.Linear, VoxelSelection.Stroke.Translation },
							masks = VoxelSelection.Masks.Select(M => new { plane = M.Key.ToString(), positions = M.Value.ToArray() }).ToArray()
						},
						scene = Scene == null ? null : new {
							Scene.Selected,
							selection = Scene.Selection.ToArray(),
							Scene.AssetId,
							Scene.Center,
							Scene.Zoom,
							Scene.BaseHeight,
							Scene.ShowAll,
							Scene.ViewFloor,
							Scene.GridStep,
							shadowMode = Scene.ShadowMode.ToString(),
							Scene.Metrics,
							Scene.Rotation,
							Scene.Tilt,
							Scene.MirrorX,
							Scene.MirrorY,
							Scene.X,
							Scene.Y,
							Scene.Z,
							Scene.PlaceMode,
							Scene.Dragging,
							Scene.Panning,
							Scene.Error,
							Scene.SourceError
						},
						history = new {
							History.Index,
							History.NextRevision,
							changes = History.Changes.Count,
							pending = History.Pending != null,
							transitions = History.Changes.Select(
								a => new {
									beforeRevision = a.Before.Revision,
									afterRevision = a.After.Revision,
									beforeBytes = a.Before.Bytes,
									afterBytes = a.After.Bytes,
								}
							).ToArray()
						},
						dependencies = Dependencies,
					}
				);
			}
			
			using var Process = System.Diagnostics.Process.GetCurrentProcess();
			var Gpu = aState.Editor.RenderEnv.Renderer as mGpuResidentRenderer.tRenderer;
			SDL.GetWindowSize(aContext.Window, out var WindowWidth, out var WindowHeight);
			SDL.GetCurrentRenderOutputSize(aContext.Renderer, out var OutputWidth, out var OutputHeight);
			var Assemblies = new[] { typeof(mVoxelEditorWin).Assembly, typeof(mVoxelEditor).Assembly, typeof(mVoxelRenderer).Assembly, typeof(mGpuResidentRenderer).Assembly };
			
			Capture.State = JsonSerializer.SerializeToElement(
				new
				{
					schemaVersion = 1,
					created = Capture.Created,
					createdUtc = Capture.Created.ToUniversalTime(),
					application = new {
						executable = Environment.ProcessPath,
						baseDirectory = AppContext.BaseDirectory,
						workingDirectory = Environment.CurrentDirectory,
						arguments = Environment.GetCommandLineArgs(),
						uptimeMilliseconds = aState.Clock.ElapsedMilliseconds,
						assemblies = Assemblies.Select(a => new { name = a.GetName().Name, version = a.GetName().Version?.ToString(), path = a.Location, mvid = a.ManifestModule.ModuleVersionId, sha256 = HashFile(a.Location) }).ToArray()
					},
					system = new {
						os = RuntimeInformation.OSDescription,
						architecture = RuntimeInformation.OSArchitecture.ToString(),
						runtime = RuntimeInformation.FrameworkDescription,
						Environment.ProcessorCount,
						culture = CultureInfo.CurrentCulture.Name,
						timeZone = TimeZoneInfo.Local.Id,
						Process.WorkingSet64,
						Process.PrivateMemorySize64,
						managedBytes = GC.GetTotalMemory(false),
						availableMemoryBytes = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes
					},
					renderer = new {
						name = aState.Editor.RenderEnv.Renderer?.Name ?? "Software",
						aState.RendererError,
						aState.RenderMilliseconds,
						aState.GpuSurface,
						frameTimings = new {
							cpuPhases = mVoxelFrameTimings.PhaseNames,
							stopwatchFrequency = Stopwatch.Frequency,
							frames = aState.FrameTimings.Snapshot(),
							gpuFrames = Gpu?.GpuProfiles()
						},
						gpu = Gpu == null ? null : new { Gpu.Statistics, Gpu.BufferReadBytes, Gpu.BufferCopyBytes, Gpu.SpriteEntries, Gpu.ShadowEntries }
					},
					window = new { WindowWidth, WindowHeight, OutputWidth, OutputHeight, aContext.Scale, screenshotWidth = aScreenshot.Width, screenshotHeight = aScreenshot.Height, aState.ViewportSize, aState.TextureSize },
					ui = new {
						workspace = aState.WorkspaceTab.ToString(),
						aState.ActiveDocument,
						focus = aContext.State.Focus?.ToString(),
						fileDialog = aState.File.Dialog.ToString(),
						aState.File.Name,
						aState.File.Query,
						aState.File.Tags,
						aState.File.Error,
						aState.ShowAssets,
						aState.ShowView,
						aState.ShowLighting,
						aState.ShowDebug,
						aState.SidebarScroll,
						aState.InspectorScroll,
						mouse = aState.Mouse.HasValue ? new[] { aState.Mouse.Value.X, aState.Mouse.Value.Y } : null,
						pointer = aState.Pointer.Kind.ToString(),
						aState.ShiftDown,
						aState.ControlDown,
						aState.AltDown,
						toolSlots = aState.Tools.Slots.Select(a => a?.ToString()).ToArray(),
						layout = new { aState.Layout.Compact, aState.Layout.PanelExpanded, activePanel = aState.Panels.Active.ToString(), panelScroll = aState.Panels.Current.Value },
						settings = new {
							aState.Settings.Folder,
							aState.Settings.FolderText,
							aState.Settings.EdgeText,
							displayContext = aState.Settings.DisplayContext.ToString(),
							aState.Settings.DepthOutlines,
							profiles = Enum.GetValues<mVoxelDisplaySettings.tKind>().Select(Kind => new { kind = Kind.ToString(), aState.Settings.Profile(Kind).Pattern, zoomMode = aState.Settings.Profile(Kind).ZoomMode.ToString(), shadowMode = aState.Settings.Profile(Kind).ShadowMode.ToString(), aState.Settings.Profile(Kind).DepthOutlines }).ToArray()
						},
						dock = new { aState.Dock.Query, aState.Dock.Inspector, itemType = aState.Dock.ItemType.ToString() },
						library = new {
							aState.Library.Directory,
							folders = aState.Library.Folders.Select(
								a => new {
									directory = a.Key,
									a.Value.ItemQuery,
									itemType = a.Value.ItemType.ToString(),
									a.Value.ItemScroll,
									a.Value.SelectedPath,
								}
							).ToArray()
						}
					},
					documents = Documents,
					recentInput = aState.BugReports.Inputs.ToArray(),
				},
				Json
			);
			
			return Capture;
		}
		catch { Capture.Dispose();throw; }

		void AddFile(tText Source, tText Target)
		{
			try
			{
				if (File.Exists(Source))
				{
					if (Path.GetExtension(Target).Equals(".json", StringComparison.OrdinalIgnoreCase))
					{
						using var Catalog = JsonDocument.Parse(File.ReadAllText(Source));
						Capture.Files[Path.ChangeExtension(Target, ".jni")] = Encoding.UTF8.GetBytes(mVoxelBugReportJNI.Format(Catalog.RootElement));
					}
					else { Capture.Files[Target] = File.ReadAllBytes(Source); }
				}
			}
			catch (Exception Error) { Capture.Errors.Add(Source + ": " + Error.Message); }
		}
		
		void AddScene(tText Name, mVoxelEnvironment.tEnvironment Data)
		{
			try { Capture.Files[Name] = Encoding.UTF8.GetBytes(mVoxelEnvironmentJNI.Format(Data)); }
			catch (Exception Error)
			{
				Capture.Errors.Add(Name + ": " + Error.Message);
				Capture.Files[Name + ".invalid.jni"] = Encoding.UTF8.GetBytes(mVoxelBugReportJNI.Format(Data));
			}
		}
	}

	private static tText? HashFile(tText aPath)
	{
		try { using var File = System.IO.File.OpenRead(aPath);return Convert.ToHexString(SHA256.HashData(File)).ToLowerInvariant(); }
		catch (IOException) { return null; }
	}

	internal static tText Save(tCapture aCapture, mVoxelBugReportCanvas.tDocument aImage, tText aComment, tText aRoot)
	{
		Directory.CreateDirectory(aRoot);
		var Time = aCapture.Created.UtcDateTime;
		tText Folder;
		do { Folder = Path.Combine(aRoot, Time.ToString("yyyy-MM-dd'T'HH-mm-ss.fffffff'Z'", CultureInfo.InvariantCulture));Time = Time.AddTicks(1); } while (Directory.Exists(Folder) || File.Exists(Folder));
		Directory.CreateDirectory(Folder);
		// Reserve the report before writing; existing report contents are never replaced.
		using var Reservation = new FileStream(Path.Combine(Folder, "report.jni"), FileMode.CreateNew, FileAccess.Write, FileShare.None);
		aCapture.Screenshot.Save(Path.Combine(Folder, "screenshot-original.png"), System.Drawing.Imaging.ImageFormat.Png);
		using (var Image = aImage.Export()) { Image.Save(Path.Combine(Folder, "screenshot.png"), System.Drawing.Imaging.ImageFormat.Png); }
		
		foreach (var (Name, Data) in aCapture.Files)
		{
			var Destination = Path.GetFullPath(Path.Combine(Folder, Name));
			if (!Destination.StartsWith(Path.GetFullPath(Folder) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) { throw new InvalidDataException("Invalid snapshot path."); }
			Directory.CreateDirectory(Path.GetDirectoryName(Destination)!);
			using var Output = new FileStream(Destination, FileMode.CreateNew);
			Output.Write(Data);
		}
		
		File.WriteAllText(Path.Combine(Folder, "state.jni"), mVoxelBugReportJNI.Format(aCapture.State));
		
		var Description = new StringBuilder($"# Bug report\n\nCaptured: {aCapture.Created:O}\n\n## Comment\n\n{aComment}\n\n")
		.Append("## Reproduction\n\nThe active document is marked under `documents` in `state.jni`. Open its `snapshot` path in the editor; the required voxel and group files are in the same folder. Snapshots include unsaved edits. View, selection, height cut, material colors, version data, renderer statistics, and recent inputs are in `state.jni`.\n\n`screenshot-original.png` is the unmodified editor capture; `screenshot.png` is the cropped, annotated section. Cropping and annotations in `report.jni` use pixel coordinates of the original capture.\n\n");
		
		if (aCapture.Errors.Count > 0) { Description.Append("## Capture notes\n\n").AppendJoin("\n", aCapture.Errors.Select(a => "- " + a)).Append('\n'); }
		File.WriteAllText(Path.Combine(Folder, "report.md"), Description.ToString());
		
		var Metadata = mVoxelBugReportJNI.Format(
			new
			{
				schemaVersion = 1,
				created = aCapture.Created,
				comment = aComment,
				original = "screenshot-original.png",
				screenshot = "screenshot.png",
				state = "state.jni",
				crop = new { aImage.Crop.X, aImage.Crop.Y, aImage.Crop.Width, aImage.Crop.Height },
				annotations = aImage.Marks,
				snapshotErrors = aCapture.Errors,
				files = aCapture.Files.Select(a => new { path = a.Key, bytes = a.Value.LongLength, sha256 = Convert.ToHexString(SHA256.HashData(a.Value)).ToLowerInvariant() }).ToArray(),
			}
		);
		
		Reservation.Write(Encoding.UTF8.GetBytes(Metadata));
		return Folder;
	}
}