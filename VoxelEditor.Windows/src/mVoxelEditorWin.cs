using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mEvents;
using static mV2;
using static mV3;
using static mVoxelEditor;
using static mVoxelRenderer;
using static mVoxelFrameTimings.tPhase;

public static class mVoxelEditorWin
{
	internal const tText cFontFile = "ASCII_Pixelfont_34.bmp";
	internal const tInt32 cSidebarWidth = 304;
	internal const tInt32 cTabHeight = 32;
	internal const tInt32 cAssetDockWidth = 304;

	internal sealed class tWindowState : IDisposable
	{
		public tEditorState Editor;
		public readonly System.Collections.Generic.List<mVoxelDocuments.tDocument> Documents = new();
		public tInt32 ActiveDocument;
		public tInt32 NextDocumentId;
		public tInt32 TabPage;
		public mVoxelWorkspace.tTab WorkspaceTab;
		public readonly mVoxelWorkspace.tSettings Settings = new();
		public readonly mVoxelSettings.tStore SettingsFile = new();
		public mVoxelTools.tTools Tools => Settings.Tools;
		public readonly mVoxelIcons.tAtlas Icons = new();
		public readonly mVoxelChrome.tState Chrome = new();
		public readonly mVoxelEditorLayout.tState Layout = new();
		public mVoxelPanels.tState Panels = new();
		public ImGUI.tUIId? RequestedFocus;
		public readonly mVoxelPointer.tPointer Pointer = new();
		public mVoxelMouseTools.tState MouseTools = new();
		public mVoxelProcedural.tState Procedural = new();
		public readonly mVoxelCursor.tState Cursor = new();
		public mVoxelZoomUI.tSpaceView? HeldScaling;
		public readonly mVoxelLibrary.tState Library = new();
		public tBool RevealTab;
		public mVoxelSceneEditor.tSceneState? Scene;
		public mVoxelEnvironment.tEnvironment? SceneClipboard;
		public mVoxelHistory.tHistory History = new();
		public tReal32 VoxelViewScale = 1;
		public mVoxelQuadView.tState QuadView = new();
		public mVoxelSelection.tState Selection = new();
		public mVoxelMeshImport.tSession? MeshImport;
		public readonly System.Collections.Concurrent.ConcurrentQueue<tText> MeshDrops = new();
		public mVoxelReferencesView.tState References = new();
		public mVoxelAnimationEditor.tState? Animation;
		public tV2 ViewportSize = V2(976, 768);
		public tReal32 ViewZoom => Scene?.Zoom ?? Editor.Zoom * VoxelViewScale;
		public tReal32 DisplayZoom => Scene != null && Editor.RenderEnv.Camera.Step > 1
		? 1f / Editor.RenderEnv.Camera.Samples : ViewZoom * Editor.RenderEnv.Camera.SampleSpacing;
		public tBool Initialized;
		public tBool RendererLoading;
		public mGpuResidentRenderer.tShaderProgress ShaderProgress;
		public Action<mGpuResidentRenderer.tShaderProgress>? ShaderLoading;
		public iRenderer? GpuRenderer;
		public tText RendererError = "";
		public IntPtr Texture;
		public IntPtr UIRenderer;
		public tBool GpuSurface;
		public tV2 TextureSize;
		public tInt32[] Pixels = [];
		public tInt32[] PresentationPixels = [];
		public readonly mVoxelPixelPresentation.tSurface[] FilteredViews = [new(), new(), new(), new(), new()];
		public readonly Stopwatch Clock = Stopwatch.StartNew();
		public tReal64 RenderMilliseconds;
		public readonly mVoxelFrameTimings FrameTimings = new();
		public tBool ProfileGpu;
		public tBool ShowFrameTimings;
		public tReal32 LightHeight = 0.5f;
		public tReal32 LightDirection;
		public (tReal32 X, tReal32 Y)? Mouse;
		public readonly ConcurrentQueue<SDL.Event> Events = new();
		public SDL.EventFilter? EventWatch;
		public readonly mVoxelEditorFiles.tFileState File = new();
		public readonly mVoxelThumbnails.tCache Thumbnails = new();
		public readonly mVoxelThumbnails.tCache Previews = new();
		public readonly mVoxelAssetDock.tDockState Dock = new();
		public readonly mVoxelPatternUI.tState Patterns = new();
		public readonly mVoxelBugReports.tState BugReports = new();
		public tBool ShiftDown;
		public tBool ControlDown;
		public tBool AltDown;
		public tReal32 SidebarScroll;
		public tReal32 SidebarScrollMax;
		public tReal32 InspectorScroll;
		public tReal32 InspectorScrollMax;
		public readonly mVoxelMetadata.tScroll PreviewTags = new();
		public tInt32 InspectorDocument = -1;
		public tInt32 InspectorSelection = -2;
		public tBool ShowView { get => Panels.Active == mVoxelPanels.tPanel.Display; set { if (value) { Panels.Active = mVoxelPanels.tPanel.Display; } } }
		public tBool ShowScale = true;
		public tText ScaleFactor = "2";
		public tBool ShowDisplaySettings { get => Panels.Active == mVoxelPanels.tPanel.Display; set { if (value) { Panels.Active = mVoxelPanels.tPanel.Display; } } }
		public tBool EditSpaceDisplay;
		public tBool ShowLighting { get => Panels.Active == mVoxelPanels.tPanel.Lighting; set { if (value) { Panels.Active = mVoxelPanels.tPanel.Lighting; } } }
		public tBool ShowDebug { get => Panels.Active == mVoxelPanels.tPanel.Diagnostics; set { if (value) { Panels.Active = mVoxelPanels.tPanel.Diagnostics; } } }
		public tBool ShowObjects;
		public tBool ShowAssets = true;
		public tBool ShowColorDefaults;
		public tBool ViewPanning;
		public tBool ClearTextFocus;

		public tV3 PanOrigin;
		public tV3 PanStart;
		public tEditMode LastVoxelTool = tEditMode.Build;

		public void Dispose()
		{
			foreach (var Import in Documents.Select(D => D.MeshImport).Append(MeshImport).Where(M => M != null).Distinct()) { Import!.Cancel?.Cancel(); }
			mVoxelCursor.Restore(this);
			mVoxelSettings.Save(this);
			
			if (EventWatch != null)
			{
				SDL.RemoveEventWatch(EventWatch, IntPtr.Zero);
			}
			
			GpuRenderer?.Dispose();
			foreach (var Quad in Documents.Select(D => D.QuadView).Append(QuadView).Distinct()) { Quad.Dispose(); }
			Thumbnails.Dispose();
			Library.ClearTools();
			Previews.Dispose();
			Icons.Dispose();
			foreach (var View in FilteredViews) { View.Dispose(); }
			
			if (Texture != IntPtr.Zero)
			{
				SDL.DestroyTexture(Texture);
			}
		}
	}

