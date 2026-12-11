using System;
using System.IO;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mVoxelEditorWin;

internal static class mVoxelWorkspace
{
	internal enum tTab
	{
		Document,
		Settings,
		Library,
	}

	internal sealed class tSettings
	{
		internal tBool UseGpu = true;
		internal readonly mVoxelTools.tTools Tools = new();
		internal readonly mVoxelMouseBindings.tProfiles MouseBindings = new();
		internal tBool DepthOutlines { get => Voxel.DepthOutlines; set => Voxel.DepthOutlines = value; }
		internal tBool QuadView;
		internal mVoxelRenderer.tLightColors LightColors = mVoxelRenderer.tLightColors.Default;
		internal readonly mVoxelLightingUI.tPicker LightPicker = new();
		internal readonly mVoxelLightingUI.tPicker ViewPicker = new();
		internal mV3.tV3 BackgroundColor = mV3.V3(255);
		internal mV3.tV3 GridColor = mV3.V3(38, 54, 70);
		internal tText Folder = "";
		internal tText FolderText = "";
		internal tText EdgeText = "32";
		internal tText Error = "";
		internal tInt32 Edge = 32;
		internal readonly mVoxelDisplaySettings.tProfile Voxel = new() { DepthOutlines = true, Smoothing = false };
		internal readonly mVoxelDisplaySettings.tProfile VoxelSpace = new();
		internal readonly mVoxelDisplaySettings.tProfile Scene = new();
		internal readonly mVoxelDisplaySettings.tProfile Thumbnails = new() { ShadowMode = mVoxelRenderer.tShadowMode.Off };
		internal readonly mVoxelDisplaySettings.tProfile Preview = new() { ShadowMode = mVoxelRenderer.tShadowMode.Off };
		internal mVoxelDisplaySettings.tKind DisplayContext;
		internal mVoxelDisplaySettings.tProfile Profile(mVoxelDisplaySettings.tKind aKind) => aKind switch
		{
			mVoxelDisplaySettings.tKind.Voxel => Voxel,
			mVoxelDisplaySettings.tKind.VoxelSpace => VoxelSpace,
			mVoxelDisplaySettings.tKind.Scene => Scene,
			mVoxelDisplaySettings.tKind.Thumbnails => Thumbnails,
			_ => Preview,
		};
		internal tReal32 Scroll;
		internal tReal32 ScrollMax;
	}

	internal static void Start(tWindowState aState)
	{
		aState.ActiveDocument = -1;
		Show(aState, tTab.Library);
	}
	
	internal static void Show(tWindowState aState, tTab aTab)
	{
		mVoxelNavigation.EndPan(aState);
		mVoxelEditorFiles.CancelInteraction(aState);
		mVoxelDocuments.Capture(aState);

		aState.ClearTextFocus = true;
		aState.WorkspaceTab = aTab;
		
		if (aTab == tTab.Library)
		{
			mVoxelLibrary.Ensure(aState);
			aState.Library.Edge = aState.Settings.Edge.ToString();
		}
	}

	internal static void Defaults(tWindowState aState)
	{
		var Profile = aState.Settings.Profile(mVoxelDisplaySettings.Document(aState));
		aState.Editor.ZoomMode = Profile.ZoomMode;
		aState.Editor.Shadow.Mode = Profile.ShadowMode;
		if (aState.Scene is { } Scene) { Scene.ShadowMode = Profile.ShadowMode; }
		
		var Pattern = Path.Combine(
			aState.Editor.RenderEnv.PatternFileWatcher.File.DirectoryName!,
			Profile.Pattern
		);
		
		if (File.Exists(Pattern))
		{
			mVoxelPatternUI.Select(aState, new(Pattern));
		}
	}

