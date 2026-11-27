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
		internal tBool DepthOutlines { get => Voxel.DepthOutlines; set => Voxel.DepthOutlines = value; }
		internal tBool QuadView;
		internal tText Folder = "";
		internal tText FolderText = "";
		internal tText EdgeText = "32";
		internal tText Error = "";
		internal tInt32 Edge = 32;
		internal readonly mVoxelDisplaySettings.tProfile Voxel = new() { DepthOutlines = true };
		internal readonly mVoxelDisplaySettings.tProfile Scene = new();
		internal readonly mVoxelDisplaySettings.tProfile Thumbnails = new() { ShadowMode = mVoxelRenderer.tShadowMode.Off };
		internal readonly mVoxelDisplaySettings.tProfile Preview = new() { ShadowMode = mVoxelRenderer.tShadowMode.Off };
		internal mVoxelDisplaySettings.tKind DisplayContext;
		internal mVoxelDisplaySettings.tProfile Profile(mVoxelDisplaySettings.tKind aKind) => aKind switch
		{
			mVoxelDisplaySettings.tKind.Voxel => Voxel,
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

	private static void EachDocument(tWindowState aState, Action<tWindowState> aApply)
	{
		var Kind = aState.Settings.DisplayContext;
		if (Kind is not (mVoxelDisplaySettings.tKind.Voxel or mVoxelDisplaySettings.tKind.Scene)) { return; }
		mVoxelDocuments.Capture(aState);
		
		if (mVoxelDisplaySettings.Document(aState) == Kind)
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
				if ((Document.Scene == null ? mVoxelDisplaySettings.tKind.Voxel : mVoxelDisplaySettings.tKind.Scene) != Kind) { continue; }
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

	internal static void SetZoomMode(tWindowState aState, mVoxelZoom.tZoomMode aMode)
	{
		aState.Settings.Profile(aState.Settings.DisplayContext).ZoomMode = aMode;
		EachDocument(aState, State => { if (State.Editor.ZoomMode != aMode) { mVoxelZoomUI.Toggle(State); } mVoxelQuadView.SetZoomMode(State, aMode); });
	}

	internal static void SetShadowMode(tWindowState aState, mVoxelRenderer.tShadowMode aMode)
	{
		aState.Settings.Profile(aState.Settings.DisplayContext).ShadowMode = aMode;
		EachDocument(aState, State => { State.Editor.Shadow.Mode = aMode;if (State.Scene is { } Scene) { Scene.ShadowMode = aMode; } });
	}

	internal static void SetPattern(tWindowState aState, FileInfo aFile)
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
		aState.Settings.Profile(aState.Settings.DisplayContext).Pattern = aFile.FullName;
		EachDocument(aState, State => mVoxelPatternUI.Select(State, aFile));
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
				var Typing = mVoxelEditorCommands.IsTextField(aContext.State.Focus);
				
				if (mVoxelShortcuts.Global(aState, aContext, Event, Typing))
				{
					continue;
				}
				
				if (Event.Key.Key == SDL.Keycode.Escape)
				{
					aState.ClearTextFocus = true;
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
								if (
									aRow.AddButton(
										new("settings-software"),
										"Software",
										a =>
										a with
										{
											BackgroundStyle = a.BackgroundStyle with
											{
												Color =
												aState.Editor.RenderEnv.Renderer == null
												? new(30, 131, 188)
												: new(35, 50, 63),
											},
										}
									)
									&& aState.Editor.RenderEnv.Renderer != null
								)
								{
									ToggleRenderer(aState);
								}
								
								if (
									aRow.AddButton(
										new("settings-gpu"),
										"GPU",
										a =>
										a with
										{
											BackgroundStyle = a.BackgroundStyle with
											{
												Color =
												aState.Editor.RenderEnv.Renderer != null
												? new(30, 131, 188)
												: new(35, 50, 63),
											},
										}
									)
									&& aState.Editor.RenderEnv.Renderer == null
								)
								{
									ToggleRenderer(aState);
								}
							}
						);

						aP.AddText(aState.Editor.RenderEnv.Renderer?.Name ?? "Software");
						mVoxelDisplaySettings.Draw(aP, aState);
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

						if (aP.AddButton(new("settings-folder-apply"), "Apply folder"))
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

						if (aP.AddButton(new("settings-edge-apply"), "Apply edge length"))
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

						aP.AddText("Asset folder and edge length apply to new items.");
						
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