	[STAThread]
	static tInt32 Main(tText[] aArguments)
	{
		if (aArguments.Contains("--migrate-bug-reports"))
		{
			Console.WriteLine($"Migrated {mVoxelBugReportJNI.Migrate(mVoxelBugReports.ReportsDirectory())} legacy metadata files to JNI.");
			return 0;
		}

		using var Launch = mVoxelEditorLaunch.Start(aArguments);
		if (Launch == null) { return 0; }
		Directory.SetCurrentDirectory(AppContext.BaseDirectory);
		
		ConfigureGraphics();
		var NextFrameAt = 0UL;

		return mUI.Run<tWindowState>(
			aSettings =>
			aSettings with
			{
				WindowTitle = "Voxel Editor",
				WindowWidth = 1600,
				WindowHeight = 1000,
				FontPath = System.IO.Path.Combine(AppContext.BaseDirectory, cFontFile),
				BlockOnInput = false,
				CloseOnEscape = false,
			},
			aContext =>
			{
				var Provider = new tWinUIA_Provider(aContext, AppContext.BaseDirectory);
				aContext.EnableWinUIA(Provider);
				return Provider;
			},
			(aState, aContext) =>
			{  
				if (aState.RendererLoading) { mVoxelShaderLoading.Draw(aContext, aState.ShaderProgress, false); return; }
				
				if (!aState.Initialized)
				{
					mVoxelSettings.Load(aState, Path.Combine(AppContext.BaseDirectory, mVoxelSettings.cFileName));
					
					if (
						aArguments.FirstOrDefault(a => a.StartsWith("--assets=", StringComparison.OrdinalIgnoreCase)) is
						{ } AssetsArgument
					)
					{
						aState.File.AssetsDirectory = Path.GetFullPath(AssetsArgument[9..]);
						aState.Settings.Folder = aState.Settings.FolderText = aState.File.AssetsDirectory;
					}
					
					aState.UIRenderer = aContext.Renderer;
					
					var Native = UseGpu(aArguments, aState.Settings.UseGpu);
					aState.Editor = mVoxelEditor.Create(V2(976, 800), 1, !Native);
					SetIsometricView(aState);
					aState.Editor.MousePos = V2(-1);
					var WindowId = SDL.GetWindowID(aContext.Window);

					aState.EventWatch = (IntPtr _, ref SDL.Event aEvent) =>
					{
						var IsEditorEvent = (SDL.EventType)aEvent.Type switch
						{
							SDL.EventType.DropFile => aEvent.Drop.WindowID == WindowId,
							SDL.EventType.MouseMotion => aEvent.Motion.WindowID == WindowId,
							SDL.EventType.MouseButtonDown or SDL.EventType.MouseButtonUp => aEvent.Button.WindowID
							== WindowId,
							SDL.EventType.MouseWheel => aEvent.Wheel.WindowID == WindowId,
							SDL.EventType.KeyDown or SDL.EventType.KeyUp => aEvent.Key.WindowID == WindowId,
							SDL.EventType.WindowFocusLost => aEvent.Window.WindowID == WindowId,
							_ => false,
						};

						if (IsEditorEvent)
						{
							if ((SDL.EventType)aEvent.Type == SDL.EventType.DropFile)
							{
								var PathName = System.Runtime.InteropServices.Marshal.PtrToStringUTF8(aEvent.Drop.Data);
								if (PathName != null) { aState.MeshDrops.Enqueue(PathName); }
							}
							else { aState.Events.Enqueue(aEvent); }
						}
						
						return true;
					};

					if (!SDL.AddEventWatch(aState.EventWatch, IntPtr.Zero))
					{
						throw new InvalidOperationException(SDL.GetError());
					}
					
					SDL.SetWindowMinimumSize(aContext.Window, 800, 700);
					aState.ShaderLoading = P => { aState.ShaderProgress = P; mVoxelShaderLoading.Draw(aContext, P); };
					InitializeRenderer(aState, aArguments);
					if (!aContext.Running) { return; }
					mVoxelWorkspace.Defaults(aState);
					mVoxelWorkspace.Start(aState);
					aState.Initialized = true;
				}

				var Timings = aState.FrameTimings;

				// SDL can redraw reentrantly while polling a live window resize.
				if (Timings.Active)
				{
					mVoxelEditorUI.Draw(aState, aContext, aContext.PollInput(), aCaptureReport: false);
					return;
				}

				Timings.Begin(aState.Editor.RenderEnv.Renderer as mGpuResidentRenderer.tRenderer);
				var Start = Stopwatch.GetTimestamp();
				var Input = aContext.PollInput();
				Timings.Add(InputPoll, Start);

				if (!aContext.Running)
				{
					aContext.Running = true;
					mVoxelEditorFiles.Request(aState, aContext, mVoxelEditorFiles.tAction.Close);
					
					if (!aContext.Running)
					{
						return;
					}
				}

				Start = Stopwatch.GetTimestamp();

				if (aState.File.Dialog == mVoxelEditorFiles.tDialog.None && Launch.Requests.TryDequeue(out var Paths))
				{
					if ((SDL.GetWindowFlags(aContext.Window) & SDL.WindowFlags.Minimized) != 0) { SDL.RestoreWindow(aContext.Window); }
					SDL.RaiseWindow(aContext.Window);

					foreach (var FilePath in Paths)
					{
						mVoxelEditorFiles.OpenPath(aState, FilePath);

						if (aState.File.Error.Length > 0)
						{
							SDL.ShowSimpleMessageBox(SDL.MessageBoxFlags.Error, "Could not open file", FilePath + "\n" + aState.File.Error, aContext.Window);
						}
					}
				}

				Timings.Add(ExternalOpen, Start);
				Start = Stopwatch.GetTimestamp();
				NextFrameAt = WaitForFrame(NextFrameAt);
				Timings.Add(Idle, Start);
				mVoxelEditorUI.Draw(aState, aContext, Input, aCaptureReport: false);
				Start = Stopwatch.GetTimestamp();
				
				var Name = aState.WorkspaceTab switch
				{
					mVoxelWorkspace.tTab.Settings => "Settings",
					mVoxelWorkspace.tTab.Library => "Library",
					_ => aState.File.Path == null ? "Untitled" : Path.GetFileName(aState.File.Path),
				};
				
				aContext.SetWindowTitle($"Voxel Editor - {Name}{(mVoxelEditorFiles.IsDirty(aState) ? " *" : "")}");
				Timings.Add(WindowTitle, Start);
				Timings.End(aState.Editor.RenderEnv.Renderer as mGpuResidentRenderer.tRenderer, aState.Scene?.Center);

				if (aState.BugReports.Pending)
				{
					mVoxelBugReports.AfterFrame(aState, aContext);
					Timings.AfterModal();
				}
			}
		);
	}