	private static void EachDocument(tWindowState aState, mVoxelDisplaySettings.tKind aKind, Action<tWindowState> aApply)
	{
		if (aKind is not (mVoxelDisplaySettings.tKind.Voxel or mVoxelDisplaySettings.tKind.Scene)) { return; }
		mVoxelDocuments.Capture(aState);
		
		if (mVoxelDisplaySettings.Document(aState) == aKind)
		{
			mVoxelZoomUI.EndSmooth(aState);
			aApply(aState);
			mVoxelDocuments.Capture(aState);
		}
		
		var Editor = aState.Editor;
		var Scene = aState.Scene;
		var Scale = aState.VoxelViewScale;
		var Quad = aState.QuadView;
		
		try
		{
			for (var I = 0; I < aState.Documents.Count; I++)
			{
				if (I == aState.ActiveDocument) { continue; }
				var Document = aState.Documents[I];
				if ((Document.Scene == null ? mVoxelDisplaySettings.tKind.Voxel : mVoxelDisplaySettings.tKind.Scene) != aKind) { continue; }
				aState.Editor = Document.Editor;
				aState.Scene = Document.Scene;
				aState.VoxelViewScale = Document.VoxelViewScale;
				aState.QuadView = Document.QuadView;
				aApply(aState);
				Document.Editor = aState.Editor;
				Document.VoxelViewScale = aState.VoxelViewScale;
			}
		}
		finally { aState.Editor = Editor;aState.Scene = Scene;aState.VoxelViewScale = Scale;aState.QuadView = Quad; }
	}

	internal static void SetZoomMode(tWindowState aState, mVoxelZoom.tZoomMode aMode, mVoxelDisplaySettings.tKind? aKind = null)
	{
		var Kind = aKind ?? aState.Settings.DisplayContext;
		aState.Settings.Profile(Kind).ZoomMode = aMode;
		if (Kind == mVoxelDisplaySettings.tKind.VoxelSpace && aState.HeldScaling.HasValue) { mVoxelZoomUI.ApplySpaceZoom(aState); }
		EachDocument(aState, Kind, State => { if (State.Editor.ZoomMode != aMode) { mVoxelZoomUI.Toggle(State); } mVoxelQuadView.SetZoomMode(State, aMode); });
	}

	internal static void SetShadowMode(tWindowState aState, mVoxelRenderer.tShadowMode aMode, mVoxelDisplaySettings.tKind? aKind = null)
	{
		var Kind = aKind ?? aState.Settings.DisplayContext;
		aState.Settings.Profile(Kind).ShadowMode = aMode;
		if (Kind == mVoxelDisplaySettings.tKind.VoxelSpace && aState.HeldScaling.HasValue) { aState.Editor.Shadow.Mode = aMode; }
		EachDocument(aState, Kind, State => { State.Editor.Shadow.Mode = aMode;if (State.Scene is { } Scene) { Scene.ShadowMode = aMode; } });
	}

	internal static void SetPattern(tWindowState aState, FileInfo aFile, mVoxelDisplaySettings.tKind? aKind = null)
	{
		try
		{
			var Check = aState.Editor.RenderEnv;
			Check._LoadPatterns(aFile);
		}
		catch (Exception Error) when (Error is IOException or UnauthorizedAccessException or FormatException or OverflowException or ArgumentException or IndexOutOfRangeException)
		{
			aState.Patterns.Error = Error.Message;
			return;
		}
		
		aState.Patterns.Error = "";
		var Kind = aKind ?? aState.Settings.DisplayContext;
		aState.Settings.Profile(Kind).Pattern = aFile.FullName;
		if (Kind == mVoxelDisplaySettings.tKind.VoxelSpace && aState.HeldScaling.HasValue) { mVoxelPatternUI.Select(aState, aFile); }
		EachDocument(aState, Kind, State => mVoxelPatternUI.Select(State, aFile));
	}

	internal static void Cycle(tWindowState aState, tInt32 aDirection)
	{
		var Count = aState.Documents.Count + 2;
		
		var Current =
		aState.WorkspaceTab == tTab.Settings ? 0
		: aState.WorkspaceTab == tTab.Library ? Count - 1
		: aState.ActiveDocument + 1;
		
		var Next = (Current + aDirection + Count) % Count;

		if (Next == 0)
		{
			Show(aState, tTab.Settings);
		}
		else if (Next == Count - 1)
		{
			Show(aState, tTab.Library);
		}
		else
		{
			mVoxelDocuments.Activate(aState, Next - 1);
		}
	}

	internal static void Draw(
		mRef.tRef<tUIPanel> aRoot,
		tWindowState aState,
		mUIContext.tUIContext aContext,
		mUIInput.tSnapshot aInput
	)
	{
		if (aState.WorkspaceTab == tTab.Library)
		{
			mVoxelLibrary.Draw(aRoot, aState, aContext);
		}
		else
		{
			DrawSettings(aRoot, aState);
		}

		Events(aState, aContext);
		mVoxelShortcuts.ApplyFocus(aRoot, aState);
		mVoxelEditorFiles.DrawDialog(aRoot, aState, aContext, aInput);
		mVoxelDocuments.Capture(aState);
	}

