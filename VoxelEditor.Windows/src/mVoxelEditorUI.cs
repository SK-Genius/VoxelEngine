using System;
using System.Diagnostics;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using static mVoxelEditor;
using static mVoxelEditorWin;
using static mVoxelRenderer;
using static mVoxelFrameTimings.tPhase;

internal static class mVoxelEditorUI
{
	internal static void Draw(tWindowState aState, mUIContext.tUIContext aContext, mUIInput.tSnapshot aInput, tBool aCaptureReport = true)
	{
		while (aState.MeshDrops.TryDequeue(out var PathName)) { mVoxelMeshImport.OpenDropped(aState, PathName); }
		var Timings = aState.FrameTimings;
		if (aState.WorkspaceTab != mVoxelWorkspace.tTab.Library) { aState.Library.ClearTools(); }
		var Start = Stopwatch.GetTimestamp();
		aInput = mVoxelAnimationEditor.Input(aState, aInput, aContext.State.Focus);
		
		if (mVoxelShortcuts.CanvasOwnsEnter(aState, aContext.State.Focus))
		{
			aInput = aInput with { KeysPressed = aInput.KeysPressed.Remove(SDL3.SDL.Keycode.Return).Remove(SDL3.SDL.Keycode.KpEnter) };
		}
		
		mVoxelAnimationEditor.Tick(aState);
		mVoxelMeshImport.Tick(aState);
		
		if (aState.Settings.Folder.Length == 0)
		{
			aState.Settings.Folder = aState.Settings.FolderText = aState.File.AssetsDirectory;
		}

		aState.ClearTextFocus = false;
		mVoxelChrome.BeginFrame(aState);
		
		// Space belongs to the held editor preview. A focused button must not
		// also toggle its setting before ProcessInput captures the previous view.
		if (
			aState.WorkspaceTab == mVoxelWorkspace.tTab.Document
			&& aState.File.Dialog == mVoxelEditorFiles.tDialog.None
			&& !mVoxelEditorCommands.IsTextField(aContext.State.Focus)
			&& aInput.IsPressed(SDL3.SDL.Keycode.Space)
		)
		{
			aInput = aInput with { KeysPressed = aInput.KeysPressed.Remove(SDL3.SDL.Keycode.Space) };
		}
		
		if (
			aInput.MouseLeftPressed
			&& aState.Scene is { Selected: >= 0, PlaceMode: false }
			&& aContext.State.Focus is { } Focus
			&& (Focus == new tUIId("scene-x") || Focus == new tUIId("scene-y") || Focus == new tUIId("scene-z"))
			&& aContext.State.ElementRectsPrev.TryGetValue(Focus, out var Field)
			&& !Field.Contains(aInput.Mouse)
		)
		{
			mVoxelSceneEditor.Place(aState, true);
		}
		
		aState.UIRenderer = aContext.Renderer;
		aState.Thumbnails.UseGpu(aState.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer);
		aState.Previews.UseGpu(aState.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer);
		var PatternDirectory = AppContext.BaseDirectory;
		aState.Thumbnails.Configure(aState.Settings.Thumbnails.Snapshot(PatternDirectory));
		aState.Previews.Configure(aState.Settings.Preview.Snapshot(PatternDirectory));
		aState.Thumbnails.BeginFrame();
		aState.Previews.BeginFrame();
		mVoxelAssetDock.Refresh(aState);
		mVoxelReferencesView.Refresh(aState);

		if (
			aState.File.Dialog == mVoxelEditorFiles.tDialog.Open
			&& !aState.File.OpenScenes
			&& aContext.State.Focus == new tUIId("file-filter")
			&& !aInput.IsDown(SDL3.SDL.Keycode.LShift)
			&& !aInput.IsDown(SDL3.SDL.Keycode.RShift)
			&& (aInput.IsPressed(SDL3.SDL.Keycode.Tab) || aInput.IsPressed(SDL3.SDL.Keycode.Return))
		)
		{
			var Tag = mVoxelAssets
			.SuggestTags(mVoxelAssets.Scan(mVoxelEditorFiles.BrowserDirectory(aState.File)), aState.File.Query)
			.FirstOrDefault();
			
			if (Tag != null)
			{
				aState.File.Query = mVoxelAssets.CompleteTag(aState.File.Query, Tag);
				aState.File.Scroll = 0;
				
				aInput = aInput with
				{
					KeysPressed = aInput.KeysPressed.Remove(SDL3.SDL.Keycode.Tab).Remove(SDL3.SDL.Keycode.Return),
				};
			}
		}

		if (
			aState.File.Dialog == mVoxelEditorFiles.tDialog.None
			&& aContext.State.Focus == new tUIId("dock-filter")
			&& !aInput.IsDown(SDL3.SDL.Keycode.LShift)
			&& !aInput.IsDown(SDL3.SDL.Keycode.RShift)
			&& (aInput.IsPressed(SDL3.SDL.Keycode.Tab) || aInput.IsPressed(SDL3.SDL.Keycode.Return))
		)
		{
			var Tag = mVoxelAssets.SuggestTags(mVoxelAssetDock.Items(aState), aState.Dock.Query).FirstOrDefault();
			
			if (Tag != null)
			{
				aState.Dock.Query = mVoxelAssets.CompleteTag(aState.Dock.Query, Tag);
				aState.Dock.Scroll = 0;
				
				aInput = aInput with
				{
					KeysPressed = aInput.KeysPressed.Remove(SDL3.SDL.Keycode.Tab).Remove(SDL3.SDL.Keycode.Return),
				};
			}
		}

		Timings.Add(UiPrepare, Start);

		DrawPanel(
			aInput,
			aContext,
			Timings,
			new(255, 255, 255),
			aRoot =>
			aRoot.With<mUIText.tStyle>(
				a => a with { Height = aContext.Font?.Height / aContext.Scale ?? 8 },
				aRoot => aRoot.With<mUIButton.tStyle>(
					S => S with
					{
						BackgroundStyle = S.BackgroundStyle with { Color = new(32, 40, 49), HoverColor = new(46, 63, 78), ActiveColor = new(28, 119, 176) },
						BorderStyle = S.BorderStyle with { Color = new(48, 60, 72), HoverColor = new(86, 126, 153), FocusColor = new(70, 173, 231) },
					},
					aRoot =>
					{
						mVoxelDocuments.DrawTabs(aRoot, aState, aContext);
						
						if (aState.WorkspaceTab != mVoxelWorkspace.tTab.Document)
						{
							mVoxelWorkspace.Draw(aRoot, aState, aContext, aInput);
							mVoxelChrome.DrawStatus(aRoot, aState);
							mVoxelCursor.Draw(aRoot, aState, aContext);
							return;
						}

						var Root = aRoot.RequireOpenPanel();
						aState.Layout.Size = mV2.V2((tInt32)Root.Draw.Size.X, (tInt32)Root.Draw.Size.Y);
				
						mVoxelPanels.Draw(aRoot, aState, aContext);
						mVoxelSidebar.Draw(aRoot, aState);
						var ViewportSize = mVoxelEditorLayout.Viewport(aState);
						aState.ViewportSize = ViewportSize;

						mVoxelAnimationEditor.Draw(aRoot, aState);
						mVoxelQuadView.Layout(aState, ViewportSize);

						using (Timings.Measure(EditorInput))
						{
							ProcessInput(aState, aContext, ViewportSize, aRoot.RequireOpenPanel().State.Focus);
						}

						mVoxelShortcuts.ApplyFocus(aRoot, aState);
						mVoxelEditorFiles.DrawDialog(aRoot, aState, aContext, aInput);
						mVoxelQuadView.Layout(aState, ViewportSize);
						mVoxelQuadView.Render(aState, aContext, ViewportSize);
						mVoxelAssetDock.Ghost(aRoot, aState, aContext);
				
						var Size = (
							X: aState.Editor.Canvas.Size.X * aState.DisplayZoom,
							Y: aState.Editor.Canvas.Size.Y * aState.DisplayZoom
						);
				
						var Pos = (X: (ViewportSize.X - Size.X) / 2, Y: (ViewportSize.Y - Size.Y) / 2);

						if (mVoxelQuadView.Enabled(aState)) { mVoxelQuadView.Draw(aRoot, aState, ViewportSize); }
						else aRoot.Set(
							mUI.AddElementDraw(
								aRoot.RequireOpenPanel(),
								new(
									(mVoxelEditorLayout.Left(aState), cTabHeight),
									(ViewportSize.X, ViewportSize.Y),
									new("viewport"),
									[new mUICommands.tDrawTexture(Pos, (Size.X, Size.Y), aState.FilteredViews[4].Visible(aState.Texture), FlipVertical: true), ..mVoxelSelection.Overlay(aState, aState.Editor.RenderEnv.Camera, aState.Editor.Canvas.Size, aState.DisplayZoom, ViewportSize, aState.Editor.ViewCenter), ..mVoxelMeshGizmo.Overlay(aState, aState.Editor.RenderEnv.Camera, aState.Editor.Canvas.Size, aState.DisplayZoom, ViewportSize, aState.Editor.ViewCenter, 3), ..mVoxelShapeGizmo.Overlay(aState, aState.Editor.RenderEnv.Camera, aState.Editor.Canvas.Size, aState.DisplayZoom, ViewportSize, aState.Editor.ViewCenter, 3), ..mVoxelMissingAssets.Overlay(aState)]
								)
							)
						);

						var Final = aRoot.RequireOpenPanel();
						var Items = Final.Draw.Items;
				
						aRoot.Set(
							Final with
							{
								Draw = Final.Draw with { Items = Items.RemoveAt(Items.Length - 1).Insert(0, Items[^1]) },
							}
						);
				
						mVoxelTools.Draw(aRoot, aState);
						mVoxelChrome.DrawStatus(aRoot, aState);
						mVoxelCursor.Draw(aRoot, aState, aContext);
						mVoxelDocuments.Capture(aState);
					}
				)
			)
		);
		
		using (Timings.Measure(Settings)) { mVoxelSettings.Save(aState); }
		if (aCaptureReport) { mVoxelBugReports.AfterFrame(aState, aContext); }
	}

