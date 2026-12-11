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
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class QuadViewChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext, tText? aScreenshots)
	{
		var Checks = 0;
		var Expected = new Dictionary<tInt32, tInt32[]>();
		var Folder = Path.Combine(Path.GetTempPath(), "VoxelQuadView-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);
		
		try
		{
			foreach (var Pattern in Directory.GetFiles(AppContext.BaseDirectory, "Patterns*.txt")) { File.Copy(Pattern, Path.Combine(Folder, Path.GetFileName(Pattern))); }
			var Source = mVoxelSprite.Create(32);
			
			for (var X = 4; X <= 12; X++)
			for (var Y = 4; Y <= 12; Y++)
			{
				for (var Z = 1; Z <= 14; Z++)
				{
					if (Z is 7 or 8) { Source[X, Y, Z] = RGB(4, 3, 1); }
					else if (Z < 7 && X is 4 or 12 && Y is 4 or 12) { Source[X, Y, Z] = RGB(2, 1, 1); }
					else if (Z > 8 && Y >= 11) { Source[X, Y, Z] = RGB(X < 8 ? (tNat8)1 : (tNat8)2, 3, 2); }
				}
			}
			
			var Item = Path.Combine(Folder, "quad_Stuhl.van");
			mVoxelSprite.Save(Item, Source);
			
			foreach (var Native in new[] { false, true })
			{
				Console.WriteLine("Quad view: " + (Native ? "GPU" : "Software"));
				using var State = new tWindowState { ActiveDocument = -1, Editor = mVoxelEditor.Create(V2(720, 640), 1), UIRenderer = aContext.Renderer };
				State.File.AssetsDirectory = State.Settings.Folder = Folder;
				mVoxelDocuments.Add(State, CloneVoxels(Source), Item);
				State.Editor.ZoomMode = mVoxelZoom.tZoomMode.Voxel;
				State.Editor.RenderEnv._SetScale(3)._Update();
				State.Editor.Shadow.Mode = tShadowMode.Off;
				State.Editor.MousePos = V2(-1);
				if (Native) { ToggleRenderer(State); }
				void Draw(tBool Capture = true) { mVoxelEditorUI.Draw(State, aContext, mUIInput.tSnapshot.Empty); if (Capture) { NativeCapture.Read(State); } }
				void Invoke(tText Id) { aContext.QueueUIAutomationRequest(new(new(Id), mUIAutomationShared.tAction.Invoke, null)); Draw(); Draw(); }
				
				void Motion(tReal32 X, tReal32 Y)
				{
					SDL.RenderCoordinatesToWindow(aContext.Renderer, X, Y, out var WX, out var WY);
					var E = new SDL.Event { Type = (tNat32)SDL.EventType.MouseMotion };
					E.Motion.X = WX;
					E.Motion.Y = WY;
					State.Events.Enqueue(E);
				}
				
				void Button(tBool Down, tNat8 ButtonId, tReal32 X, tReal32 Y)
				{
					SDL.RenderCoordinatesToWindow(aContext.Renderer, X, Y, out var WX, out var WY);
					var E = new SDL.Event { Type = (tNat32)(Down ? SDL.EventType.MouseButtonDown : SDL.EventType.MouseButtonUp) };
					E.Button.X = WX;
					E.Button.Y = WY;
					E.Button.Button = ButtonId;
					E.Button.Clicks = 1;
					State.Events.Enqueue(E);
				}
				
				void Key(SDL.Keycode KeyCode, SDL.Keymod Mod = SDL.Keymod.None)
				{
					var E = new SDL.Event { Type = (tNat32)SDL.EventType.KeyDown };
					E.Key.Key = KeyCode;
					E.Key.Mod = Mod;
					State.Events.Enqueue(E);
					Draw();
				}
				
				(tReal32 X, tReal32 Y) At(tInt32 Index, tV2 Pixel)
				{
					var (Position, Size) = mVoxelQuadView.Bounds(State.QuadView, Index);
					var Canvas = State.Editor.Canvas.Size;
					var Zoom = State.DisplayZoom;
					
					return (
						cSidebarWidth + Position.X + (Size.X - Canvas.X * Zoom) / 2 + (Pixel.X + .5f) * Zoom,
						cTabHeight + Position.Y + mVoxelQuadView.Header + (Size.Y - mVoxelQuadView.Header - Canvas.Y * Zoom) / 2 + (Canvas.Y - Pixel.Y - .5f) * Zoom
					);
				}
				
				Draw();
				Invoke("voxel-quad-view");
				Check(State.Settings.QuadView && State.QuadView.Initialized && State.Documents.Count == 1, "The sidebar did not enable four views of the same document.");
				Check(Enumerable.Range(0, 4).All(I => aContext.State.ElementRectsPrev.ContainsKey(new("voxel-view-" + I))), "One of the four visible viewports is missing.");
				Check(State.History.Index == 0 && State.Editor.Revision == 0, "Changing view layout edited the document.");
				if (Native && aScreenshots != null) { Screenshot("voxel-four-views"); }

				for (var Index = 0; Index < 4; Index++)
				{
					var (Position, Size) = mVoxelQuadView.Bounds(State.QuadView, Index);
					Motion(cSidebarWidth + Position.X + Size.X / 2f, cTabHeight + Position.Y + mVoxelQuadView.Header + (Size.Y - mVoxelQuadView.Header) / 2f);
					Draw();
					Check(State.QuadView.Active == Index && State.Editor.Canvas.Size.X < State.QuadView.Extent.X, "Mouse input did not activate the pane under the pointer.");
					var M = State.Editor.RenderEnv.Camera.M;
					if (Index == 0) { Check(M.Z.X == 0 && M.Z.Y == 0 && M.Z.Z < 0, "Top view is not orthographic along Z."); }
					if (Index == 1) { Check(M.Z.X == 0 && M.Z.Z == 0 && M.Z.Y > 0, "Front view is not orthographic along Y."); }
					if (Index == 2) { Check(M.Z.Y == 0 && M.Z.Z == 0 && M.Z.X < 0, "Right view is not orthographic along X."); }
					State.Editor.MousePos = V2(-1);
					Draw();
					
					if (Native) { Check(Expected[Index].SequenceEqual(State.Pixels), "Software/GPU differ in view " + Index); }
					else { Expected[Index] = State.Pixels.ToArray(); }
					
					var Canvas = State.Editor.Canvas;
					
					var Pixel = Enumerable.Range(0, Canvas.Size.X * Canvas.Size.Y)
					.Where(I => !Canvas.Color[I % Canvas.Size.X, I / Canvas.Size.X].IsEmpty())
					.OrderBy(I => Math.Abs(I % Canvas.Size.X - Canvas.Size.X / 2) + Math.Abs(I / Canvas.Size.X - Canvas.Size.Y / 2)).First();
					
					var Point = At(Index, V2(Pixel % Canvas.Size.X, Pixel / Canvas.Size.X));
					State.Editor.EditMode = mVoxelEditor.tEditMode.Paint;
					State.Editor.SelectedColor = RGB(4, 0, 4);
					mVoxelEditorCommands.Tool(State, mVoxelEditor.tEditMode.Paint);
					State.ControlDown = false;
					Button(true, 1, Point.X, Point.Y);
					Draw();
					Check(State.Pointer.Kind == mVoxelPointer.tKind.SurfacePaint && State.History.Pending != null, "The surface brush did not preview its hit in view " + Index);
					Button(false, 1, Point.X, Point.Y);
					Draw();
					State.ControlDown = false;
					Check(State.History.Index == 1 && State.Editor.TargetBlock.Cast<tColor>().Any(C => C == RGB(4, 0, 4)), "Painting from view " + Index + " did not update the shared voxel document.");
					mVoxelHistory.Step(State, false);
					Draw();
					Check(State.History.Index == 0 && Source.Cast<tColor>().SequenceEqual(State.Editor.TargetBlock.Cast<tColor>()), "Undo from a viewport did not restore the shared source.");
					State.Editor.MousePos = V2(-1);
					var Center = State.Editor.ViewCenter;
					mVoxelMouseTools.Select(State, mVoxelMouseTools.tMode.Pan);
					Button(true, 1, Point.X, Point.Y);
					Draw();
					Motion(Point.X + 30, Point.Y + 16);
					Draw();
					Check(State.QuadView.Active == Index && State.Editor.ViewCenter != Center, "Panning failed in view " + Index);
					Key(SDL.Keycode.Escape);
					Button(false, 1, Point.X + 30, Point.Y + 16);
					Draw();
					Check(State.Editor.ViewCenter == Center && State.History.Index == 0, "Escape did not cancel panning without document history.");
					var OldScale = State.Editor.RenderEnv.PatternScale;
					var OtherScales = State.QuadView.Panes.Select(P => P.Scale).ToArray();
					SDL.RenderCoordinatesToWindow(aContext.Renderer, Point.X, Point.Y, out var WheelX, out var WheelY);
					var Wheel = new SDL.Event { Type = (tNat32)SDL.EventType.MouseWheel };
					Wheel.Wheel.MouseX = WheelX;
					Wheel.Wheel.MouseY = WheelY;
					Wheel.Wheel.Y = 1;
					State.Events.Enqueue(Wheel);
					Draw();
					Check(State.Editor.RenderEnv.PatternScale > OldScale && Enumerable.Range(0, 4).Where(I => I != Index).All(I => Index < 3 && I < 3 ? State.QuadView.Panes[I].Scale == State.Editor.RenderEnv.PatternScale : State.QuadView.Panes[I].Scale == OtherScales[I]) && State.History.Index == 0, "Wheel zoom failed to synchronize axis views, affected the free view or changed document history.");
					State.Editor.RenderEnv._SetScale(OldScale)._Update();
					State.Editor.ViewCenter = Center;
					Draw();
					var Direction = State.Editor.RenderEnv.Dir;
					var Angle = State.Editor.RenderEnv.Angle;
					mVoxelMouseTools.Select(State, mVoxelMouseTools.tMode.Orbit);
					Button(true, 1, Point.X, Point.Y);
					Draw();
					Motion(Point.X + 40, Point.Y + 20);
					Draw();
					Button(false, 1, Point.X + 40, Point.Y + 20);
					Draw();
					Check(Index == 3 ? State.Editor.RenderEnv.Dir != Direction || State.Editor.RenderEnv.Angle != Angle : State.Editor.RenderEnv.Dir == Direction && State.Editor.RenderEnv.Angle == Angle, "Fixed views rotated or the free view failed to rotate.");
				}

				for (var Side = 0; Side < 3; Side++)
				{
					State.Mouse = null;
					State.Editor.MousePos = V2(-1);
					mVoxelQuadView.Activate(State, Side);
					Draw();
					var BeforeSide = State.Editor.RenderEnv.Camera.M.Z;
					Invoke("voxel-view-side-" + Side);
					Check(State.QuadView.Panes[Side].Reverse && State.Editor.RenderEnv.Camera.M.Z == -BeforeSide, "Switching an axis view did not show the opposite side.");
					Check(mVoxelQuadView.Label(State.QuadView, Side).StartsWith(Side == 0 ? "Bottom" : Side == 1 ? "Back" : "Left", StringComparison.Ordinal), "The axis-view label did not follow its side.");
					Invoke("voxel-view-side-" + Side);
					Check(!State.QuadView.Panes[Side].Reverse && State.Editor.RenderEnv.Camera.M.Z == BeforeSide && State.History.Index == 0, "Returning to the original side changed the camera or document history.");
				}
				
				mVoxelQuadView.Activate(State, 3);
				State.Mouse = null;
				Draw();
				var OldQuad = State.QuadView;
				var DragCanvas = State.Editor.Canvas;
				var DragPixel = Enumerable.Range(0, DragCanvas.Size.X * DragCanvas.Size.Y).First(I => !DragCanvas.Color[I % DragCanvas.Size.X, I / DragCanvas.Size.X].IsEmpty());
				var DragPoint = At(3, V2(DragPixel % DragCanvas.Size.X, DragPixel / DragCanvas.Size.X));
				var OtherPane = mVoxelQuadView.Bounds(State.QuadView, 0);
				var OtherX = cSidebarWidth + OtherPane.Position.X + OtherPane.Size.X / 2f;
				var OtherY = cTabHeight + OtherPane.Position.Y + mVoxelQuadView.Header + (OtherPane.Size.Y - mVoxelQuadView.Header) / 2f;
				mVoxelEditorCommands.Tool(State, mVoxelEditor.tEditMode.Paint);
				State.ControlDown = false;
				Button(true, 1, DragPoint.X, DragPoint.Y);
				Draw();
				Motion(OtherX, OtherY);
				Draw();
				Check(State.QuadView.Active == 3 && State.Pointer.Kind == mVoxelPointer.tKind.SurfacePaint, "Dragging across a separator switched the editing camera.");
				Button(false, 1, OtherX, OtherY);
				Draw();
				State.ControlDown = false;
				Check(State.Pointer.Kind == mVoxelPointer.tKind.None && State.History.Index == 0 && Source.Cast<tColor>().SequenceEqual(State.Editor.TargetBlock.Cast<tColor>()), "Releasing an edit over another view committed a voxel change.");
				State.Mouse = null;
				var FreeDirection = State.Editor.RenderEnv.Dir;
				mVoxelDocuments.Add(State, mVoxelSprite.Create(16), null);
				Draw();
				mVoxelDocuments.Activate(State, 0);
				Draw();
				Check(ReferenceEquals(OldQuad, State.QuadView) && State.Editor.RenderEnv.Dir == FreeDirection, "Tab switching lost the per-document viewport cameras.");
				State.Settings.DisplayContext = mVoxelDisplaySettings.tKind.Voxel;
				mVoxelWorkspace.SetZoomMode(State, mVoxelZoom.tZoomMode.Pixel);
				Draw();
				Check(State.Editor.ZoomMode == mVoxelZoom.tZoomMode.Pixel && State.QuadView.Panes.All(P => P.ZoomMode == mVoxelZoom.tZoomMode.Pixel), "Changing the voxel zoom profile left some views in the previous mode.");
				mVoxelWorkspace.SetPattern(State, new(Path.Combine(AppContext.BaseDirectory, "Patterns1_2x5.txt")));
				Draw();
				Check(State.Patterns.Error.Length == 0 && State.Editor.RenderEnv.PatternFileWatcher.File.Name == "Patterns1_2x5.txt", "Changing patterns failed in four-view mode.");
				mVoxelWorkspace.SetPattern(State, new(Path.Combine(AppContext.BaseDirectory, "Patterns4_6x9.txt")));
				mVoxelWorkspace.SetZoomMode(State, mVoxelZoom.tZoomMode.Voxel);
				Draw();
				var TypingShortcut = new SDL.Event { Type = (tNat32)SDL.EventType.KeyDown };
				TypingShortcut.Key.Key = SDL.Keycode.Q;
				TypingShortcut.Key.Mod = SDL.Keymod.Ctrl | SDL.Keymod.Alt;
				Check(!mVoxelShortcuts.Global(State, aContext, TypingShortcut, true) && State.Settings.QuadView, "The layout shortcut took priority over text input.");
				
				using (var Shot = new Bitmap(8, 8))
				using (var Capture = mVoxelBugReports.CaptureState(State, aContext, Shot))
				{
					var Quad = Capture.State.GetProperty("documents")[0].GetProperty("view").GetProperty("quad");
					Check(Quad.GetProperty("enabled").GetBoolean() && Quad.GetProperty("panes").GetArrayLength() == 4, "Bugreports cannot reconstruct the four viewport cameras.");
				}
				
				State.SettingsFile.Path = Path.Combine(Folder, "settings.jni");
				mVoxelSettings.Save(State);
				using (var Restart = new tWindowState()) { mVoxelSettings.Load(Restart, State.SettingsFile.Path); Check(Restart.Settings.QuadView, "Restart lost the four-view setting: " + Restart.SettingsFile.Error); }
				State.SettingsFile.Path = null;
				Key(SDL.Keycode.Q, SDL.Keymod.Ctrl | SDL.Keymod.Alt);
				Check(!State.Settings.QuadView && State.QuadView.Active == 3 && !aContext.State.ElementRectsPrev.ContainsKey(new("voxel-view-0")), "Ctrl+Alt+Q failed to restore a single free view.");
				Key(SDL.Keycode.Q, SDL.Keymod.Ctrl | SDL.Keymod.Alt);
				Check(State.Settings.QuadView && State.History.Index == 0, "The layout shortcut changed history or failed to restore four views.");
				mVoxelDocuments.Add(State, mVoxelSprite.Create(1), null, new() { NeedsFit = false });
				Draw();
				Check(!mVoxelQuadView.Enabled(State) && !aContext.State.ElementRectsPrev.ContainsKey(new("voxel-view-0")), "Four voxel views leaked into scene/group editing.");

				void Screenshot(tText Name)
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
						
						try { Check(Surface != IntPtr.Zero && SDL.SaveBMP(Surface, Path.Combine(aScreenshots!, Name + ".bmp")), "Four-view screenshot failed."); }
						finally { if (Surface != IntPtr.Zero) { SDL.DestroySurface(Surface); } }
					}
					finally { SDL.SetRenderTarget(aContext.Renderer, IntPtr.Zero); SDL.DestroyTexture(Target); }
				}
			}

			using var Production = new tWindowState { ActiveDocument = -1, Editor = mVoxelEditor.Create(V2(720, 640), 1), UIRenderer = aContext.Renderer };
			Production.File.AssetsDirectory = Production.Settings.Folder = Folder;
			mVoxelDocuments.Add(Production, CloneVoxels(Source), Item);
			Production.Settings.QuadView = true;
			ToggleRenderer(Production);
			void ProductionDraw() => mVoxelEditorUI.Draw(Production, aContext, mUIInput.tSnapshot.Empty);
			ProductionDraw();
			var Gpu = (mGpuResidentRenderer.tRenderer)Production.Editor.RenderEnv.Renderer!;
			var Upload = Gpu.Statistics.VoxelUploadBytes;
			ProductionDraw();
			ProductionDraw();
			Check(Gpu.Statistics.Frames >= 12 && Gpu.Statistics.VoxelUploadBytes == Upload, "Four views re-uploaded an unchanged original voxel source.");
			Check(Gpu.Statistics.ValidationReadBytes == 0 && Gpu.Statistics.MetadataReadBytes == 0 && Gpu.BufferReadBytes == Gpu.Statistics.PickReadBytes && Gpu.BufferCopyBytes == 0, "Four views copied GPU buffers or read back more than the mouse pixel.");
			Check(Production.Pixels.Length == 0 && Production.Editor.Canvas.Color.Length == 0 && Production.QuadView.Panes.All(P => P.Pixels.Length == 0 && P.Canvas.Color.Length == 0), "The GPU four-view path created CPU image buffers.");
		}
		finally { Directory.Delete(Folder, true); }
		
		return Checks;
		void Check(tBool Value, tText Message) { if (!Value) { throw new Exception(Message); } Checks++; }
	}
}