	private static void Events(tWindowState aState, mUIContext.tUIContext aContext)
	{
		while (aState.Events.TryDequeue(out var Event))
		{
			if (mVoxelMeshImport.Drop(aState, Event)) { continue; }
			if (mVoxelBugReports.Event(aState, Event)) { continue; }
			
			if ((SDL.EventType)Event.Type is SDL.EventType.KeyDown or SDL.EventType.KeyUp)
			{
				aState.ControlDown = (Event.Key.Mod & SDL.Keymod.Ctrl) != 0;
				aState.ShiftDown = (Event.Key.Mod & SDL.Keymod.Shift) != 0;
				aState.AltDown = (Event.Key.Mod & SDL.Keymod.Alt) != 0;
			}
			
			if ((SDL.EventType)Event.Type == SDL.EventType.WindowFocusLost)
			{
				aState.ControlDown = aState.ShiftDown = aState.AltDown = false;
			}

			if (aState.File.Dialog != mVoxelEditorFiles.tDialog.None)
			{
				if ((SDL.EventType)Event.Type == SDL.EventType.KeyDown && Event.Key.Key == SDL.Keycode.Escape)
				{
					mVoxelEditorFiles.Cancel(aState);
				}
				
				continue;
			}

			if ((SDL.EventType)Event.Type == SDL.EventType.KeyDown)
			{
				var Focus = aContext.State.Focus;
				var Typing = mVoxelEditorCommands.IsTextField(Focus);
				
				if (mVoxelShortcuts.Global(aState, aContext, Event, Typing))
				{
					continue;
				}
				
				if (Event.Key.Key == SDL.Keycode.Escape && !Event.Key.Repeat)
				{
					aState.ClearTextFocus = true;
					if (aState.WorkspaceTab == tTab.Library) { mVoxelLibrary.DiscardDockField(aState, Focus); }
					if (Focus?.Value == "settings-folder") { aState.Settings.FolderText = aState.Settings.Folder; aState.Settings.Error = ""; }
					if (Focus?.Value == "settings-edge") { aState.Settings.EdgeText = aState.Settings.Edge.ToString(); aState.Settings.Error = ""; }
				}
				
				if (!Typing && !Event.Key.Repeat && Event.Key.Key == SDL.Keycode.F7)
				{
					ToggleRenderer(aState);
				}
			}
			else if ((SDL.EventType)Event.Type == SDL.EventType.MouseWheel && aState.WorkspaceTab == tTab.Settings)
			{
				aState.Settings.Scroll = Math.Clamp(
					aState.Settings.Scroll
					- Event.Wheel.Y * (Event.Wheel.Direction == SDL.MouseWheelDirection.Flipped ? -1 : 1) * 48,
					0,
					aState.Settings.ScrollMax
				);
			}
			else if (aState.WorkspaceTab == tTab.Library)
			{
				mVoxelLibrary.Event(aState, aContext, Event);
			}
		}
	}

