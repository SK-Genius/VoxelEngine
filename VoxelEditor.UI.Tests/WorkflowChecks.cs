using System;
using System.IO;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mVoxelEditorWin;

internal static class WorkflowChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext)
	{
		var Checks = 0;
		SDL.GetCurrentRenderOutputSize(aContext.Renderer, out _, out var OutputHeight);
		var Height = OutputHeight / aContext.Scale;
		var Folder = Path.Combine(Path.GetTempPath(), "VoxelWorkflow-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);

		try
		{
			var Data = mVoxelSprite.Create(4);
			Data[1, 1, 1] = mVoxelRenderer.RGB(4, 2, 1);

			for (var I = 0; I < 64; I++)
			{
				mVoxelSprite.Save(Path.Combine(Folder, $"a{I:D2}_Item.van"), Data);
				
				mVoxelEnvironment.Save(
					Path.Combine(Folder, $"Scene_{I:D2}.venv"),
					new() { Assets = ["a00"], Instances = [new() { AssetIndex = 0 }] }
				);
			}

			Check(
				Path.GetFileName(mVoxelEditorFiles.FindAssetsDirectory()) == "Assets",
				"The default library root is not Assets."
			);

			foreach (var Native in new[] { false, true })
			{
				using var State = new tWindowState
				{
					Editor = mVoxelEditor.Create(V2(720, 640), 1),
					UIRenderer = aContext.Renderer,
					ShowAssets = false,
				};
				
				State.File.AssetsDirectory = Folder;
				State.Editor.MousePos = V2(-1);
				SetIsometricView(State);
				
				if (Native)
				{
					ToggleRenderer(State);
				}
				
				void Draw(mUIInput.tSnapshot? Input = null) => mVoxelEditorUI.Draw(State, aContext, Input ?? mUIInput.tSnapshot.Empty);
				
				void Invoke(tText aId)
				{
					if (EditorTestCommands.TryInvoke(State, aContext, aId, () => Draw())) { return; }
					aContext.QueueUIAutomationRequest(new(new(aId), mUIAutomationShared.tAction.Invoke, null));
					Draw();
					Draw();
				}
				
				void Set(tText aId, tText aValue)
				{
					aContext.QueueUIAutomationRequest(new(new(aId), mUIAutomationShared.tAction.SetValue, aValue));
					Draw();
				}
				
				mUIMath.tUIRect Rect(tText aId) => aContext.State.ElementRectsPrev[new(aId)];

				void Wheel(tText aId, tReal32 aAmount)
				{
					var R = Rect(aId);
					var E = new SDL.Event { Type = (tNat32)SDL.EventType.MouseWheel };
					
					SDL.RenderCoordinatesToWindow(
						aContext.Renderer,
						R.Pos.X + R.Size.X / 2,
						R.Pos.Y + R.Size.Y / 2,
						out E.Wheel.MouseX,
						out E.Wheel.MouseY
					);
					
					E.Wheel.Y = aAmount;
					State.Events.Enqueue(E);
					Draw();
					Draw();
				}

				void DoubleClick(tText aId)
				{
					var R = Rect(aId);

					foreach (var Down in new[] { true, false })
					{
						var E = new SDL.Event
						{
							Type = (tNat32)(Down ? SDL.EventType.MouseButtonDown : SDL.EventType.MouseButtonUp),
						};
						
						SDL.RenderCoordinatesToWindow(
							aContext.Renderer,
							R.Pos.X + R.Size.X / 2,
							R.Pos.Y + R.Size.Y / 2,
							out E.Button.X,
							out E.Button.Y
						);
						
						E.Button.Button = 1;
						E.Button.Clicks = 2;
						State.Events.Enqueue(E);
					}

					Draw();
					Draw();
				}

				Draw();
				Check(State.Editor.TargetBlock.GetLength(0) == 32, "The initial model is not 32 voxels.");
				var Preview = Rect("sprite-preview");
				
				Check(
					Preview.Size.X == 280 && Preview.Size.Y == 280,
					"The model preview does not fill a square dock area."
				);
				
				Wheel("sidebar-general", -30);
				
				Check(
					State.SidebarScroll > 0 && Rect("sprite-preview") == Preview,
					"The pinned model preview moved while scrolling tools."
				);
				
				Invoke("file-new");
				Check(State.File.NewEdge == "32", "New models do not default to 32.");
				Invoke("file-create");
				Check(State.Editor.TargetBlock.GetLength(0) == 32, "Creating the default model did not use 32.");
				Invoke("file-open");
				var Grid = Rect("file-grid");
				
				Check(
					Rect("file-open-confirm").Pos.Y < Height && Grid.Pos.Y + Grid.Size.Y <= Rect("file-name").Pos.Y,
					"The browser grid covers its footer."
				);
				
				var Visible = aContext
				.State.ElementRectsPrev.Where(
					a =>
					a.Key.Value.StartsWith("preview-")
					&& a.Value.Pos.Y < Grid.Pos.Y + Grid.Size.Y
					&& a.Value.Pos.Y + a.Value.Size.Y > Grid.Pos.Y
				)
				.ToArray();
				
				Check(
					Visible.Length > 0 && Visible.Length < 64 && Visible.All(a => a.Value.Size.X == a.Value.Size.Y),
					"The browser is not a virtual square grid."
				);
				
				Check(
					State.Thumbnails.CachedPaths.Length == Visible.Length
					&& !State.Thumbnails.CachedPaths.Any(a => a.Contains("a63_")),
					"The browser loaded offscreen item previews."
				);
				
				Wheel("file-grid", -1000);
				
				Check(
					State.File.Scroll == State.File.ScrollMax
					&& aContext.State.ElementRectsPrev.ContainsKey(new("preview-a63_Item.van"))
					&& !aContext.State.ElementRectsPrev.ContainsKey(new("preview-a00_Item.van")),
					"Continuous item scrolling did not reach the final row."
				);
				
				Set("file-filter", "a00");
				Check(State.File.Scroll == 0, "Filtering did not reset browser scrolling.");
				DoubleClick("preview-a00_Item.van");
				
				Check(
					State.File.Dialog == mVoxelEditorFiles.tDialog.None && State.Editor.TargetBlock.GetLength(0) == 4,
					"Double-clicking an item did not load it."
				);
				
				Invoke("file-open-scene");
				
				Check(
					!State.Thumbnails.CachedPaths.Any(a => a.EndsWith("Scene_63.venv")),
					"The scene browser loaded an offscreen preview."
				);
				
				Wheel("file-grid", -1000);
				
				Check(
					State.File.Scroll == State.File.ScrollMax
					&& aContext.State.ElementRectsPrev.ContainsKey(new("preview-Scene_63.venv")),
					"Continuous scene scrolling did not reach the final row."
				);
				
				Set("file-filter", "Scene_00");
				DoubleClick("preview-Scene_00.venv");
				
				Check(
					State.Scene != null && State.Scene.Metrics.Meter == 32,
					"Double-click did not load the scene with the default grid."
				);
				
				State.ShowAssets = true;
				mVoxelSceneEditor.Select(State, 0);
				Invoke("panel-Assets");
				State.Scene!.LastScan = -1000;
				Draw();
				Check(!State.Dock.Inspector, "Refreshing linked assets closed the item library.");
				var DockGrid = Rect("dock-grid");
				
				Check(
					!aContext.State.ElementRectsPrev.ContainsKey(new("dock-next"))
					&& !aContext.State.ElementRectsPrev.ContainsKey(new("file-page-next")),
					"Pagination remains in a selection panel."
				);
				
				Check(DockGrid.Pos.Y + DockGrid.Size.Y <= Height, "The dock grid extends below the window.");
				mVoxelAssetDock.Choose(State, "a00");
				Draw();
				Preview = Rect("scene-asset-preview");
				
				Check(
					Preview.Size.X == cAssetDockWidth - 24
					&& Preview.Size.Y > 0 && Preview.Size.Y <= Preview.Size.X
					&& Preview.Pos.X >= cSidebarWidth + State.ViewportSize.X,
					"The scene item preview must remain full-width with height adapted to the available space."
				);
				
				Wheel("dock-grid", -1000);
				
				Check(
					State.Dock.Scroll == State.Dock.ScrollMax
					&& Rect("scene-asset-preview") == Preview
					&& aContext.State.ElementRectsPrev.ContainsKey(new("dock-image-a63")),
					"Dock scrolling lost the pinned preview or final row."
				);
				
				Invoke("panel-Properties");
				
				Check(
					Rect("selected-object").Pos.X > cSidebarWidth && Rect("scene-x").Pos.X > cSidebarWidth,
					"Item controls remain in the left dock."
				);
				
				Wheel("selected-object", -10);
				
				Check(
					Rect("scene-asset-preview") == Preview && !State.History.CanUndo,
					"Scrolling item properties moved the preview or edited the scene."
				);
				
				var HiddenPreview = State.Thumbnails.PeekFile(Path.Combine(Folder, "a00_Item.van"));
				var HiddenGeneration = HiddenPreview.Generation;
				State.Thumbnails.Invalidate(Path.Combine(Folder, "a00_Item.van"));
				Invoke("file-open-scene");
				
				Check(
					HiddenPreview.Generation == HiddenGeneration && HiddenPreview.Dirty,
					"A covered item preview was loaded behind the scene browser."
				);
				
				Invoke("file-cancel");
				DoubleClick("scene-asset-preview");
				
				Check(
					State.Scene == null && State.Editor.TargetBlock.GetLength(0) == 4,
					"Double-clicking the pinned item preview did not load it."
				);
				
				Invoke("file-new");
				Invoke("file-new-scene");
				Check(State.File.Dialog == mVoxelEditorFiles.tDialog.New, "Selecting the scene type skipped confirmation.");
				Draw(mUIInput.tSnapshot.Empty with { KeysPressed = [SDL.Keycode.KpEnter] });
				Check(State.Scene?.Metrics == mVoxelMetrics.Default, "A new scene does not use the 32/8 default grid.");

				foreach (var Scene in new[] { true, false })
				{
					if (!Scene)
					{
						mVoxelDocuments.Add(State, Data, null);
					}
					
					State.Scene?.NeedsFit = false;

					foreach (var Mode in new[] { mVoxelZoom.tZoomMode.Pixel, mVoxelZoom.tZoomMode.Voxel })
					{
						State.Editor.ZoomMode = Mode;

						foreach (var Step in new[] { -99, 4, 1, 2, 3, 99, -5, -99 })
						{
							Update(State, new mEvents.tMouseScroll(Step));
							Draw();
							
							Check(
								Mode == mVoxelZoom.tZoomMode.Pixel
								? State.Editor.RenderEnv.PatternScale == 1
								: State.ViewZoom <= 1 && (State.Editor.RenderEnv.PatternScale == 1 || Math.Abs(State.ViewZoom - 1) < .00001f),
								"Pixel and voxel scaling were mixed."
							);
						}

						Update(State, new mEvents.tMouseScroll(99));
						Draw();
						var Patterns = State.Editor.RenderEnv.NormalPatterns;
						Draw();
						
						Check(
							ReferenceEquals(Patterns, State.Editor.RenderEnv.NormalPatterns),
							"A steady zoom reloaded projection patterns and discarded sprite caches."
						);
					}
				}

				Check(
					!Native
					|| State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer
					&& State.Thumbnails.BufferCopyBytes == 0
					&& State.Thumbnails.Statistics!.ValidationReadBytes == 0,
					"UI changes fell back from GPU or copied/read back preview buffers: "
					+ State.RendererError
					+ ", renderer="
					+ State.Editor.RenderEnv.Renderer?.Name
					+ ", copies="
					+ State.Thumbnails.BufferCopyBytes
					+ ", reads="
					+ State.Thumbnails.Statistics?.ValidationReadBytes
				);
			}
		}
		finally
		{
			Directory.Delete(Folder, true);
		}

		return Checks;
		
		void Check(tBool aValue, tText aMessage)
		{
			if (!aValue)
			{
				throw new Exception(aMessage);
			}
			
			Checks++;
		}
	}
}