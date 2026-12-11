using System;
using System.IO;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class UiPolishChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext, tText? aScreenshots)
	{
		var Checks = 0;
		var Folder = Path.Combine(Path.GetTempPath(), "VoxelUiPolish-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);
		
		try
		{
			var Source = mVoxelSprite.Create(32);
			
			for (var X = 3; X < 24; X++) for (var Y = 5; Y < 22; Y++) for (var Z = 2; Z < 16; Z++)
			{
				if (Z < 5 || X < 7 || X > 19 && Y > 17) { Source[X, Y, Z] = Z < 5 ? RGB(3, 2, 1) : RGB(1, 2, 4); }
			}
			
			var Item = Path.Combine(Folder, "item_Armchair.van");
			mVoxelSprite.Save(Item, Source);
			var Group = new mVoxelEnvironment.tEnvironment { Assets = ["item"], Instances = [new()] };
			mVoxelEnvironment.Save(Path.Combine(Folder, "group_Seating.vgrp"), Group);
			
			foreach (var Native in new[] { false, true })
			{
				Console.WriteLine("Compact UI and status: " + (Native ? "GPU" : "Software"));
				using var State = new tWindowState { Editor = mVoxelEditor.Create(V2(720, 640), 1), UIRenderer = aContext.Renderer, ShowAssets = false };
				State.File.AssetsDirectory = State.Settings.Folder = State.Settings.FolderText = Folder;
				mVoxelDocuments.Add(State, Source, Item);
				if (Native) { ToggleRenderer(State); Check(State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer, State.RendererError); }
				void Draw(mUIInput.tSnapshot? Input = null) => mVoxelEditorUI.Draw(State, aContext, Input ?? mUIInput.tSnapshot.Empty);
				mUIMath.tUIRect Rect(tText Id) => aContext.State.ElementRectsPrev[new(Id)];
				
				void Hover(tText Id)
				{
					var R = Rect(Id);
					Draw(mUIInput.tSnapshot.Empty with { Mouse = (R.Pos.X + R.Size.X / 2, R.Pos.Y + R.Size.Y / 2) });
				}
				
				void Click(tText Id)
				{
					var R = Rect(Id);
					var P = (R.Pos.X + R.Size.X / 2, R.Pos.Y + R.Size.Y / 2);
					Draw(mUIInput.tSnapshot.Empty with { Mouse = P, MouseLeftPressed = true, MouseLeftDown = true });
					Draw(mUIInput.tSnapshot.Empty with { Mouse = P, MouseLeftReleased = true });
					Draw();
				}
				
				void Resize(tInt32 Width, tInt32 Height)
				{
					SDL.SetWindowSize(aContext.Window, (tInt32)(Width * aContext.Scale), (tInt32)(Height * aContext.Scale));
					Draw();
					Draw();
				}
				
				void Layout()
				{
					var Status = Rect("editor-status");
					var Viewport = Rect("viewport");
					Check(Status.Pos.X == 0 && Status.Size.Y == mVoxelChrome.StatusHeight && Status.Size.X >= 799, "The status bar is not docked across the bottom.");
					Check(Viewport.Pos.Y + Viewport.Size.Y <= Status.Pos.Y, "The status bar overlaps the canvas.");
					
					if (State.Scene == null)
					{
						var Tools = Rect("tool-shortcuts");
						Check(Tools.Pos.Y >= Status.Pos.Y && Tools.Pos.Y + Tools.Size.Y <= Status.Pos.Y + Status.Size.Y && Viewport.Pos.Y + Viewport.Size.Y <= Tools.Pos.Y, "Toolbars, viewport and status bar overlap.");
						
						foreach (var Id in new[] { "edit-mode-Build", "voxel-selection", "tool-slot-9", "mouse-tool-Pan", "mouse-tool-Orbit", "mouse-tool-Zoom", "mouse-tool-Light", "mouse-fit" })
						{
							var R = Rect(Id);
							Check(R.Size.X >= 28 && R.Size.Y >= 28 && R.Pos.X + R.Size.X <= Status.Size.X && (Id.StartsWith("tool-slot-") ? R.Pos.Y >= Status.Pos.Y : R.Pos.X + R.Size.X <= Viewport.Pos.X && R.Pos.Y + R.Size.Y <= Status.Pos.Y), "An icon target is too small or clipped: " + Id);
						}

						if (mVoxelSurfacePaint.Active(State))
						{
							foreach (var Id in new[] { "paint-surface", "paint-shape", "paint-round", "paint-square", "paint-brush-size" })
							{
								var R = Rect(Id);
								Check(R.Pos.X >= Tools.Pos.X && R.Pos.X + R.Size.X <= Tools.Pos.X + Tools.Size.X && (Id.StartsWith("tool-slot-") ? R.Pos.Y >= Status.Pos.Y : R.Pos.X + R.Size.X <= Viewport.Pos.X && R.Pos.Y + R.Size.Y <= Status.Pos.Y), "A surface brush control is clipped: " + Id);
							}
						}
					}
				}
				
				Resize(1280, 800);
				Layout();
				var Revision = State.Editor.Revision;
				Check(aContext.UIAutomation.Nodes.Any(N => N.Id == new tUIId("file-save") && N.Text == "Save"), "The save icon lost its accessible name.");
				Check(aContext.UIAutomation.Nodes.Any(N => N.Id == new tUIId("edit-undo") && !N.Enabled), "Unavailable undo is not marked disabled.");
				Hover("file-save");
				Check(State.Chrome.Message == "Save | Ctrl+S" && State.Editor.Revision == Revision, "Hovering Save does not explain it in the status bar or changes the document.");
				Click("edit-mode-Paint");
				Check(State.Editor.EditMode == mVoxelEditor.tEditMode.Paint && State.Editor.Revision == Revision && !State.History.CanUndo, "An icon click failed to select Paint or polluted document history.");
				Layout();
				Check(aContext.UIAutomation.Nodes.Any(N => N.Id == new tUIId("edit-mode-Paint") && N.Selected), "The selected tool is not exposed as selected.");
				Click("edit-undo");
				Check(State.Editor.Revision == Revision && !State.History.CanUndo, "A disabled undo icon changes the document.");
				Hover("edit-mode-Paint");
				Check(State.Chrome.Message.StartsWith("Paint |"), "The paint icon has no status explanation.");
				Capture("compact-voxel-" + (Native ? "gpu" : "cpu"));
				Resize(800, 700);
				Layout();
				Click("mouse-tool-Zoom");
				Check(State.MouseTools.Mode == mVoxelMouseTools.tMode.Zoom, "The status bar blocks the zoom button in a small window.");
				Click("edit-mode-Paint");
				Click("paint-square");
				Check(mVoxelSurfacePaint.Active(State) && !State.MouseTools.RoundPaint, "The square brush is unreachable in a small window.");
				Click("voxel-layers");
				Layout();
				Check(State.QuadView.Layers.Enabled && Rect("layer-shape-Ellipse").Pos.Y < Rect("editor-status").Pos.Y, "Plane tools disappeared in a small window.");
				Hover("layer-shape-Ellipse");
				Check(State.Chrome.Message.Contains("O: ellipse"), "A shape icon does not expose its name and shortcut in the status bar.");
				Capture("compact-planes-" + (Native ? "gpu" : "cpu"));
				Click("paint-surface");
				Check(mVoxelSurfacePaint.Active(State) && State.Settings.QuadView && !State.History.CanUndo, "Surface paint is unreachable from Edit planes.");
				Layout();
				Resize(1280, 800);
				mVoxelDocuments.Add(State, mVoxelSprite.Create(1), Path.Combine(Folder, "Scene.venv"), new() { Data = new() { Assets = ["group"], Instances = [new()] } });
				mVoxelSceneEditor.Select(State, 0);
				Draw();
				Draw();
				Layout();
				Hover("scene-yaw-right");
				Check(State.Chrome.Message.Contains("Ctrl+Shift+Right"), "Fine rotation is not explained in the status bar.");
				var Step = 90f / State.Editor.RenderEnv.Matrixes.GetLength(0);
				Click("scene-yaw-right");
				Check(State.Scene!.Data.Instances[0].Yaw == Step && Step < 90 && State.History.CanUndo, "The compact rotation control failed to rotate a group scene instance.");
				Click("edit-undo");
				Check(State.Scene.Data.Instances[0].Yaw == 0, "The undo icon failed to revert the fine rotation.");
				Check(aContext.UIAutomation.Nodes.Any(N => N.Id == new tUIId("scene-x") && N.Role == mUIAutomationShared.tRole.TextBox), "Position fields lost their text labels or input roles.");
				aContext.QueueUIAutomationRequest(new(new("scene-x"), mUIAutomationShared.tAction.Focus, null));
				Draw();
				var Count = State.Scene.Data.Instances.Count;
				Draw(mUIInput.tSnapshot.Empty with { Mouse = (-10, -10), KeysPressed = [SDL.Keycode.Delete] });
				Check(State.Scene.Data.Instances.Count == Count, "Delete in a text field deletes a scene object.");
				Capture("compact-scene-" + (Native ? "gpu" : "cpu"));
				Resize(800, 700);
				Layout();
				var Copy = Rect("scene-copy");
				var Inspector = Rect("selected-object");
				State.InspectorScroll = MathF.Max(0, State.InspectorScroll + Copy.Pos.Y + Copy.Size.Y / 2 - Inspector.Pos.Y - Inspector.Size.Y - 14);
				Draw();
				Draw();
				Hover("scene-copy");
				Check(!State.Chrome.Message.StartsWith("Copy selected objects"), "A clipped inspector button leaks its hover hint into the status bar.");
				var View = Rect("viewport");
				Draw(mUIInput.tSnapshot.Empty with { Mouse = (View.Pos.X + 10, View.Pos.Y + 10) });
				Check(State.Chrome.Message.StartsWith("Select objects |"), "Canvas hover retained an unrelated focused-button hint.");
				
				if (State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer Gpu)
				{
					Check(Gpu.Statistics.ValidationReadBytes == 0 && Gpu.Statistics.MetadataReadBytes == 0 && Gpu.BufferCopyBytes == 0, "The new editor chrome introduced a GPU readback or buffer copy.");
				}
				
				mVoxelWorkspace.Show(State, mVoxelWorkspace.tTab.Library);
				Draw();
				Draw();
				Check(State.Chrome.Message.StartsWith("Library |") && Rect("editor-status").Size.Y == mVoxelChrome.StatusHeight, "The library has no contextual status bar.");
				mVoxelWorkspace.Show(State, mVoxelWorkspace.tTab.Settings);
				Draw();
				Draw();
				Check(State.Chrome.Message.StartsWith("Settings |"), "Settings retained the previous document's hint.");

				void Capture(tText Name)
				{
					if (aScreenshots == null) { return; }
					Directory.CreateDirectory(aScreenshots);
					SDL.GetCurrentRenderOutputSize(aContext.Renderer, out var W, out var H);
					var Target = SDL.CreateTexture(aContext.Renderer, SDL.PixelFormat.ARGB8888, SDL.TextureAccess.Target, W, H);
					
					try
					{
						if (Target == IntPtr.Zero || !SDL.SetRenderTarget(aContext.Renderer, Target)) { throw new Exception(SDL.GetError()); }
						SDL.SetRenderScale(aContext.Renderer, aContext.Scale, aContext.Scale);
						Draw();
						var Surface = SDL.RenderReadPixels(aContext.Renderer, null);
						
						try { Check(Surface != IntPtr.Zero && SDL.SaveBMP(Surface, Path.Combine(aScreenshots, Name + ".bmp")), "UI screenshot failed."); }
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