	internal static void ConfigureGraphics() => SDL.SetHint(SDL.Hints.RenderDriver, "opengl");

	internal static tNat64 WaitForFrame(tNat64 aNextFrameAt)
	{
		const tNat64 FrameInterval = (1_000_000_000UL + 59) / 60;
		var Now = SDL.GetTicksNS();
		
		if (Now < aNextFrameAt)
		{
			SDL.DelayPrecise(aNextFrameAt - Now);
			Now = SDL.GetTicksNS();
		}
		
		return Now + FrameInterval;
	}

	internal static tBool UseGpu(tText[] aArguments, tBool aDefault = true) =>
	aArguments.SingleOrDefault(a => a.StartsWith("--renderer=", StringComparison.Ordinal)) switch
	{
		null => aDefault,
		"--renderer=gpu" => true,
		"--renderer=software" => false,
		var Value => throw new ArgumentException("Unknown renderer: " + Value),
	};

	internal static void InitializeRenderer(tWindowState aState, tText[] aArguments)
	{
		var Native = UseGpu(aArguments, aState.Settings.UseGpu);
		
		if (Native != (aState.Editor.RenderEnv.Renderer != null))
		{
			ToggleRenderer(aState);
		}
		
		aState.Settings.UseGpu = Native;
	}

	internal static void ToggleRenderer(tWindowState aState)
	{
		ref var Env = ref aState.Editor.RenderEnv;

		if (Env.Renderer != null)
		{
			Env.Renderer = null;
		}
		else
		{
			if (aState.GpuRenderer == null)
			{
				try
				{
					if (SDL.GetRendererName(aState.UIRenderer) != "opengl")
					{
						throw new NotSupportedException("Direct GPU textures require the OpenGL UI renderer.");
					}
					
					SDL.FlushRenderer(aState.UIRenderer);
					aState.RendererLoading = true;
					aState.GpuRenderer = new mGpuResidentRenderer.tRenderer(true, aState.ShaderLoading);
				}
				catch (OperationCanceledException) { return; }
				catch (Exception Error)
				when (
					Error
					is NotSupportedException
					or InvalidOperationException
					or System.ComponentModel.Win32Exception
				)
				{
					aState.RendererError = Error.Message;
					return;
				}
				finally { aState.RendererLoading = false; }
			}

			Env.Renderer = aState.GpuRenderer;

			Env.SpriteBuffer.Clear();
			Env.ShadowBuffer.Clear();
			aState.Editor.Canvas = CreateSprite(aState.Editor.Canvas.Size, false);
			aState.Editor.Shadow = CreateShadow(V2(), V2(), aState.Editor.Shadow.Mode);
			aState.Pixels = [];
			foreach (var References in aState.Documents.Select(D => D.References).Append(aState.References).Distinct()) { References.Software.Clear(); }
			foreach (var Quad in aState.Documents.Select(D => D.QuadView).Append(aState.QuadView).Distinct()) { mVoxelQuadView.ClearSoftwareFrames(Quad); }

			foreach (var Doc in aState.Documents)
			{
				Doc.Editor.Canvas = CreateSprite(Doc.Editor.Canvas.Size, false);
				Doc.Editor.Shadow = CreateShadow(V2(), V2(), Doc.Editor.Shadow.Mode);
				Doc.Editor.RenderEnv.SpriteBuffer.Clear();
				Doc.Editor.RenderEnv.ShadowBuffer.Clear();
				
				if (Doc.Scene != null)
				{
					foreach (var Asset in Doc.Scene.Linked.Values)
					{
						Asset.Blocks.Clear();
						Asset.RenderBlocks.Clear();
						Asset.Bounds.Clear();
					}
				}
			}

			aState.RendererError = "";
		}
		
		aState.Settings.UseGpu = Env.Renderer != null;
	}

	internal static void Update(tWindowState aState, iEvent aEvent)
	{
		if (aState.Scene == null && aState.Editor.EditMode == tEditMode.Erase)
		{
			aEvent = aEvent switch
			{
				tKeyDown(var K) when (K & tKeys.MouseLeft) != 0 => new tKeyDown(
					(K & ~tKeys.MouseLeft) | tKeys.MouseRight
				),
				tKeyUp(var K) when (K & tKeys.MouseLeft) != 0 => new tKeyUp((K & ~tKeys.MouseLeft) | tKeys.MouseRight),
				_ => aEvent,
			};
		}

		if (aEvent is tMouseScroll Scroll)
		{
			mVoxelZoomUI.StepScene(aState, Scroll.Key);
			return;
		}
		
		var Record =
		aState.Scene == null
		&& aEvent is tKeyUp(var Key)
		&& (Key & (tKeys.MouseLeft | tKeys.MouseRight)) != 0
		&& mVoxelHistory.Begin(aState);
		
		var Original = aState.Editor.TargetBlock;
		var EditingSelection = mVoxelSelection.HasSelection(aState);
		if (EditingSelection) { aState.Editor.TargetBlock = mVoxelSelection.Model(aState).Selected; }
		
		try { aState.Editor.Update(aEvent); }
		finally { if (EditingSelection) { aState.Editor.TargetBlock = Original; } }
		
		if (Record)
		{
			if (aState.Selection.Model is { } Model) { Model.Refresh(); }
			mVoxelHistory.Commit(aState);
		}
		
		aState.Editor.RenderEnv._Update();
	}

