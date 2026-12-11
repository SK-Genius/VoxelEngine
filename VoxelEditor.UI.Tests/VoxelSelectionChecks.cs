using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mV3;
using static mVoxelEditing;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class VoxelSelectionChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext, tText? aScreenshots)
	{
		var Checks = 0;
		var Expected = new Dictionary<tInt32, tInt32[]>();
		var Folder = Path.Combine(Path.GetTempPath(), "VoxelSelection-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);
		
		try
		{
			var Source = mVoxelSprite.Create(8);
			
			for (var Z = 2; Z <= 6; Z++)
			for (var Y = 2; Y <= 6; Y++)
			for (var X = 2; X <= 6; X++) { Source[X, Y, Z] = RGB((tNat8)(X % 3 + 1), 3, 2); }
			
			foreach (var Native in new[] { false, true })
			{
				Console.WriteLine("Voxel selection: " + (Native ? "GPU" : "Software"));
				var Item = Path.Combine(Folder, "select_Item.van");
				mVoxelSprite.Save(Item, Source);
				using var State = new tWindowState { ActiveDocument = -1, Editor = mVoxelEditor.Create(V2(720, 640), 1), UIRenderer = aContext.Renderer };
				State.File.AssetsDirectory = State.Settings.Folder = Folder;
				mVoxelDocuments.Add(State, CloneVoxels(Source), Item);
				State.Editor.Shadow.Mode = tShadowMode.Off;
				State.Editor.MousePos = V2(-1);
				if (Native) { ToggleRenderer(State); }
				void Draw() { mVoxelEditorUI.Draw(State, aContext, mUIInput.tSnapshot.Empty); NativeCapture.Read(State); }
				void Invoke(tText Id) { aContext.QueueUIAutomationRequest(new(new(Id), mUIAutomationShared.tAction.Invoke, null)); Draw(); Draw(); }
				
				void Key(SDL.Keycode Code, SDL.Keymod Mod = SDL.Keymod.None)
				{
					var E = new SDL.Event { Type = (tNat32)SDL.EventType.KeyDown };
					E.Key.Key = Code;
					E.Key.Mod = Mod;
					State.Events.Enqueue(E);
					Draw();
				}
				
				(tReal32 X, tReal32 Y) At(tV3 World)
				{
					var P = (World - State.Editor.ViewCenter) * State.Editor.RenderEnv.Camera.M;
					return CanvasInput.At(aContext, State, ProjectionToScreen(State.Editor.RenderEnv.Camera, State.Editor.Canvas.Size, P.XY()));
				}
				
				void Button(tBool Down, tV3 World)
				{
					var P = At(World);
					SDL.RenderCoordinatesToWindow(aContext.Renderer, P.X, P.Y, out var X, out var Y);
					var E = new SDL.Event { Type = (tNat32)(Down ? SDL.EventType.MouseButtonDown : SDL.EventType.MouseButtonUp) };
					E.Button.Button = 1;
					E.Button.Clicks = 1;
					E.Button.X = X;
					E.Button.Y = Y;
					State.ControlDown = true;
					State.Events.Enqueue(E);
					Draw();
				}
				
				void Motion(tV3 World)
				{
					var P = At(World);
					SDL.RenderCoordinatesToWindow(aContext.Renderer, P.X, P.Y, out var X, out var Y);
					var E = new SDL.Event { Type = (tNat32)SDL.EventType.MouseMotion };
					E.Motion.X = X;
					E.Motion.Y = Y;
					State.Events.Enqueue(E);
					Draw();
				}
				
				void Pane(tInt32 Index)
				{
					State.Mouse = null;
					State.Editor.MousePos = V2(-1);
					mVoxelQuadView.Activate(State, Index);
					Draw();
				}
				
				void Stroke(tInt32 Index, tV3 Start, tV3 End)
				{
					Pane(Index);
					Button(true, Start);
					Motion(End);
					Button(false, End);
					State.ControlDown = false;
					State.Mouse = null;
					State.Editor.MousePos = V2(-1);
					Draw();
				}
				
				tInt32 Count(tColor[,,] Grid) => Grid.Cast<tColor>().Count(C => !C.IsEmpty());
				Draw();
				Invoke("voxel-selection");
				Check(mVoxelSelection.IsSelecting(State) && mVoxelQuadView.Enabled(State), "The selection tool did not open the axis views.");
				Stroke(0, V3(-1, -1, 0), V3(1, 1, 0));
				var Model = mVoxelSelection.Model(State);
				Check(Model.SelectedCount == 45 && Count(Model.Original) == 80, $"A rectangular column selection must move 45 voxels; got selected={Model.SelectedCount}, original={Count(Model.Original)}.");
				Check(State.History.Index == 0 && State.Editor.Revision == State.File.SavedRevision && Source.Cast<tColor>().SequenceEqual(Model.Merge().Cast<tColor>()), "Selection alone changed geometry, dirty state or document history.");
				mVoxelSelection.Release(State);
				State.Selection.FrontOnly = true;
				Stroke(0, V3(-1, -1, 0), V3(1, 1, 0));
				Check(Model.SelectedCount == 9 && Model.Occupied(true).All(P => P.Z == 2), "Front-only selection did not select only the top surface.");
				mVoxelSelection.Release(State);
				Invoke("voxel-view-side-0");
				Stroke(0, V3(-1, -1, 0), V3(1, 1, 0));
				Check(Model.SelectedCount == 9 && Model.Occupied(true).All(P => P.Z == -2), "Flipping the view did not change front-only selection to the bottom surface.");
				mVoxelSelection.Release(State);
				Invoke("voxel-view-side-0");
				State.Selection.FrontOnly = false;
				State.Selection.Shape = tShape.Ellipse;
				Stroke(0, V3(-1, -1, 0), V3(1, 1, 0));
				Check(Model.SelectedCount == 25, "The circle mask did not select its five voxel columns.");
				mVoxelSelection.Release(State);
				State.Selection.Shape = tShape.Brush;
				State.Selection.Radius = "0.4";
				Stroke(0, V3(-1, 0, 0), V3(1, 0, 0));
				Check(Model.SelectedCount == 15, "The brush left gaps or selected outside its stroke radius.");
				mVoxelSelection.Release(State);
				State.Selection.Shape = tShape.Rectangle;
				Stroke(0, V3(-1, -1, 0), V3(1, 1, 0));
				
				for (var I = 0; I < 4; I++)
				{
					Pane(I);
					
					if (Native)
					{
						var Differences = Expected[I].Zip(State.Pixels).Count(P => P.First != P.Second);
						Check(Differences == 0, "Software/GPU selection composition differs in pane " + I + ": " + Differences);
					}
					else { Expected[I] = State.Pixels.ToArray(); }
				}
				
				if (Native && aScreenshots != null) { Screenshot(); }
				Pane(1);
				mVoxelEditorCommands.Tool(State, mVoxelEditor.tEditMode.Paint);
				State.Editor.SelectedColor = RGB(4, 0, 4);
				Button(true, V3(0, -1, 0));
				Button(false, V3(0, -1, 0));
				State.ControlDown = false;
				Check(mVoxelSelection.Model(State).Selected.Cast<tColor>().Count(C => C == RGB(4, 0, 4)) == 1 && mVoxelSelection.Model(State).Original.Cast<tColor>().All(C => C != RGB(4, 0, 4)), "Picking and painting through the faded original did not target the selected voxel.");
				Key(SDL.Keycode.Z, SDL.Keymod.Ctrl);
				Model = mVoxelSelection.Model(State);
				mVoxelSelection.Tool(State, mVoxelSelection.tTool.Select);
				State.Mouse = null;
				Draw();
				Key(SDL.Keycode.C, SDL.Keymod.Ctrl);
				Check(Model.SelectedCount == 45 && Count(Model.Original) == 125, "Ctrl+C failed to copy the selection back while retaining it.");
				mVoxelSelection.Execute(State, M => M.Translate(V3(1, 0, 0)));
				Draw();
				Check(Model.SelectedCount == 45 && Count(Model.Original) == 125, "Moving a stamped selection moved its original-grid copy too.");
				mVoxelSelection.Execute(State, M => M.Paint(M.Occupied(true).ToArray(), RGB(4, 0, 4)));
				Draw();
				Check(Model.Selected.Cast<tColor>().Count(C => C == RGB(4, 0, 4)) == 45 && Model.Original.Cast<tColor>().All(C => C != RGB(4, 0, 4)), "Selection edits leaked into the original grid.");
				Key(SDL.Keycode.C, SDL.Keymod.Ctrl);
				Check(Model.Original.Cast<tColor>().Count(C => C == RGB(4, 0, 4)) == 45 && Model.SelectedCount == 45, "A repeated stamp did not overwrite occupied destinations.");
				var OriginalAfterStamp = Model.Original.Cast<tColor>().ToArray();
				Key(SDL.Keycode.Delete);
				Check(!mVoxelSelection.HasSelection(State) && OriginalAfterStamp.SequenceEqual(Model.Original.Cast<tColor>()), "Delete returned the selection instead of discarding it.");
				Key(SDL.Keycode.Z, SDL.Keymod.Ctrl);
				Check(mVoxelSelection.Model(State).SelectedCount == 45, "Undo did not restore the separate selected grid.");
				Key(SDL.Keycode.A, SDL.Keymod.Ctrl | SDL.Keymod.Shift);
				var History = State.History.Index;
				Check(!mVoxelSelection.HasSelection(State), "Deselect-all left voxels in the selected grid.");
				mVoxelSelection.Tool(State, mVoxelSelection.tTool.Select);
				State.Selection.MultiPlane = true;
				State.Selection.Intersection = true;
				Draw();
				Stroke(0, V3(-1, -1, 0), V3(1, 1, 0));
				Check(!mVoxelSelection.HasSelection(State) && State.Selection.Masks.Count == 1, "A multi-plane draft modified the voxel grids before Apply.");
				Key(SDL.Keycode.Escape);
				Check(State.Selection.Masks.Count == 0 && !mVoxelSelection.HasSelection(State) && State.History.Index == History, "Escape did not discard only the pending plane masks.");
				Stroke(0, V3(-1, -1, 0), V3(1, 1, 0));
				Stroke(1, V3(0, 0, -2), V3(0, 0, 2));
				Key(SDL.Keycode.Return);
				Check(State.Selection.Masks.Count == 0 && mVoxelSelection.Model(State).SelectedCount == 15 && State.History.Index == History, "Enter did not apply the intersection of XY/XZ masks as a pure selection.");
				State.Selection.MultiPlane = false;
				mVoxelSelection.Tool(State, mVoxelSelection.tTool.Deselect);
				Draw();
				Stroke(0, V3(0, 0, 0), V3(0, 0, 0));
				Check(mVoxelSelection.Model(State).SelectedCount == 10, "Deselecting a voxel column failed to move its five voxels back.");
				mVoxelEditorFiles.Save(State, aContext);
				Draw();
				Check(mVoxelSprite.Load(Item).Cast<tColor>().SequenceEqual(mVoxelSelection.Model(State).Merge().Cast<tColor>()) && mVoxelSelection.Model(State).SelectedCount == 10, "Saving lost the selected voxels or cleared the selection.");
				var BeforeDrag = mVoxelSelection.Model(State).Capture();
				mVoxelSelection.Tool(State, mVoxelSelection.tTool.Move);
				Draw();
				Pane(0);
				Button(true, V3());
				Motion(V3(1, 0, 0));
				Check(State.Selection.Stroke != null && BeforeDrag.Selected.ToArray().Cast<tColor>().SequenceEqual(mVoxelSelection.Model(State).Selected.Cast<tColor>()), "A transform preview changed the voxel source before confirmation.");
				Key(SDL.Keycode.Escape);
				Check(State.Selection.Stroke == null && BeforeDrag.Selected.ToArray().Cast<tColor>().SequenceEqual(mVoxelSelection.Model(State).Selected.Cast<tColor>()), "Escape failed to discard a transform preview.");
				var BeforeMove = mVoxelSelection.Model(State).Occupied(true).ToHashSet();
				State.Selection.Error = "";
				State.Mouse = null;
				Stroke(0, V3(), V3(1, 0, 0));
				Check(mVoxelSelection.Model(State).Occupied(true).ToHashSet().SetEquals(BeforeMove.Select(P => P + V3(1, 0, 0))), "Releasing a move gesture failed to commit the selected subset.");
				State.ControlDown = false;
				State.Mouse = null;
				mVoxelSelection.Execute(State, M => M.Translate(V3(8, 0, 0)));
				Draw();
				Check(State.Editor.TargetBlock.GetLength(0) > 9 && mVoxelSelection.Model(State).SelectedCount == 10, "Moving beyond the raster failed to grow it without losing voxels.");
				mVoxelSelection.Execute(State, M => M.Rotate90(tAxis.X));
				Draw();
				Check(mVoxelSelection.Model(State).SelectedCount == 10, "The rotate operator did not preserve selected voxel count.");
				var BeforeMirror = mVoxelSelection.Model(State).Occupied(true).ToHashSet();
				mVoxelSelection.Execute(State, M => M.Mirror(tAxis.Y));
				Draw();
				mVoxelSelection.Execute(State, M => M.Mirror(tAxis.Y));
				Draw();
				Check(BeforeMirror.SetEquals(mVoxelSelection.Model(State).Occupied(true)), "Mirroring changed the selection after two applications.");
				mVoxelSelection.Execute(State, M => M.Scale(new(2, 1, 1)));
				Draw();
				Check(mVoxelSelection.Model(State).SelectedCount == 20, "Scaling did not rasterize the selected volume.");
				mVoxelSelection.Execute(State, M => M.Shear(1, 0, 0, 0, 0, 0));
				Draw();
				Check(mVoxelSelection.Model(State).SelectedCount == 20, "Shearing lost selected voxel rows.");
				var InvalidHistory = State.History.Index;
				mVoxelSelection.Execute(State, M => M.Scale(new(0, 1, 1)));
				Draw();
				Check(State.Selection.Error.Length > 0 && State.History.Index == InvalidHistory && mVoxelSelection.Model(State).SelectedCount == 20, "An invalid operator changed voxel data or history.");
				
				using (var Shot = new Bitmap(8, 8))
				using (var Capture = mVoxelBugReports.CaptureState(State, aContext, Shot))
				{
					var Selection = Capture.State.GetProperty("documents")[0].GetProperty("voxelSelection");
					Check(Selection.GetProperty("count").GetInt32() == 20 && Capture.Files.ContainsKey(Selection.GetProperty("original").GetString()!) && Capture.Files.ContainsKey(Selection.GetProperty("selected").GetString()!), "A report cannot reconstruct both voxel grids.");
				}
				
				mVoxelDocuments.Add(State, mVoxelSprite.Create(4), null);
				Draw();
				mVoxelDocuments.Activate(State, 0);
				Draw();
				Check(mVoxelSelection.Model(State).SelectedCount == 20, "Tab switching lost the selected grid.");

				void Screenshot()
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
						
						try { Check(Surface != IntPtr.Zero && SDL.SaveBMP(Surface, Path.Combine(aScreenshots!, "voxel-selection.bmp")), "Selection screenshot failed."); }
						finally { if (Surface != IntPtr.Zero) { SDL.DestroySurface(Surface); } }
					}
					finally { SDL.SetRenderTarget(aContext.Renderer, IntPtr.Zero); SDL.DestroyTexture(Target); }
				}
			}

			using var Production = new tWindowState { ActiveDocument = -1, Editor = mVoxelEditor.Create(V2(720, 640), 1), UIRenderer = aContext.Renderer };
			Production.File.AssetsDirectory = Production.Settings.Folder = Folder;
			mVoxelDocuments.Add(Production, CloneVoxels(Source), null);
			mVoxelSelection.ApplyMask(Production, [V3(), V3(1, 0, 0)]);
			Production.Settings.QuadView = true;
			ToggleRenderer(Production);
			void ProductionDraw() => mVoxelEditorUI.Draw(Production, aContext, mUIInput.tSnapshot.Empty);
			ProductionDraw();
			var Gpu = (mGpuResidentRenderer.tRenderer)Production.Editor.RenderEnv.Renderer!;
			var Uploaded = Gpu.Statistics.VoxelUploadBytes;
			ProductionDraw();
			ProductionDraw();
			Check(Gpu.Statistics.VoxelUploadBytes == Uploaded && Uploaded == Source.Length * 2, "Selection rendering uploaded merged, scaled or repeated voxel data instead of its two source grids.");
			Check(Gpu.Statistics.ValidationReadBytes == 0 && Gpu.Statistics.MetadataReadBytes == 0 && Gpu.BufferReadBytes == Gpu.Statistics.PickReadBytes && Gpu.BufferCopyBytes == 0, "Selection rendering performed forbidden GPU transfers.");
			Check(Production.Pixels.Length == 0 && Production.Editor.Canvas.Color.Length == 0 && Production.QuadView.Panes.All(P => P.Pixels.Length == 0 && P.Canvas.Color.Length == 0), "The GPU selection path constructed CPU image buffers.");
		}
		finally { Directory.Delete(Folder, true); }
		
		return Checks;
		void Check(tBool Value, tText Message) { if (!Value) { throw new Exception(Message); } Checks++; }
	}
}