	private static void DrawPanel(mUIInput.tSnapshot aInput, mUIContext.tUIContext aContext, mVoxelFrameTimings aTimings, tUIColor aClear, Action<mRef.tRef<tUIPanel>> aDraw)
	{
		if (!SDL3.SDL.GetRenderDrawBlendMode(aContext.Renderer, out var Previous) || !SDL3.SDL.SetRenderDrawBlendMode(aContext.Renderer, SDL3.SDL.BlendMode.Blend)) { throw new InvalidOperationException(SDL3.SDL.GetError()); }
		
		var Start = Stopwatch.GetTimestamp();
		var Present = Start;

		try
		{
			mUI.CreatePanel(
				aInput,
				aContext,
				aClear,
				aPanel =>
				{
					aDraw(aPanel);
					aTimings.Add(UiPanel, Start);
					Present = Stopwatch.GetTimestamp();
				}
			);

			aTimings.Add(SdlDrawAndPresent, Present);
		}
		finally { SDL3.SDL.SetRenderDrawBlendMode(aContext.Renderer, Previous); }
	}

	internal static tBool Section(mRef.tRef<tUIPanel> aP, tText aId, tText aLabel, tBool aOpen)
	{
		if (
			aP.AddButton(
				new("panel-" + aId),
				(aOpen ? "v  " : ">  ") + aLabel,
				a =>
				a with
				{
					MinWidth = 276,
					BackgroundStyle = a.BackgroundStyle with { Color = new(34, 43, 53) },
				}
			)
		)
		{
			aOpen = !aOpen;
		}
		
		return aOpen;
	}
}