	internal static void SetLight(tWindowState aState, tBool aCommit = true)
	{
		var Z = aState.LightHeight * MathF.PI;
		var Direction = 2 * MathF.PI * aState.LightDirection;

		var Light = V3(
			(tInt32)(100 * MathF.Sin(Direction) * MathF.Cos(Z)),
			(tInt32)(100 * MathF.Cos(Direction) * MathF.Cos(Z)),
			-(tInt32)(100 * MathF.Sin(Z))
		);

		aState.Editor.RenderEnv._SetLightDirection(Light * 9 / Math.Max(1, Light.Abs().Max()));
		if (aCommit) { CommitLightDirection(aState); }
	}

	internal static void CommitLightDirection(tWindowState aState)
	{
		if (aState.Scene?.Data.Lighting is { } Lighting)
		{
			mVoxelSceneEditor.SetLighting(aState, Lighting with { Direction = aState.Editor.RenderEnv.LightDirection });
		}
	}

	internal static void SetIsometricView(tWindowState aState)
	{
		mVoxelView.Apply(ref aState.Editor.RenderEnv);
		aState.Editor.DebugRenderMode = tDebugRenderMode.None;
		RestoreLightDirection(aState, aState.Editor.RenderEnv.LightDirection);
	}

	internal static void RestoreLightDirection(tWindowState aState, tV3 aLight)
	{
		aState.Editor.RenderEnv._SetLightDirection(aLight);
		
		aState.LightHeight =
		aLight == V3() ? 0 : MathF.Asin(-aLight.Z / MathF.Sqrt(aLight.Length2())) / MathF.PI;
		
		aState.LightDirection = MathF.Atan2(aLight.X, aLight.Y) / (2 * MathF.PI);
	}