	private static void DrawSettings(mRef.tRef<tUIPanel> aRoot, tWindowState aState)
	{
		var Root = aRoot.RequireOpenPanel();
		var State = aState.Settings;
		
		if (State.Folder.Length == 0)
		{
			State.Folder = State.FolderText = aState.File.AssetsDirectory;
		}
		
		using var Panel = new mRef.tRef<tUIPanel>(
			Root with
			{
				Draw = new((0, cTabHeight), (Root.Draw.Size.X, Root.Draw.Size.Y - cTabHeight - mVoxelChrome.StatusHeight), new("settings"), []),
				Input = aState.File.Dialog == mVoxelEditorFiles.tDialog.None ? Root.Input : mUIInput.tSnapshot.Empty,
				AutomationRequests =
				aState.File.Dialog == mVoxelEditorFiles.tDialog.None ? Root.AutomationRequests : [],
				IsRoot = false,
				Size = default,
			}
		);

		Panel.With<mUIButton.tStyle>(
			a => a with { PaddingX = 8, PaddingY = 5 },
			aSettings =>
			mVoxelScrollUI.Pane(
				aSettings,
				"settings-scroll",
				Root.Draw.Size.X,
				Root.Draw.Size.Y - cTabHeight - mVoxelChrome.StatusHeight,
				ref State.Scroll,
				out State.ScrollMax,
				aP =>
				aP.AddListV(
					a => a with { Padding = tUIPadding.All(16), MinSpacing = 10 },
					aP =>
					{
						aP.AddText("GLOBAL SETTINGS", a => a with { Color = new(248, 216, 105) });
						
						if (aState.SettingsFile.Error.Length > 0)
						{
							aP.AddText(aState.SettingsFile.Error, a => a with { Color = new(255, 128, 128) });
						}
						
						aP.AddText("Renderer for all documents and previews");

						aP.AddListH(
							a => a with { MinSpacing = 6 },
							aRow =>
							{
								var Gpu = aState.Editor.RenderEnv.Renderer != null;
								if (mVoxelChrome.Button(aRow, aState, "settings-software", mVoxelIcons.tIcon.Processor, "Software renderer", "Use the software renderer for all documents and previews", !Gpu, aCaption: "Software") && Gpu) { ToggleRenderer(aState); }
								if (mVoxelChrome.Button(aRow, aState, "settings-gpu", mVoxelIcons.tIcon.Gpu, "GPU renderer", "Use the GPU renderer for all documents and previews", Gpu, aCaption: "GPU") && !Gpu) { ToggleRenderer(aState); }
							}
						);

						aP.AddText(aState.Editor.RenderEnv.Renderer?.Name ?? "Software");
						mVoxelDisplaySettings.Draw(aP, aState);
						aP.AddText("LIGHTING", a => a with { Color = new(248, 216, 105) });
						mVoxelLightingUI.DrawGlobal(aP, aState);
						mVoxelBugReports.DrawTools(aP, aState);
						aP.AddText("DEFAULTS FOR NEW TABS", a => a with { Color = new(248, 216, 105) });
						
						aP.AddTextInput(
							new("settings-folder"),
							ref State.FolderText,
							"Asset folder",
							a =>
							a with
							{
								Length = MathF.Min(720, Root.Draw.Size.X - 32),
								FieldHeight = 26,
							}
						);

						if (mVoxelChrome.Button(aP, aState, "settings-folder-apply", mVoxelIcons.tIcon.Check, "Apply asset folder", "Apply asset folder | Enter") || ConfirmField("settings-folder"))
						{
							try
							{
								var Folder = Path.GetFullPath(State.FolderText);
								
								if (!Directory.Exists(Folder))
								{
									throw new DirectoryNotFoundException("Folder not found.");
								}
								
								State.Folder = Folder;
								aState.Library.Root = aState.Library.Directory = Folder;
								aState.Library.FolderPage = 0;
								State.Error = "";
							}
							catch (Exception Error)
							when (Error is IOException or ArgumentException or UnauthorizedAccessException)
							{
								State.Error = Error.Message;
							}
						}

						aP.AddTextInput(
							new("settings-edge"),
							ref State.EdgeText,
							"Item edge (1-256, power of 2)",
							a => a with { Length = 240, FieldHeight = 26 }
						);

						if (mVoxelChrome.Button(aP, aState, "settings-edge-apply", mVoxelIcons.tIcon.Check, "Apply edge length", "Apply edge length | Enter") || ConfirmField("settings-edge"))
						{
							if (tInt32.TryParse(State.EdgeText, out var Edge) && mVoxelSprite.IsEdge(Edge))
							{
								State.Edge = Edge;
								State.Error = "";
							}
							else
							{
								State.Error = "Edge length must be a power of two from 1 to 256.";
							}
						}

						tBool ConfirmField(tText Id)
						{
							var Current = aP.RequireOpenPanel();
							
							return Current.State.Focus == new tUIId(Id)
							&& (Current.Input.IsPressed(SDL.Keycode.Return) || Current.Input.IsPressed(SDL.Keycode.KpEnter));
						}
						
						if (State.Error.Length > 0)
						{
							aP.AddText(State.Error, a => a with { Color = new(255, 128, 128) });
						}
						
						if (aState.RendererError.Length > 0)
						{
							aP.AddText(aState.RendererError, a => a with { Color = new(255, 128, 128) });
						}
					}
				)
			)
		);

		var Done = Panel.RequireOpenPanel();
		
		aRoot.Set(
			mUI.AddElementDraw(
				Root with
				{
					State = Done.State,
					AutomationRequests =
					aState.File.Dialog == mVoxelEditorFiles.tDialog.None
					? Done.AutomationRequests
					: Root.AutomationRequests,
					FocusOrderCurrent = Done.FocusOrderCurrent,
				},
				Done.Draw
			)
		);
	}
}