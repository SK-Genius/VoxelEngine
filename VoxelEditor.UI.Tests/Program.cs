using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mEvents;
using static mV2;
using static mV3;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class Program
{
	private static tInt32 Checks;
	private static tText? ScreenshotDirectory;
	private static tBool CheckClipboard = true;

	[STAThread]
	private static tInt32 Main(tText[] aArguments)
	{
		Directory.SetCurrentDirectory(AppContext.BaseDirectory);
		ConfigureGraphics();
		CheckClipboard = !aArguments.Contains("--skip-clipboard-checks");
		
		if (aArguments.Contains("--screenshots"))
		{
			ScreenshotDirectory = Path.Combine(AppContext.BaseDirectory, "UI-Preview");
		}

		try
		{
			var Result = mUI.Run<tWindowState>(
				aSettings =>
				aSettings with
				{
					WindowTitle = "Voxel UI checks",
					WindowWidth = 1280,
					WindowHeight = 800,
					FontPath = aArguments.Contains("--default-font") ? null : Path.Combine(AppContext.BaseDirectory, cFontFile),
					WindowFlags =
					SDL.WindowFlags.Hidden | SDL.WindowFlags.Resizable | SDL.WindowFlags.HighPixelDensity,
					BlockOnInput = false,
					HasVSync = false,
					HasTextInputStarted = false,
					CloseOnEscape = false,
				},
				_ => new tNoAutomation(),
				(aState, aContext) =>
				{
					if (aState.Initialized)
					{
						return;
					}
					
					aState.Initialized = true;

					if (aArguments.Contains("--view-color-checks"))
					{
						Checks += ViewColorChecks.Run(aContext);
					}
					else if (aArguments.Contains("--procedural-checks"))
					{
						Checks += ProceduralChecks.Run(aContext, ScreenshotDirectory);
					}
					else if (aArguments.Contains("--input-settings-checks"))
					{
						Checks += InputSettingsChecks.Run(aContext);
					}
					else if (aArguments.Contains("--mouse-binding-checks"))
					{
						Checks += MouseBindingChecks.Run(aContext);
					}
					else if (aArguments.Contains("--ui-concept-checks"))
					{
						Checks += UiConceptChecks.Run(aContext, ScreenshotDirectory);
					}
					else if (aArguments.Contains("--animation-checks"))
					{
						Checks += AnimationChecks.Run(aContext, ScreenshotDirectory);
					}
					else if (aArguments.Contains("--scene-axis-checks"))
					{
						Checks += SceneAxisChecks.Run(aContext, ScreenshotDirectory, aArguments.Contains("--axis-report") ? aArguments[Array.IndexOf(aArguments, "--axis-report") + 1] : null);
					}
					else if (aArguments.Contains("--light-change-report-checks"))
					{
						Checks += LightChangeReportChecks.Run(aContext, aArguments[Array.IndexOf(aArguments, "--light-change-report-checks") + 1]);
					}
					else if (aArguments.Contains("--mouse-tool-checks"))
					{
						Checks += MouseToolChecks.Run(aContext, ScreenshotDirectory);
					}
					else if (aArguments.Contains("--ui-polish-checks"))
					{
						Checks += UiPolishChecks.Run(aContext, ScreenshotDirectory);
					}
					else if (aArguments.Contains("--culling-benchmark"))
					{
						Checks += CullingChecks.Benchmark(
							aContext,
							aArguments.Contains("--high-zoom") ? 36 : 6,
							aArguments.Contains("--fitted")
						);
					}
					else if (aArguments.Contains("--metric-checks"))
					{
						Checks += MetricChecks.Run(aContext);
					}
					else if (aArguments.Contains("--layer-checks"))
					{
						Checks += LayerChecks.Run(aContext, ScreenshotDirectory);
					}
					else if (aArguments.Contains("--browser-checks"))
					{
						Checks += BrowserChecks.Run(aContext, ScreenshotDirectory);
					}
					else if (aArguments.Contains("--undo-checks"))
					{
						Checks += UndoChecks.Run(aContext);
					}
					else if (aArguments.Contains("--file-checks"))
					{
						Checks += FileChecks.Run(aContext, ScreenshotDirectory);
					}
					else if (aArguments.Contains("--depth-outline-report-checks"))
					{
						Checks += ReportedDepthOutlineChecks.Run(aContext, aArguments[Array.IndexOf(aArguments, "--depth-outline-report-checks") + 1], ScreenshotDirectory);
					}
					else if (aArguments.Contains("--voxel-reference-checks"))
					{
						Checks += ReferenceChecks.Run(aContext, ScreenshotDirectory);
					}
					else if (aArguments.Contains("--reference-report-checks"))
					{
						Checks += ReferenceChecks.Reported(aContext, aArguments[Array.IndexOf(aArguments, "--reference-report-checks") + 1], ScreenshotDirectory);
					}
					else if (aArguments.Contains("--mesh-import-checks"))
					{
						Checks += MeshImportChecks.Run(aContext, ScreenshotDirectory);
					}
					else if (aArguments.Contains("--selection-transform-checks"))
					{
						Checks += SelectionTransformChecks.Run(aContext, ScreenshotDirectory);
					}
					else if (aArguments.Contains("--voxel-selection-checks"))
					{
						Checks += VoxelSelectionChecks.Run(aContext, ScreenshotDirectory);
					}
					else if (aArguments.Contains("--axis-sync-checks"))
					{
						Checks += AxisSyncChecks.Run(aContext, ScreenshotDirectory);
					}
					else if (aArguments.Contains("--axis-grid-checks"))
					{
						Checks += AxisGridChecks.Run(aContext, ScreenshotDirectory);
					}
					else if (aArguments.Contains("--quad-view-checks"))
					{
						Checks += QuadViewChecks.Run(aContext, ScreenshotDirectory);
					}
					else if (aArguments.Contains("--outline-profile-checks"))
					{
						Checks += OutlineProfileChecks.Run(aContext, ScreenshotDirectory);
					}
					else if (aArguments.Contains("--depth-outline-checks"))
					{
						Checks += DepthOutlineChecks.Run(aContext, ScreenshotDirectory);
					}
					else if (aArguments.Contains("--settings-persistence-checks"))
					{
						Checks += SettingsPersistenceChecks.Run(aContext);
						Checks += InputSettingsChecks.Run(aContext);
					}
					else if (aArguments.Contains("--reported-settings-checks"))
					{
						Checks += ReportedSettingsChecks.Run(aContext, ScreenshotDirectory);
					}
					else if (aArguments.Contains("--bug-report-checks"))
					{
						Checks += BugReportChecks.Run(aContext, ScreenshotDirectory);
					}
					else if (aArguments.Contains("--shortcut-checks"))
					{
						Checks += ShortcutChecks.Run(aContext, ScreenshotDirectory);
					}
					else if (aArguments.Contains("--library-tag-checks"))
					{
						Checks += LibraryTagChecks.Run(aContext);
					}
					else if (aArguments.Contains("--metadata-checks"))
					{
						Checks += MetadataChecks.Run(aContext, ScreenshotDirectory);
					}
					else if (aArguments.Contains("--pixel-font-checks"))
					{
						Checks += PixelFontChecks.Run(aContext, ScreenshotDirectory);
					}
					else if (aArguments.Contains("--lazy-thumbnail-checks"))
					{
						Checks += LazyThumbnailChecks.Run(aContext);
					}
					else if (aArguments.Contains("--library-folder-checks"))
					{
						Checks += LibraryFolderChecks.Run(aContext, ScreenshotDirectory);
					}
					else if (aArguments.Contains("--startup-checks"))
					{
						Checks += StartupChecks.Run(aContext, ScreenshotDirectory);
					}
					else if (aArguments.Contains("--workspace-checks"))
					{
						Checks += WorkspaceChecks.Run(aContext, ScreenshotDirectory);
					}
					else if (aArguments.Contains("--workflow-checks"))
					{
						Checks += WorkflowChecks.Run(aContext);
					}
					else if (aArguments.Contains("--environment-checks"))
					{
						Checks += EnvironmentChecks.Run(aContext, ScreenshotDirectory);
					}
					else if (aArguments.Contains("--item-command-scope-checks"))
					{
						Checks += ItemCommandScopeChecks.Run(aContext);
					}
					else if (aArguments.Contains("--smooth-scale-checks"))
					{
						Checks += SmoothScaleChecks.Run(aContext, ScreenshotDirectory);
					}
					else if (aArguments.Contains("--shader-loading-checks"))
					{
						Checks += ShaderLoadingChecks.Run(aContext, ScreenshotDirectory);
					}
					else if (aArguments.Contains("--asset-smoothing-checks"))
					{
						Checks += AssetSmoothingChecks.Run(aContext);
						Checks += SmoothingModeChecks.Run(aContext);
					}
					else if (aArguments.Contains("--group-color-checks"))
					{
						Checks += GroupColorChecks.Run(aContext, ScreenshotDirectory);
					}
					else if (aArguments.Contains("--missing-asset-checks"))
					{
						Checks += MissingAssetChecks.Run(aContext, ScreenshotDirectory);
					}
					else if (aArguments.Contains("--group-checks"))
					{
						Checks += GroupChecks.Run(aContext, ScreenshotDirectory);
					}
					else if (aArguments.Contains("--scene-clipboard-checks"))
					{
						Checks += SceneClipboardChecks.Run(aContext);
					}
					else if (aArguments.Contains("--zoom-parity-checks"))
					{
						Checks += ZoomParityChecks.Run(aContext);
					}
					else if (aArguments.Contains("--pixel-upscale-checks"))
					{
						Checks += PixelUpscaleChecks.Run(aContext);
					}
					else if (aArguments.Contains("--pattern-selection-checks"))
					{
						Checks += PatternSelectionChecks.Run(aContext, ScreenshotDirectory);
					}
					else if (aArguments.Contains("--material-checks"))
					{
						Checks += MaterialChecks.Run(aContext, ScreenshotDirectory);
					}
					else if (aArguments.Contains("--surface-paint-checks"))
					{
						Checks += SurfacePaintChecks.Run(aContext);
					}
					else if (aArguments.Contains("--paint-checks"))
					{
						Checks += PaintChecks.Run(aContext);
					}
					else if (aArguments.Contains("--click-checks"))
					{
						Checks += ClickChecks.Run(aContext);
					}
					else if (aArguments.Contains("--point-light-checks"))
					{
						Checks += PointLightChecks.Run(aContext, ScreenshotDirectory);
					}
					else if (aArguments.Contains("--wheel-checks"))
					{
						Checks += WheelChecks.Run(aContext);
					}
					else if (aArguments.Contains("--color-dock-checks"))
					{
						Checks += ColorDockChecks.Run(aContext, ScreenshotDirectory);
					}
					else if (aArguments.Contains("--atlas-cadence-checks"))
					{
						Checks += AtlasCadenceChecks.Run(aContext);
					}
					else if (aArguments.Contains("--interaction-checks"))
					{
						Checks += InteractionChecks.Run(aContext, ScreenshotDirectory, CheckClipboard);
					}
					else if (aArguments.Contains("--floor-checks"))
					{
						Checks += FloorChecks.Run(aContext, ScreenshotDirectory);
					}
					else if (aArguments.Contains("--base2-checks"))
					{
						Checks += Base2Checks.Run(aContext, ScreenshotDirectory);
					}
					else if (aArguments.Contains("--character-group-checks"))
					{
						Checks += CharacterGroupChecks.Run(aContext, aArguments[Array.IndexOf(aArguments, "--character-group-checks") + 1]);
					}
					else if (aArguments.Contains("--pipoya-checks"))
					{
						Checks += PipoyaChecks.Run(
							aContext,
							aArguments[Array.IndexOf(aArguments, "--pipoya-checks") + 1],
							ScreenshotDirectory
						);
					}
					else if (aArguments.Contains("--asset-package-checks"))
					{
						Checks += AssetPackageChecks.Run(
							aContext,
							aArguments[Array.IndexOf(aArguments, "--asset-package-checks") + 1],
							aArguments.FirstOrDefault(a => a.StartsWith("--catalog="))?[10..] ?? "VoxChars_Set.json",
							ScreenshotDirectory
						);
					}
					else if (aArguments.Contains("--school-checks"))
					{
						Checks += SchoolChecks.Run(aContext, ScreenshotDirectory);
					}
					else if (aArguments.Contains("--mirror-checks"))
					{
						Checks += MirrorChecks.Run(aContext);
					}
					else if (aArguments.Contains("--zoom-mode-checks"))
					{
						Checks += ZoomModeChecks.Run(aContext, ScreenshotDirectory);
					}
					else if (aArguments.Contains("--viewport-checks"))
					{
						Checks += ViewportChecks.Run(aContext, ScreenshotDirectory);
					}
					else if (aArguments.Contains("--shadow-mode-checks"))
					{
						Checks += ShadowModeChecks.Run(aContext);
					}
					else if (aArguments.Contains("--object-rotation-checks"))
					{
						Checks += ObjectRotationInputChecks.Run(aContext);
						Checks += ObjectRotationChecks.Run(aContext);
					}
					else if (aArguments.Contains("--shadow-offset-checks"))
					{
						Checks += ShadowOffsetChecks.Run(aContext);
					}
					else if (aArguments.Contains("--resident-checks"))
					{
						Checks += NativeHostChecks.Run(aContext, ScreenshotDirectory);
					}
					else if (aArguments.Contains("--resident-benchmark"))
					{
						Checks += NativeHostChecks.Run(aContext, ScreenshotDirectory, true);
					}
					else if (aArguments.Contains("--software-benchmark"))
					{
						Checks += SoftwareHostChecks.Run(aContext, true, ScreenshotDirectory);
					}
					else
					{
						Run(aState, aContext);
					}

					aContext.Running = false;
				}
			);

			if (Result != 0)
			{
				return Result;
			}
			
			Console.WriteLine($"PASS: {Checks} SDL editor UI checks.");
			return 0;
		}
		catch (Exception Error)
		{
			Console.Error.WriteLine(Error);
			return 1;
		}
	}

	private static void Run(tWindowState aState, mUIContext.tUIContext aContext)
	{
		aState.ShowView = aState.ShowLighting = aState.ShowDebug = aState.ShowObjects = aState.ShowColorDefaults = true;
		
		void Draw(mUIInput.tSnapshot? aInput = null)
		{
			mVoxelEditorUI.Draw(aState, aContext, aInput ?? mUIInput.tSnapshot.Empty);
			NativeCapture.Read(aState);
		}

		void Check(tBool aCondition, tText aMessage)
		{
			if (!aCondition)
			{
				throw new Exception(aMessage);
			}
			
			Checks += 1;
		}

		void Invoke(tText aId)
		{
			if (EditorTestCommands.TryInvoke(aState, aContext, aId, () => Draw())) { return; }
			aContext.QueueUIAutomationRequest(new(new(aId), mUIAutomationShared.tAction.Invoke, null));
			Draw();
		}

		void Button(SDL.EventType aType, tReal32 aX, tReal32 aY, tNat8 aButton = 1)
		{
			SDL.RenderCoordinatesToWindow(aContext.Renderer, aX, aY, out var X, out var Y);
			var Modifier = new SDL.Event { Type = (tNat32)SDL.EventType.KeyDown };
			Modifier.Key.Key = SDL.Keycode.LCtrl;
			Modifier.Key.Mod = aButton == 1 && aX >= cSidebarWidth ? SDL.Keymod.LCtrl : SDL.Keymod.None;
			aState.Events.Enqueue(Modifier);
			var Event = new SDL.Event { Type = (tNat32)aType };
			Event.Button.Button = aButton;
			Event.Button.WindowID = SDL.GetWindowID(aContext.Window);
			Event.Button.X = X;
			Event.Button.Y = Y;
			aState.Events.Enqueue(Event);
		}

		void Key(SDL.EventType aType, SDL.Keycode aKey, SDL.Keymod aModifiers = SDL.Keymod.None, tBool aRepeat = false)
		{
			var Event = new SDL.Event { Type = (tNat32)aType };
			Event.Key.Key = aKey;
			Event.Key.Mod = aModifiers;
			Event.Key.Repeat = aRepeat;
			aState.Events.Enqueue(Event);
			Draw();
		}

		tNat8[] Colors() => aState.Editor.TargetBlock.Cast<tColor>().Select(_ => _.Value).ToArray();

		tV2 ViewportSize() => mVoxelEditorLayout.Viewport(aState);

		foreach (var Gpu in new[] { false, true })
		{
			Console.WriteLine($"UI input checks: {(Gpu ? "GPU" : "CPU")}");
			aState.Editor = mVoxelEditor.Create(V2(976, 800), 1);
			aState.VoxelViewScale = 1;
			aState.Editor.MousePos = V2(-1);
			aState.Editor.RenderEnv.Angle = 3;
			aState.Editor.RenderEnv._Update();
			aState.Editor.TargetBlock = mVoxelSprite.Create(8);

			for (var X = 3; X <= 5; X += 1)
			{
				for (var Y = 3; Y <= 5; Y += 1)
				{
					for (var Z = 3; Z <= 5; Z += 1)
					{
						aState.Editor.TargetBlock[X, Y, Z] = RGB(1, 2, 3);
					}
				}
			}

			aState.Mouse = null;

			if (Gpu)
			{
				Invoke("renderer-toggle");
				Check(aState.Editor.RenderEnv.Renderer != null, $"GPU unavailable: {aState.RendererError}");
			}

			Draw();
			
			Check(
				aState.Editor.Canvas.Size == ViewportSize(),
				$"Canvas must exclude the sidebar: {aState.Editor.Canvas.Size}, expected {ViewportSize()}."
			);
			
			var Initial = Colors();

			for (tNat8 R = 0; R <= 4; R += 1)
			{
				for (tNat8 G = 0; G <= 4; G += 1)
				{
					for (tNat8 B = 0; B <= 4; B += 1)
					{
						aState.Editor.SelectedColor = RGB(R, G, B);
						Draw();
						
						Check(
							aState.Editor.SelectedColor == RGB(R, G, B),
							"Drawing the color controls changed the selected color."
						);
					}
				}
			}

			Invoke("color-0-4");
			Invoke("color-1-0");
			Invoke("color-2-4");
			Check(aState.Editor.SelectedColor == RGB(4, 0, 4), "Color controls did not select RGB(4,0,4).");

			// One short click can contain both button transitions in a single frame.
			aContext.PollInput();

			foreach (var Type in new[] { SDL.EventType.MouseButtonDown, SDL.EventType.MouseButtonUp })
			{
				var Event = new SDL.Event { Type = (tNat32)Type };
				Event.Button.Button = 1;
				Event.Button.WindowID = SDL.GetWindowID(aContext.Window);
				SDL.PushEvent(ref Event);
			}

			var Click = aContext.PollInput();
			Check(Click.MouseLeftPressed && Click.MouseLeftReleased, "GUI_Lib lost a click between frames.");
			var Rect = aContext.State.ElementRectsPrev[new("color-0-3")];
			aState.SidebarScroll = Math.Clamp(aState.SidebarScroll + Rect.Pos.Y - 400, 0, aState.SidebarScrollMax);
			Draw();
			Rect = aContext.State.ElementRectsPrev[new("color-0-3")];
			var Mouse = (X: Rect.Pos.X + Rect.Size.X / 2, Y: Rect.Pos.Y + Rect.Size.Y / 2);
			var BeforeZoom = aState.ViewZoom;
			Button(SDL.EventType.MouseButtonDown, Mouse.X, Mouse.Y);
			Button(SDL.EventType.MouseButtonUp, Mouse.X, Mouse.Y);
			Draw(Click with { Mouse = Mouse, MouseLeftDown = false });
			Check(aState.Editor.SelectedColor == RGB(3, 0, 4), "The remaining color control lost a short click.");
			Key(SDL.EventType.KeyDown, SDL.Keycode.Plus);
			Key(SDL.EventType.KeyUp, SDL.Keycode.Plus);
			
			Check(
				Math.Abs(aState.ViewZoom - BeforeZoom * 1.25f) < .00001f
				&& aState.Editor.Canvas.Size
				== V2(
					(tInt32)MathF.Ceiling(ViewportSize().X / aState.ViewZoom),
					(tInt32)MathF.Ceiling(ViewportSize().Y / aState.ViewZoom)
				),
				"Keyboard zoom did not size the render buffer to cover the viewport."
			);
			
			Check(Initial.SequenceEqual(Colors()), "A sidebar click edited voxels.");
			aState.SidebarScroll = 0;
			Draw();
			Invoke("zoom-out");

			foreach (var Mode in Enum.GetValues<tDebugRenderMode>())
			{
				Invoke($"debug-{Mode}");
				Check(aState.Editor.DebugRenderMode == Mode, $"Debug button {Mode} failed.");
			}

			Invoke("debug-None");
			var Direction = aState.Editor.RenderEnv.Dir;
			Invoke("camera-right");
			Check(aState.Editor.RenderEnv.Dir != Direction, "Camera button did not rotate.");
			Invoke("camera-left");
			Key(SDL.EventType.KeyDown, SDL.Keycode.LShift, SDL.Keymod.LShift);
			Key(SDL.EventType.KeyDown, SDL.Keycode.RShift, SDL.Keymod.Shift);
			Key(SDL.EventType.KeyUp, SDL.Keycode.LShift, SDL.Keymod.RShift);
			Check(aState.Editor.Keys.HasFlag(tKeys.Shift), "Releasing one Shift key cleared the other.");
			Key(SDL.EventType.KeyUp, SDL.Keycode.RShift);
			Check(!aState.Editor.Keys.HasFlag(tKeys.Shift), "Released modifier remained active.");
			Invoke("light-down");
			Check(aState.Editor.RenderEnv.LightDirection != V3(0, 0, 9), "Light button did not change lighting.");

			// Cancelling a selection on the sidebar must leave the volume intact.
			var Center = ViewportSize() / 2 + V2(cSidebarWidth, cTabHeight);
			Button(SDL.EventType.MouseButtonDown, Center.X, Center.Y);
			Button(SDL.EventType.MouseButtonUp, 100, 200);
			Draw();
			
			Check(
				Initial.SequenceEqual(Colors()) && !aState.Editor.Keys.HasFlag(tKeys.MouseLeft),
				"Releasing a viewport drag on the sidebar committed it."
			);
			
			Button(SDL.EventType.MouseButtonDown, Center.X, Center.Y, 3);
			Button(SDL.EventType.MouseButtonUp, Center.X, Center.Y, 3);
			Draw();
			Check(Initial.SequenceEqual(Colors()), "Plain right click must leave voxel geometry unchanged.");
			Draw();
			Invoke("edit-mode-Erase");
			Button(SDL.EventType.MouseButtonDown, Center.X, Center.Y);
			Button(SDL.EventType.MouseButtonUp, Center.X, Center.Y);
			Draw();
			Check(!Initial.SequenceEqual(Colors()), "The eraser tool did not delete a voxel.");
			Invoke("edit-mode-Build");
			var BeforeAdd = Colors();
			Button(SDL.EventType.MouseButtonDown, Center.X, Center.Y);
			Button(SDL.EventType.MouseButtonUp, Center.X, Center.Y);
			Draw();
			Check(!BeforeAdd.SequenceEqual(Colors()), "Viewport left click did not add a voxel.");

			// The pointer keeps its screen location with a fresh, vertically flipped
			// render buffer, including fractional texture overscan at the clip edge.
			var Wheel = new SDL.Event { Type = (tNat32)SDL.EventType.MouseWheel };
			var WheelPoint = (X: Center.X + 11f, Y: Center.Y - 17f);
			
			SDL.RenderCoordinatesToWindow(
				aContext.Renderer,
				WheelPoint.X,
				WheelPoint.Y,
				out Wheel.Wheel.MouseX,
				out Wheel.Wheel.MouseY
			);
			
			Wheel.Wheel.Y = 1;
			aState.ControlDown = true;
			aState.Events.Enqueue(Wheel);
			Draw();
			aState.ControlDown = false;
			var Cursor = CanvasInput.At(aContext, aState, aState.Editor.MousePos);
			
			Check(
				Math.Abs(Cursor.X - WheelPoint.X) <= aState.DisplayZoom / 2 + .01f
				&& Math.Abs(Cursor.Y - WheelPoint.Y) <= aState.DisplayZoom / 2 + .01f,
				"Wheel zoom used the old canvas or ignored the vertical display transform for picking."
			);
			
			SDL.SetWindowSize(aContext.Window, 1001, 703);
			Draw();
			
			Check(
				aState.Editor.Canvas.Size
				== V2(
					(tInt32)MathF.Ceiling(ViewportSize().X / aState.DisplayZoom),
					(tInt32)MathF.Ceiling(ViewportSize().Y / aState.DisplayZoom)
				),
				"Viewport resize did not respect zoom."
			);
			
			var ImageRect = aContext.State.ElementRectsPrev[new("viewport")];
			Button(SDL.EventType.MouseButtonDown, ImageRect.Pos.X - 0.25f, ImageRect.Pos.Y - 0.25f);
			Button(SDL.EventType.MouseButtonUp, ImageRect.Pos.X - 0.25f, ImageRect.Pos.Y - 0.25f);
			Draw();
			Check(aState.Editor.MousePos == V2(-1, -1), "The top letterbox border was treated as an image pixel.");
			var FocusLost = new SDL.Event { Type = (tNat32)SDL.EventType.WindowFocusLost };
			aState.Events.Enqueue(FocusLost);
			Draw();
			
			Check(
				aState.Editor.Keys == tKeys.None && aState.Editor.MousePos == V2(-1),
				"Lost focus did not cancel editor input."
			);
			
			SDL.SetWindowSize(aContext.Window, 1280, 800);
			
			if (Gpu)
			{
				Invoke("renderer-toggle");
				Check(aState.Editor.RenderEnv.Renderer == null, "Switching back to software failed.");
			}
		}

		Console.WriteLine("UI shortcut checks");
		Checks += ShortcutChecks.Run(aContext, ScreenshotDirectory);
		Console.WriteLine("UI library tag checks");
		Checks += LibraryTagChecks.Run(aContext);
		Console.WriteLine("UI metadata checks");
		Checks += MetadataChecks.Run(aContext, ScreenshotDirectory);
		Console.WriteLine("UI proportional font checks");
		Checks += PixelFontChecks.Run(aContext, ScreenshotDirectory);
		Console.WriteLine("UI lazy thumbnail checks");
		Checks += LazyThumbnailChecks.Run(aContext);
		Console.WriteLine("UI depth outline checks");
		Checks += DepthOutlineChecks.Run(aContext, ScreenshotDirectory);
		Console.WriteLine("UI four-view checks");
		Checks += QuadViewChecks.Run(aContext, ScreenshotDirectory);
		Console.WriteLine("UI plane editing checks");
		Checks += LayerChecks.Run(aContext, ScreenshotDirectory);
		Console.WriteLine("UI voxel selection checks");
		Checks += VoxelSelectionChecks.Run(aContext, ScreenshotDirectory);
		Console.WriteLine("UI settings persistence checks");
		Checks += SettingsPersistenceChecks.Run(aContext);
		Console.WriteLine("UI library folder checks");
		Checks += LibraryFolderChecks.Run(aContext, ScreenshotDirectory);
		Console.WriteLine("UI startup and icon checks");
		Checks += StartupChecks.Run(aContext, ScreenshotDirectory);
		Console.WriteLine("UI workspace checks");
		Checks += WorkspaceChecks.Run(aContext, ScreenshotDirectory);
		Console.WriteLine("UI workflow checks");
		Checks += WorkflowChecks.Run(aContext);
		Console.WriteLine("UI file checks");
		Checks += FileChecks.Run(aContext, ScreenshotDirectory);
		Console.WriteLine("UI thumbnail checks");
		Checks += ThumbnailChecks.Run(aContext.Renderer);
		Console.WriteLine("UI GPU thumbnail checks");
		Checks += ThumbnailChecks.Run(aContext.Renderer, true);
		Console.WriteLine("UI scene browser checks");
		Checks += BrowserChecks.Run(aContext, ScreenshotDirectory);
		Console.WriteLine("UI environment checks");
		Checks += EnvironmentChecks.Run(aContext, ScreenshotDirectory);
		Console.WriteLine("UI missing asset checks");
		Checks += MissingAssetChecks.Run(aContext, ScreenshotDirectory);
		Console.WriteLine("UI voxel group checks");
		Checks += GroupChecks.Run(aContext, ScreenshotDirectory);
		Console.WriteLine("UI scene axis checks");
		Checks += SceneAxisChecks.Run(aContext, ScreenshotDirectory);
		Console.WriteLine("UI scene clipboard checks");
		Checks += SceneClipboardChecks.Run(aContext);
		Console.WriteLine("UI metric checks");
		Checks += MetricChecks.Run(aContext);
		Console.WriteLine("UI undo checks");
		Checks += UndoChecks.Run(aContext);
		Console.WriteLine("UI smooth 3x checks");
		Checks += ItemCommandScopeChecks.Run(aContext);
		Checks += SmoothScaleChecks.Run(aContext, ScreenshotDirectory);
		Console.WriteLine("UI asset smoothing checks");
		Checks += AssetSmoothingChecks.Run(aContext);
		Checks += SmoothingModeChecks.Run(aContext);
		Console.WriteLine("UI zoom parity checks");
		Checks += ZoomParityChecks.Run(aContext);
		Checks += PixelUpscaleChecks.Run(aContext);
		Console.WriteLine("UI pattern selection checks");
		Checks += PatternSelectionChecks.Run(aContext, ScreenshotDirectory);
		Console.WriteLine("UI resident transfer checks");
		Checks += NativeHostChecks.Run(aContext, null);
		Console.WriteLine("UI software tile checks");
		Checks += SoftwareHostChecks.Run(aContext, false, null);
		Console.WriteLine("UI shadow offset checks");
		Checks += ShadowOffsetChecks.Run(aContext);
		Checks += ObjectRotationInputChecks.Run(aContext);
		Checks += ObjectRotationChecks.Run(aContext);
		Console.WriteLine("UI shadow mode checks");
		Checks += ShadowModeChecks.Run(aContext);
		Console.WriteLine("UI zoom mode checks");
		Checks += ZoomModeChecks.Run(aContext);
		Console.WriteLine("UI material checks");
		Checks += MaterialChecks.Run(aContext);
		Console.WriteLine("UI paint checks");
		Checks += PaintChecks.Run(aContext);
		Console.WriteLine("UI click checks");
		Checks += ClickChecks.Run(aContext);
		Console.WriteLine("UI point light checks");
		Checks += PointLightChecks.Run(aContext, ScreenshotDirectory);
		Console.WriteLine("UI wheel checks");
		Checks += WheelChecks.Run(aContext);
		Console.WriteLine("UI color dock checks");
		Checks += ColorDockChecks.Run(aContext, ScreenshotDirectory);
		Console.WriteLine("UI interaction checks");
		Checks += InteractionChecks.Run(aContext, ScreenshotDirectory, CheckClipboard);
		Console.WriteLine("UI floor checks");
		Checks += FloorChecks.Run(aContext, ScreenshotDirectory);
		Console.WriteLine("UI mirror checks");
		Checks += MirrorChecks.Run(aContext);
	}

	private sealed class tNoAutomation : mUIAutomationShared.iProviderBackend
	{
		public tText LogPath => "";

		public void Dispose() { }

		public void OnUIAutomationChanged(
			mUIAutomationShared.tSnapshot aPrevious,
			mUIAutomationShared.tSnapshot aCurrent,
			ImmutableArray<mUIAutomationShared.tChange> aChanges
		) { }
	}
}