	internal static void ProcessInput(
		tWindowState aState,
		mUIContext.tUIContext aContext,
		tV2 aViewportSize,
		tUIId? aFocus = null
	)
	{
		ref var Editor = ref aState.Editor;
		aViewportSize = mVoxelQuadView.InputSize(aState, aViewportSize);
		aFocus ??= aContext.State.Focus;
		var Typing = mVoxelEditorCommands.IsTextField(aFocus);
		var Layout = CanvasLayout(aState, aViewportSize);

		if (
			aState.File.Dialog == mVoxelEditorFiles.tDialog.None
			&& (
				aState.Scene?.NeedsFit == true
				|| Editor.Canvas.Size != Layout.Size
				|| Editor.RenderEnv.Camera.Step != Layout.Step
				|| Editor.RenderEnv.Camera.Samples != Layout.Samples
			)
		)
		{
			RenderFrame(aState, aContext, aViewportSize);
			
			if (aState.Mouse is var (X, Y))
			{
				MoveMouse(X, Y);
			}
		}

		while (aState.Events.TryDequeue(out var Event))
		{
			if (mVoxelMeshImport.Drop(aState, Event)) { continue; }
			if (mVoxelBugReports.Event(aState, Event)) { continue; }
			
			if ((SDL.EventType)Event.Type is SDL.EventType.KeyDown or SDL.EventType.KeyUp)
			{
				aState.ShiftDown = (Event.Key.Mod & SDL.Keymod.Shift) != 0;
				aState.ControlDown = (Event.Key.Mod & SDL.Keymod.Ctrl) != 0;
				aState.AltDown = (Event.Key.Mod & SDL.Keymod.Alt) != 0;
				if (!Typing && aState.MeshImport?.Drag != null) { mVoxelMeshGizmo.Motion(aState); }
				if (!Typing && aState.Selection.Transform != null) { mVoxelSelection.Motion(aState); }
				
				if ((SDL.EventType)Event.Type == SDL.EventType.KeyUp && Event.Key.Key == SDL.Keycode.Space)
				{
					mVoxelZoomUI.EndSmooth(aState);
				}
			}

			if ((SDL.EventType)Event.Type == SDL.EventType.KeyDown && Event.Key.Key == SDL.Keycode.Escape)
			{
				if (Event.Key.Repeat) { continue; }
				mVoxelShortcuts.Cancel(aState, Typing ? aFocus : null);
				Typing = false;
				aFocus = null;

				continue;
			}

			if (aState.File.Dialog != mVoxelEditorFiles.tDialog.None)
			{
				mVoxelEditorFiles.BrowserEvent(aState, aContext, Event);
				continue;
			}
			
			if (mVoxelShortcuts.IsConfirm(Event) && mVoxelShortcuts.CanvasOwnsEnter(aState, aFocus))
			{
				if (!Event.Key.Repeat) { mVoxelShortcuts.ConfirmCanvas(aState); }
				continue;
			}

			if (
				!Typing && (aState.Selection.Transform != null || aState.MeshImport?.Drag != null || aState.Procedural.Draft?.Drag != null) && (SDL.EventType)Event.Type == SDL.EventType.KeyDown
				&& Event.Key.Key is not (SDL.Keycode.LShift or SDL.Keycode.RShift or SDL.Keycode.LCtrl or SDL.Keycode.RCtrl or SDL.Keycode.LAlt or SDL.Keycode.RAlt)
			)
			{
				mVoxelPointer.Cancel(aState);
			}
			
			if (mVoxelShortcuts.Global(aState, aContext, Event, Typing))
			{
				if (aState.QuadView.Extent.X > 0) { aViewportSize = mVoxelQuadView.InputSize(aState, aState.QuadView.Extent); }
				
				if (aState.RequestedFocus.HasValue)
				{
					Typing = true;
				}
				
				continue;
			}

			if (
				Typing
				&& (SDL.EventType)Event.Type is SDL.EventType.KeyDown or SDL.EventType.KeyUp
				&& !(Event.Key.Key == SDL.Keycode.S && (Event.Key.Mod & SDL.Keymod.Ctrl) != 0)
			)
			{
				if (mVoxelShortcuts.IsConfirm(Event) && !Event.Key.Repeat && aFocus is { } Field)
				{
					mVoxelShortcuts.ConfirmField(aState, Field.Value);
					if (aState.ClearTextFocus) { Typing = false; aFocus = null; }
				}

				continue;
			}

			switch ((SDL.EventType)Event.Type)
			{
				case SDL.EventType.WindowFocusLost:
				aState.Chrome.ToolPress = null;
				mVoxelCursor.Restore(aState);
				// Losing focus cancels a drag; it must not commit a selection on the sidebar.
				mVoxelPointer.Cancel(aState);
				mVoxelZoomUI.EndSmooth(aState);
				Editor.Keys = tKeys.None;
				Editor.SelectedAxis = tAxis._;
				Editor.MousePos = V2(-1);
				aState.Mouse = null;
				aState.ShiftDown = aState.ControlDown = aState.AltDown = false;
				mVoxelNavigation.EndPan(aState);

				mVoxelAssetDock.CancelDrag(aState);
				mVoxelProcedural.CancelDrag(aState);
				
				if (aState.Scene != null)
				{
					mVoxelSceneEditor.CancelDrag(aState);
				}
				
				break;
				case SDL.EventType.WindowMouseLeave:
				mVoxelCursor.Restore(aState);
				break;
				case SDL.EventType.MouseMotion:
				MoveMouse(Event.Motion.X, Event.Motion.Y);
				mVoxelPointer.Motion(aState, Event.Motion.X / aContext.Scale, Event.Motion.Y / aContext.Scale);
				mVoxelAssetDock.Motion(aState, aContext, Event.Motion.X, Event.Motion.Y);
				mVoxelProcedural.Motion(aState, aContext, Event.Motion.X, Event.Motion.Y);
				break;
				case SDL.EventType.MouseButtonDown:
				case SDL.EventType.MouseButtonUp:
				{
					var Down = (SDL.EventType)Event.Type == SDL.EventType.MouseButtonDown;
					if (mVoxelMouseBindings.Event(aState, aContext, Event)) { break; }
					var Inside = MoveMouse(Event.Button.X, Event.Button.Y, aStartingGesture: Down);
					
					if (Inside && Down)
					{
						Typing = false;
						aState.ClearTextFocus = true;
					}
					
					if (mVoxelProcedural.Button(aState, aContext, Event.Button, Down, Inside)) { break; }

					if (mVoxelAssetDock.Button(aState, aContext, Event.Button, Down, Inside))
					{
						break;
					}

					if (Down && Inside)
					{
						mVoxelPointer.Down(
							aState,
							Event.Button.Button,
							Event.Button.X / aContext.Scale,
							Event.Button.Y / aContext.Scale
						);
					}
					else if (!Down)
					{
						mVoxelPointer.Up(aState, Event.Button.Button, Inside, Event.Button.Clicks);
					}

					break;
				}
				case SDL.EventType.MouseWheel:
				if (aState.Selection.Transform != null || aState.MeshImport?.Drag != null || aState.Procedural.Draft?.Drag != null) { break; }

				if (
					SDL.RenderCoordinatesFromWindow(
						aContext.Renderer,
						Event.Wheel.MouseX,
						Event.Wheel.MouseY,
						out var WheelX,
						out var WheelY
					)
				)
				{
					var Amount =
					Event.Wheel.Y * (Event.Wheel.Direction == SDL.MouseWheelDirection.Flipped ? -1 : 1) * 48;

					if (mVoxelMetadata.Wheel(aContext, "asset-metadata", WheelX, WheelY, Amount, aState.PreviewTags))
					{
						break;
					}

					if (aContext.State.ElementRectsPrev.TryGetValue(new("document-panel-scroll"), out var PanelScroll) && PanelScroll.Contains((WheelX, WheelY)))
					{
						var Scroll = aState.Panels.Current;
						Scroll.Value = Math.Clamp(Scroll.Value - Amount, 0, Scroll.Maximum);
						break;
					}

					if (mVoxelAssetDock.Visible(aState) && WheelX >= mVoxelEditorLayout.Left(aState) + aViewportSize.X)
					{
						if (mVoxelReferencesView.Available(aState) && aContext.State.ElementRectsPrev.TryGetValue(new("reference-panel"), out var References) && References.Contains((WheelX, WheelY)))
						{
							aState.References.Scroll = Math.Clamp(aState.References.Scroll - Amount, 0, aState.References.ScrollMax);
							break;
						}
						
						if (
							aContext.State.ElementRectsPrev.TryGetValue(new("selected-object"), out var Inspector)
							&& Inspector.Contains((WheelX, WheelY))
						)
						{
							aState.InspectorScroll = Math.Clamp(
								aState.InspectorScroll - Amount,
								0,
								aState.InspectorScrollMax
							);
						}
						else if (
							aContext.State.ElementRectsPrev.TryGetValue(new("dock-grid"), out var Grid)
							&& Grid.Contains((WheelX, WheelY))
						)
						{
							aState.Dock.Scroll = Math.Clamp(aState.Dock.Scroll - Amount, 0, aState.Dock.ScrollMax);
						}

						break;
					}

					if (WheelX >= 0 && WheelX < mVoxelEditorLayout.Left(aState))
					{
						if (
							aContext.State.ElementRectsPrev.TryGetValue(new("sidebar-general"), out var General)
							&& General.Contains((WheelX, WheelY))
						)
						{
							aState.SidebarScroll = Math.Clamp(
								aState.SidebarScroll - Amount,
								0,
								aState.SidebarScrollMax
							);
						}
						
						break;
					}
				}

				if (MoveMouse(Event.Wheel.MouseX, Event.Wheel.MouseY))
				{
					var Amount = Event.Wheel.Direction == SDL.MouseWheelDirection.Flipped ? -Event.Wheel.Y : Event.Wheel.Y;
					if (Typing || Amount == 0 || mVoxelPointer.MoveWheel(aState, Amount)) { break; }
					var Panning = aState.Scene != null && aState.Pointer.Kind == mVoxelPointer.tKind.Pan;

					if (!Panning && aState.Pointer.Kind != mVoxelPointer.tKind.None)
					{
						break;
					}
					
					var View = mVoxelNavigation.Center(aState);
					var Pixel = Editor.RenderEnv.GetPixel(Editor.Canvas, Editor.MousePos);
					
					var Anchor =
					Pixel.Depth == tInt16.MaxValue
					? View
					: Pixel.Position + View;
					
					var KeepAnchor = mVoxelNavigation.Plane(aState, Editor.MousePos, Anchor, View, out var Before);

					Update(aState, new tMouseScroll(Math.Sign(Amount)));
					
					if (aState.Scene != null)
					{
						var Next = CanvasLayout(aState, aViewportSize);
						var Camera = Editor.RenderEnv.Camera;
						Camera.PixelStep = Next.Step;
						Camera.PixelSamples = Next.Samples;
						
						if (
							MoveMouse(Event.Wheel.MouseX, Event.Wheel.MouseY, Next) && KeepAnchor
							&& mVoxelNavigation.Plane(Camera, Next.Size, Editor.MousePos, Anchor, View, out var NewPoint)
						)
						{
							mVoxelNavigation.Center(aState, View + Before - NewPoint);
						}
						
						RenderFrame(aState, aContext, aViewportSize);
						if (Panning) { aState.Pointer.Moved = true; mVoxelNavigation.BeginPan(aState); }
						break;
					}

					RenderFrame(aState, aContext, aViewportSize);
					MoveMouse(Event.Wheel.MouseX, Event.Wheel.MouseY);

					if (
						KeepAnchor
						&& mVoxelNavigation.Plane(
							aState,
							Editor.MousePos,
							Anchor,
							mVoxelNavigation.Center(aState),
							out var After
						)
					)
					{
						mVoxelNavigation.Center(aState, mVoxelNavigation.Center(aState) + Before - After);
						RenderFrame(aState, aContext, aViewportSize);
						MoveMouse(Event.Wheel.MouseX, Event.Wheel.MouseY);
					}

				}

				break;
				case SDL.EventType.KeyDown:
				case SDL.EventType.KeyUp:
				{
					var Down = (SDL.EventType)Event.Type == SDL.EventType.KeyDown;


					if (!Down || (Event.Key.Repeat && Event.Key.Key == SDL.Keycode.F7))
					{
						break;
					}

					var Digit = Event.Key.Key == (SDL.Keycode)'0' ? 9 : (tInt32)Event.Key.Key - '1';
					if (!Typing && mVoxelLayers.Key(aState, Event.Key.Key)) { break; }
					
					if (Digit is >= 0 and < 10 && !Typing && !aState.AltDown)
					{
						if (!Event.Key.Repeat)
						{
							mVoxelTools.Slot(aState, Digit, aState.ControlDown);
						}
						
						break;
					}

					if (aState.ControlDown)
					{
						switch (Event.Key.Key)
						{
							case SDL.Keycode.Home:
							mVoxelNavigation.ResetAngle(aState);
							break;
							case SDL.Keycode.Left or SDL.Keycode.Right when aState.Scene != null:
							if (aState.ShiftDown && mVoxelSceneEditor.CanRotateView(aState)) { mVoxelSceneEditor.RotateView(aState, Event.Key.Key == SDL.Keycode.Left ? -1 : 1); }
							else { mVoxelSceneEditor.TurnSelection(aState, 2, Event.Key.Key == SDL.Keycode.Left ? -1 : 1); }
							
							break;
							case SDL.Keycode.Up or SDL.Keycode.Down when aState.Scene != null:
							var (Axis, Sign) = mVoxelNavigation.PitchAxis(aState);
							
							mVoxelSceneEditor.TurnSelection(
								aState,
								Axis,
								Sign * (Event.Key.Key == SDL.Keycode.Up ? -1 : 1)
							);
							
							break;
							case SDL.Keycode.Pageup or SDL.Keycode.Pagedown when aState.Scene != null:
							if (!Event.Key.Repeat)
							{
								mVoxelSceneEditor.StepFloor(aState, Event.Key.Key == SDL.Keycode.Pageup ? 1 : -1);
							}
							
							break;
						}

						break;
					}

					switch (Event.Key.Key)
					{
						case SDL.Keycode.Space:
						mVoxelZoomUI.BeginSmooth(aState);
						break;
						case SDL.Keycode.Delete or SDL.Keycode.Backspace:
						if (aState.Procedural.Draft != null) { mVoxelProcedural.Cancel(aState); break; }
						
						if (aState.Scene != null)
						{
							mVoxelSceneEditor.Remove(aState);
						}
						else { mVoxelSelection.Delete(aState); }
						
						break;
						case SDL.Keycode.F:
						mVoxelNavigation.Frame(aState);
						break;
						case SDL.Keycode.Home:
						mVoxelNavigation.ResetPosition(aState);
						break;
						case SDL.Keycode.Plus or SDL.Keycode.KpPlus:
						Update(aState, new tMouseScroll(1));
						break;
						case SDL.Keycode.Minus or SDL.Keycode.KpMinus:
						Update(aState, new tMouseScroll(-1));
						break;
						case SDL.Keycode.F1:
						Editor.DebugRenderMode = tDebugRenderMode.None;
						break;
						case SDL.Keycode.F2:
						Editor.DebugRenderMode = tDebugRenderMode.Deep;
						break;
						case SDL.Keycode.F3:
						Editor.DebugRenderMode = tDebugRenderMode.Normal;
						break;
						case SDL.Keycode.F4:
						Editor.DebugRenderMode = tDebugRenderMode.Pos;
						break;
						case SDL.Keycode.F5:
						Editor.DebugRenderMode = tDebugRenderMode.PosBits;
						break;
						case SDL.Keycode.F6:
						Editor.DebugRenderMode = tDebugRenderMode.Pattern;
						break;
						case SDL.Keycode.F7:
						ToggleRenderer(aState);
						break;
						case SDL.Keycode.F8:
						Editor.DebugRenderMode = tDebugRenderMode.Lightmap;
						break;
						case SDL.Keycode.Left:
						if (aState.Scene != null)
						{
							mVoxelNavigation.StepGround(aState, -1, 0);
						}
						
						break;
						case SDL.Keycode.Right:
						if (aState.Scene != null)
						{
							mVoxelNavigation.StepGround(aState, 1, 0);
						}
						
						break;
						case SDL.Keycode.Up:
						if (aState.Scene != null)
						{
							mVoxelNavigation.StepGround(aState, 0, 1);
						}
						
						break;
						case SDL.Keycode.Down:
						if (aState.Scene != null)
						{
							mVoxelNavigation.StepGround(aState, 0, -1);
						}
						
						break;
						case SDL.Keycode.Pageup:
						if (aState.Scene != null)
						{
							mVoxelNavigation.StepViewFloor(aState, 1);
						}
						
						break;
						case SDL.Keycode.Pagedown:
						if (aState.Scene != null)
						{
							mVoxelNavigation.StepViewFloor(aState, -1);
						}
						
						break;
					}

					break;
				}
			}
		}

		mVoxelSurfacePaint.Apply(aState);
		Editor.RenderEnv._Update();

		tBool MoveMouse(tReal32 aX, tReal32 aY, (tV2 Size, tInt32 Step, tInt32 Samples)? aSceneLayout = null, tBool aStartingGesture = false)
		{
			aState.Mouse = (aX, aY);
			
			if (!SDL.RenderCoordinatesFromWindow(aContext.Renderer, aX, aY, out var X, out var Y))
			{
				X = aX;
				Y = aY;
			}
			
			var Size = aSceneLayout?.Size ?? aState.Editor.Canvas.Size;
			var Zoom = aSceneLayout is { } Layout ? Layout.Step > 1 ? 1f / Layout.Samples : aState.ViewZoom : aState.DisplayZoom;
			var Origin = mVoxelEditorLayout.Origin(aState);
			var PaneInside = true;
			
			if (mVoxelQuadView.Enabled(aState))
			{
				PaneInside = mVoxelQuadView.Locate(aState, X, Y, aContext, out Origin, out aViewportSize);
				Size = aState.Editor.Canvas.Size;
				Zoom = aState.DisplayZoom;
			}
			
			var Offset = (
				X: Origin.X + (aViewportSize.X - Size.X * Zoom) / 2,
				Y: Origin.Y + (aViewportSize.Y - Size.Y * Zoom) / 2
			);
			
			var Inside =
			PaneInside && X >= Origin.X
			&& Y >= Origin.Y
			&& X < Origin.X + aViewportSize.X
			&& Y < Origin.Y + aViewportSize.Y;

			// Toolbar controls receive clicks at their last displayed positions.
			if (aStartingGesture && aContext.State.ElementRectsPrev.TryGetValue(new("tool-shortcuts"), out var PreviousTools) && PreviousTools.Contains((X, Y)))
			{
				Inside = false;
			}
			
			var Pos = Inside
			? V2((tInt32)MathF.Floor((X - Offset.X) / Zoom), (tInt32)MathF.Floor((Y - Offset.Y) / Zoom))
			: V2(-1);
			
			Inside &= Pos.IsInRange(V2(), Size - V2(1));
			
			if (Inside)
			{
				Pos = V2(Pos.X, Size.Y - 1 - Pos.Y);
			}
			
			if (!Inside)
			{
				Pos = V2(-1);
			}
			
			mVoxelLayers.Mouse(aState, X, Y, Origin, aViewportSize, PaneInside && X >= Origin.X && Y >= Origin.Y && X < Origin.X + aViewportSize.X && Y < Origin.Y + aViewportSize.Y);
			aState.Selection.MouseLocal = new(X - Origin.X, Y - Origin.Y);
			aState.Selection.MouseInside = Inside;

			if (aState.Scene == null && !mVoxelSurfacePaint.Active(aState))
			{
				Update(aState, new tMouseMove(Pos));
			}
			else
			{
				aState.Editor.MousePos = Pos;
			}

			return Inside;
		}
	}

