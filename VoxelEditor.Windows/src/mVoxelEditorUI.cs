using System;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using static mVoxelEditor;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class mVoxelEditorUI
{
	internal static void Draw(tWindowState aState, mUIContext.tUIContext aContext, mUIInput.tSnapshot aInput)
	{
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

		DrawPanel(
			aInput,
			aContext,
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
						var Root = aRoot.RequireOpenPanel();
				
						var ViewportSize = mV2.V2(
							Math.Max(
								1,
								(tInt32)Root.Draw.Size.X - cSidebarWidth - (mVoxelAssetDock.Visible(aState) ? cAssetDockWidth : 0)
							),
							Math.Max(1, (tInt32)Root.Draw.Size.Y - cTabHeight - mVoxelTools.Height(aState) - mVoxelChrome.StatusHeight)
						);
				
						aState.ViewportSize = ViewportSize;
				
						if (aState.WorkspaceTab != mVoxelWorkspace.tTab.Document)
						{
							mVoxelWorkspace.Draw(aRoot, aState, aContext, aInput);
							mVoxelChrome.DrawStatus(aRoot, aState);
							mVoxelCursor.Draw(aRoot, aState, aContext);
							return;
						}
				
						mVoxelSidebar.Draw(aRoot, aState, aContext, aInput);

						mVoxelAssetDock.Draw(aRoot, aState, aContext);
						mVoxelTools.Draw(aRoot, aState);
						mVoxelQuadView.Layout(aState, ViewportSize);

						ProcessInput(aState, aContext, ViewportSize, aRoot.RequireOpenPanel().State.Focus);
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
									(cSidebarWidth, cTabHeight),
									(ViewportSize.X, ViewportSize.Y),
									new("viewport"),
									[new mUICommands.tDrawTexture(Pos, (Size.X, Size.Y), aState.Texture, FlipVertical: true), ..mVoxelSelection.Overlay(aState, aState.Editor.RenderEnv.Camera, aState.Editor.Canvas.Size, aState.DisplayZoom, ViewportSize, aState.Editor.ViewCenter), ..mVoxelMissingAssets.Overlay(aState)]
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
				
						mVoxelChrome.DrawStatus(aRoot, aState);
						mVoxelCursor.Draw(aRoot, aState, aContext);
						mVoxelDocuments.Capture(aState);
					}
				)
			)
		);
		
		mVoxelSettings.Save(aState);
		mVoxelBugReports.AfterFrame(aState, aContext);
	}

	private static void DrawPanel(mUIInput.tSnapshot aInput, mUIContext.tUIContext aContext, tUIColor aClear, Action<mRef.tRef<tUIPanel>> aDraw)
	{
		if (!SDL3.SDL.GetRenderDrawBlendMode(aContext.Renderer, out var Previous) || !SDL3.SDL.SetRenderDrawBlendMode(aContext.Renderer, SDL3.SDL.BlendMode.Blend)) { throw new InvalidOperationException(SDL3.SDL.GetError()); }
		
		try { mUI.CreatePanel(aInput, aContext, aClear, aDraw); }
		finally { SDL3.SDL.SetRenderDrawBlendMode(aContext.Renderer, Previous); }
	}

	internal static void DrawSidebar(mRef.tRef<tUIPanel> aP, tWindowState aState, mUIContext.tUIContext aContext)
	{
		aP.AddText(mVoxelDocuments.TypeLabel(aState), aS => aS with { Color = new(160, 190, 211) });
		mVoxelEditorFiles.DrawToolbar(aP, aState, aContext);
		if (mVoxelEditorCommands.IsVoxelItem(aState)) { mVoxelLayers.Draw(aP, aState); }
		if (mVoxelEditorCommands.IsVoxelItem(aState)) { mVoxelSelectionUI.Draw(aP, aState); }
		if (aState.BugReports.LastSaved.Length > 0) { aP.AddText("Bug report saved (.Tasks)"); }

		if (aState.Scene != null)
		{
			mVoxelSceneEditor.DrawSidebar(aP, aState);
		}
		else if (mVoxelEditorCommands.IsVoxelItem(aState))
		{
			mVoxelColorUI.Draw(aP, aState);
			
			aP.AddText("EDIT VOXEL ITEM");
			
			aP.AddListH(
				S => S with { MinSpacing = 6 },
				Row =>
				{
					var Mode = CustomColors(aState.Editor.TargetBlock).SmoothMode;
					if (mVoxelChrome.Button(Row, aState, "model-smoothing", mVoxelIcons.tIcon.Smoothing, "Change smoothing mode", "Off / 3xShrink / 2xShrink / 3xStay / 2xExpand / 3xExpand | Saved with this voxel item", Mode != tSmoothingMode.Off, aCaption: "Smooth: " + SmoothingName(Mode))) { mVoxelEditorCommands.ToggleSmoothing(aState); }
					if (mVoxelChrome.Button(Row, aState, "model-scale3-smooth", mVoxelIcons.tIcon.Scale3, "Smooth 3x Shrink", "Increase voxel resolution by 3 using Smooth 3x Shrink", aEnabled: mVoxelEditorCommands.CanScale3Smooth(aState), aCaption: "3x")) { mVoxelEditorCommands.Scale3Smooth(aState); }
				}
			);
			
			var CanScale = mVoxelEditorCommands.CanScale3Smooth(aState);

			var Edge = aState.Editor.TargetBlock.GetLength(0);
			
			aP.AddText(
				CanScale
				? $"{Edge} -> {Edge * 3} voxels per edge"
				: $"Max. source edge: {mVoxelSprite.cMaxEdge / 3} voxels"
			);
		}

		

		aState.ShowLighting = Section(aP, "lighting", "Lighting", aState.ShowLighting);

		if (aState.ShowLighting)
		{
			aP.AddText("Direction");

			aP.AddListH(
				aS => aS with { MinSpacing = 4 },
				aRow =>
				{
					if (mVoxelChrome.Button(aRow, aState, "light-left", mVoxelIcons.tIcon.Left, "Rotate light left", "Rotate light left | Middle-drag: rotate light"))
					{
						aState.LightDirection -= 1f / 37;
						SetLight(aState);
					}
					
					if (mVoxelChrome.Button(aRow, aState, "light-right", mVoxelIcons.tIcon.Right, "Rotate light right", "Rotate light right | Middle-drag: rotate light"))
					{
						aState.LightDirection += 1f / 37;
						SetLight(aState);
					}
					
					if (mVoxelChrome.Button(aRow, aState, "light-up", mVoxelIcons.tIcon.Up, "Raise light", "Raise light"))
					{
						aState.LightHeight = Math.Clamp(aState.LightHeight + 1f / 18, -1, 1);
						SetLight(aState);
					}
					
					if (mVoxelChrome.Button(aRow, aState, "light-down", mVoxelIcons.tIcon.Down, "Lower light", "Lower light"))
					{
						aState.LightHeight = Math.Clamp(aState.LightHeight - 1f / 18, -1, 1);
						SetLight(aState);
					}
				}
			);
		}

		aState.ShowDebug = Section(aP, "debug", "Diagnostics", aState.ShowDebug);

		if (aState.ShowDebug)
		{
			mVoxelBugReports.DrawTools(aP, aState);
			var Renderer = aState.Editor.RenderEnv.Renderer?.Name ?? "Software";
			
			for (var Start = 0; Start < Renderer.Length; Start += 34)
			{
				aP.AddText(Renderer.Substring(Start, Math.Min(34, Renderer.Length - Start)));
			}
			
			aP.AddText($"Render: {aState.RenderMilliseconds:F1} ms");

			var Modes = new[]
			{
				(tDebugRenderMode.None, "F1 Image"),
				(tDebugRenderMode.Deep, "F2 Depth"),
				(tDebugRenderMode.Normal, "F3 Normals"),
				(tDebugRenderMode.Pos, "F4 Position"),
				(tDebugRenderMode.PosBits, "F5 PosBits"),
				(tDebugRenderMode.Pattern, "F6 Pattern"),
				(tDebugRenderMode.Lightmap, "F8 Lightmap"),
			};

			for (var Row = 0; Row < (Modes.Length + 1) / 2; Row += 1)
			{
				var RowIndex = Row;

				aP.AddListH(
					aS => aS with { MinSpacing = 4 },
					aRow =>
					{
						for (var Column = 0; Column < 2; Column += 1)
						{
							if (RowIndex * 2 + Column >= Modes.Length)
							{
								break;
							}
							
							var (Mode, Label) = Modes[RowIndex * 2 + Column];

							if (
								aRow.AddButton(
									new($"debug-{Mode}"),
									Label,
									aS =>
									aS with
									{
										MinWidth = 136,
										BackgroundStyle = aS.BackgroundStyle with
										{
											Color =
											aState.Editor.DebugRenderMode == Mode
											? new(30, 131, 188)
											: new(35, 50, 63),
										},
									}
								)
							)
							{
								aState.Editor.DebugRenderMode = Mode;
							}
						}
					}
				);
			}

			var Mouse = aState.Editor.MousePos;
			aP.AddText($"Pixel: {Mouse.X}, {Mouse.Y}");

			if (aState.Scene == null && Mouse.IsInRange(mV2.V2(), aState.Editor.Canvas.Size - mV2.V2(1)))
			{
				var Pos = aState.Editor.Pick(Mouse);
				aP.AddText($"Voxel: {Pos.X}, {Pos.Y}, {Pos.Z}");
				var Pixel = aState.Editor.RenderEnv.GetPixel(aState.Editor.Canvas, Mouse);
				aP.AddText($"Depth: {Pixel.Depth}");
				aP.AddText($"Color value: {Pixel.Color.Value}");
			}

			for (var Start = 0; Start < aState.RendererError.Length; Start += 34)
			{
				aP.AddText(
					aState.RendererError.Substring(Start, Math.Min(34, aState.RendererError.Length - Start)),
					aS => aS with { Color = new(255, 128, 128) }
				);
			}
		}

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