	private static (tV2 Size, tInt32 Step, tInt32 Samples) CanvasLayout(tWindowState aState, tV2 aViewport)
	{
		var Zoom = MathF.Max(.000001f, aState.ViewZoom);
		var Step = 1;

		// Sample a distant overview on a coarser pixel lattice instead of
		// truncating its world extent or allocating an enormous hidden frame.
		if (aState.Scene != null || aState.Editor.ZoomMode == mVoxelZoom.tZoomMode.Voxel)
		{
			Step = Math.Max(1, (tInt32)MathF.Round(1 / Zoom));
		}
		else
		{
			while (Zoom * Step < 1f / 3)
			{
				Step *= 3;
			}
		}

		if (aState.Scene != null && Step > 1) { return (mV2.Max(V2(1), aViewport) * 2, Step, 2); }

		var Size = mV2.Max(
			V2(1),
			V2((tInt32)MathF.Ceiling(aViewport.X / (Zoom * Step)), (tInt32)MathF.Ceiling(aViewport.Y / (Zoom * Step)))
		);
		
		return (Size, Step, 1);
	}

	internal static void RenderFrame(tWindowState aState, mUIContext.tUIContext aContext, tV2 aViewportSize, tReal64? aAnimationTime = null)
	{
		var Source = aState.Editor.TargetBlock;
		if (aState.Procedural.Draft is { } Draft) { aState.Editor.TargetBlock = Draft.Preview; }
		
		try { RenderFrameCore(aState, aContext, aViewportSize, aAnimationTime); }
		finally { aState.Editor.TargetBlock = Source; }
	}

	private static void RenderFrameCore(tWindowState aState, mUIContext.tUIContext aContext, tV2 aViewportSize, tReal64? aAnimationTime)
	{
		var Start = Stopwatch.GetTimestamp();
		var Timings = aState.FrameTimings;
		using var Frame = Timings.Measure(mVoxelFrameTimings.tPhase.Render);
		using (Timings.Measure(Animation)) { mVoxelAnimationEditor.AdvanceScene(aState, aAnimationTime); }
		ref var Editor = ref aState.Editor;
		Editor.RenderEnv.LightColors = aState.Scene?.Data.Lighting?.Colors ?? aState.Settings.LightColors;
		var Display = mVoxelDisplaySettings.Active(aState);
		Editor.RenderEnv.SmoothingEnabled = Display.Smoothing;
		Editor.ShowSmoothing = aState.Scene == null && Display.Smoothing;
		Editor.RenderEnv._Update();
		mVoxelQuadView.LockCamera(aState);
		var Light = Editor.RenderEnv.LightDirection;

		if (mVoxelEditorCommands.IsVoxelItem(aState))
		{
			Editor.RenderEnv.LightDirection = mVoxelView.LightForCamera(Editor.RenderEnv.Camera, Light);
		}

		try { RenderProjectedFrame(aState, aContext, aViewportSize, Display.DepthOutlines, Start); }
		finally { Editor.RenderEnv.LightDirection = Light; }
	}

	private static unsafe void RenderProjectedFrame(tWindowState aState, mUIContext.tUIContext aContext, tV2 aViewportSize, tBool aDepthOutlines, tInt64 aStart)
	{
		var Timings = aState.FrameTimings;
		ref var Editor = ref aState.Editor;
		var PrepareStart = Stopwatch.GetTimestamp();

		if (Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer Native && aState.Scene != null)
		{
			try
			{
				mVoxelNativeView.Prepare(aState, Native);
			}
			catch (Exception Error) when (Error is InvalidOperationException or NotSupportedException)
			{
				DisableNative(Error);
			}
		}

		if (Editor.RenderEnv.Renderer == null && aState.Scene != null)
		{
			mVoxelSceneEditor.PrepareSoftware(aState);
		}
		
		if (aState.Scene?.NeedsFit == true)
		{
			mVoxelSceneEditor.Fit(aState, aViewportSize);
		}
		
		mVoxelZoomUI.Normalize(aState);
		var Layout = CanvasLayout(aState, aViewportSize);
		var Size = Layout.Size;
		var OutputSize = Size / Layout.Samples;
		Editor.RenderEnv.Camera.PixelStep = Layout.Step;
		Editor.RenderEnv.Camera.PixelSamples = Layout.Samples;
		Timings.Add(ScenePrepare, PrepareStart);
		
		if (mVoxelLayers.Active(aState))
		{
			using var Timing = Timings.Measure(Layers);

			try { mVoxelLayers.Render(aState, aContext, Size, aViewportSize); }
			catch (Exception Error) when (Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer && Error is InvalidOperationException or NotSupportedException)
			{
				DisableNative(Error);
				mVoxelLayers.Render(aState, aContext, Size, aViewportSize);
			}
			
			aState.RenderMilliseconds = Stopwatch.GetElapsedTime(aStart).TotalMilliseconds;
			return;
		}
		
		Editor.RenderEnv.DepthOutlineCursor = aState.Scene == null ? Editor.MousePos : null;
		
		Editor.RenderEnv.DepthOutlineThreshold = aDepthOutlines ? mDepthOutlines.Threshold(Editor.RenderEnv.Camera) : 0;
		
		Editor.RenderEnv.DepthOutlineRadius256 = mDepthOutlines.Radius256(Editor.RenderEnv.PatternScale, Layout.Step);
		
		using (Timings.Measure(PointLights)) { mVoxelSceneEditor.PrepareLights(aState, Size); }

		if (Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer Resident)
		{
			try
			{
				mVoxelNativeView.Render(aState, aContext, Resident, Size);
				aState.RenderMilliseconds = Stopwatch.GetElapsedTime(aStart).TotalMilliseconds;
				return;
			}
			catch (Exception Error) when (Error is InvalidOperationException or NotSupportedException)
			{
				DisableNative(Error);
			}
		}

		if (
			Editor.Canvas.Size != Size
			|| Editor.Canvas.Color.Length == 0
			|| aState.Pixels.Length != Size.X * Size.Y
			|| aState.Texture == IntPtr.Zero
			|| aState.TextureSize != OutputSize
			|| aState.GpuSurface
		)
		{
			aState.GpuSurface = false;
			Editor.Canvas = CreateSprite(Size);
			aState.Pixels = new tInt32[Size.X * Size.Y];
			
			if (aState.Texture != IntPtr.Zero)
			{
				SDL.DestroyTexture(aState.Texture);
			}
			
			aState.Texture = SDL.CreateTexture(
				aContext.Renderer,
				SDL.PixelFormat.ARGB8888,
				SDL.TextureAccess.Streaming,
				OutputSize.X,
				OutputSize.Y
			);
			
			aState.TextureSize = OutputSize;
			
			if (aState.Texture == IntPtr.Zero)
			{
				throw new InvalidOperationException(SDL.GetError());
			}
			
			SDL.SetTextureScaleMode(aState.Texture, SDL.ScaleMode.Nearest);
		}

		try
		{
			DrawPixels();
		}
		catch (Exception Error)
		when (Editor.RenderEnv.Renderer != null && Error is InvalidOperationException or NotSupportedException)
		{
			aState.RendererError = Error.Message;
			Editor.RenderEnv.Renderer = null;

			aState.GpuRenderer?.Dispose();
			aState.GpuRenderer = null;
			DrawPixels();
		}

		using var OutputTiming = Timings.Measure(SoftwareOutput);
		var Presented = aState.Pixels;
		
		if (Layout.Samples == 2)
		{
			if (aState.PresentationPixels.Length != OutputSize.X * OutputSize.Y)
			{
				aState.PresentationPixels = new tInt32[OutputSize.X * OutputSize.Y];
			}
			
			ResolveScene2x(aState.Pixels, aState.PresentationPixels, OutputSize);
			Presented = aState.PresentationPixels;
		}
		
		fixed (tInt32* Pixels = Presented)
		{
			if (!SDL.UpdateTexture(aState.Texture, IntPtr.Zero, (IntPtr)Pixels, OutputSize.X * sizeof(tInt32)))
			{
				throw new InvalidOperationException(SDL.GetError());
			}
		}

		aState.RenderMilliseconds = Stopwatch.GetElapsedTime(aStart).TotalMilliseconds;

		void DisableNative(Exception aError)
		{
			aState.RendererError = aError.Message;
			aState.Editor.RenderEnv.Renderer = null;

			aState.GpuRenderer?.Dispose();
			aState.GpuRenderer = null;
		}

		void DrawPixels()
		{
			tBool[]? Selected = null;
			var GeometryStart = Stopwatch.GetTimestamp();
			
			if (aState.Scene == null)
			{
				Selected = mVoxelSelection.PrepareSoftware(aState);
			}
			else
			{
				mVoxelSceneEditor.Render(aState, aViewportSize);
			}

			Timings.Add(SoftwareGeometry, GeometryStart);
			using var Timing = Timings.Measure(SoftwareShade);
			Array.Fill(aState.Pixels, mVoxelLightingUI.Packed(aState.Settings.BackgroundColor));

			fixed (tInt32* Pixels = aState.Pixels)
			{
				aState.Editor.RenderEnv._RenderToBuffer(
					aState.Editor.Canvas,
					aState.Editor.Shadow,
					(IntPtr)Pixels,
					Size,
					aState.Editor.DebugRenderMode
				);
			}

			if (aState.Scene != null)
			{
				mVoxelSceneEditor.DrawOverlays(aState);
			}
			else { mVoxelSelection.Presentation(aState, Selected); mVoxelReferencesView.Software(aState, Selected); }
		}
	}

	private static void ResolveScene2x(tInt32[] aSource, tInt32[] aDestination, tV2 aSize)
	{
		var Stride = aSize.X * 2;
		
		System.Threading.Tasks.Parallel.For(
			0,
			aSize.Y,
			Y =>
			{
				for (var X = 0; X < aSize.X; X++)
				{
					var P = Y * 2 * Stride + X * 2;
					var A = aSource[P];
					var B = aSource[P + 1];
					var C = aSource[P + Stride];
					var D = aSource[P + Stride + 1];
					
					tInt32 Average(tInt32 Shift) =>
					(((A >> Shift) & 255) + ((B >> Shift) & 255) + ((C >> Shift) & 255) + ((D >> Shift) & 255) + 2) / 4;
					
					aDestination[Y * aSize.X + X] = (Average(24) << 24) | (Average(16) << 16) | (Average(8) << 8) | Average(0);
				}
			}
		);
	}
}