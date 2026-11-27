using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mV3;
using static mVoxelEditorWin;
using static mVoxelRenderer;
using static mVoxelPlaneEditing;

internal static class LayerChecks
{
	internal static int Run(mUIContext.tUIContext Context, string? Screenshots)
	{
		var Checks = 0;
		void Check(bool Value, string Message) { if (!Value) { throw new Exception(Message); } Checks++; }
		var Expected = new Dictionary<(int View, bool Reverse, float Zoom), int[]>();
		
		foreach (var Native in new[] { false, true })
		{
			Console.WriteLine("Layer editing: " + (Native ? "GPU" : "Software"));
			using var State = new tWindowState { ActiveDocument = -1, Editor = mVoxelEditor.Create(V2(720, 640), 1), UIRenderer = Context.Renderer, ShowAssets = false };
			var Source = mVoxelSprite.Create(8);
			for (var X = 0; X < 8; X++) for (var Y = 0; Y < 8; Y++) { Source[X, Y, 4] = RGB(1, 4, 1); Source[X, Y, 6] = RGB(4, 1, 1); }
			Source[5, 5, 4] = default;
			mVoxelDocuments.Add(State, Source, null);
			if (Native) { ToggleRenderer(State); Check(State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer, "Layer checks require real GPU rendering."); }
			void Draw(bool Validate = true) { mVoxelEditorUI.Draw(State, Context, mUIInput.tSnapshot.Empty); if (Validate) { NativeCapture.Read(State); } }
			void Invoke(string Id) { Context.QueueUIAutomationRequest(new(new(Id), mUIAutomationShared.tAction.Invoke, null)); Draw(); Draw(); }
			void Pane(int View) { mVoxelQuadView.Activate(State, View); State.Editor.MousePos = V2(-1); State.Mouse = null; Draw(); }
			void Key(SDL.Keycode Keycode) { var E = new SDL.Event { Type = (uint)SDL.EventType.KeyDown }; E.Key.Key = Keycode; State.Events.Enqueue(E); Draw(); }
			
			void Position(tV3 P, out float X, out float Y)
			{
				var Q = (P - State.Editor.ViewCenter) * State.Editor.RenderEnv.Camera.M;
				var Size = State.Editor.Canvas.Size;
				var Step = State.Editor.RenderEnv.Camera.Step;
				var Pixel = V2((Size.X * Step / 2 + Q.X) / Step, (Size.Y * Step / 2 + Q.Y) / Step);
				var At = CanvasInput.At(Context, State, Pixel);
				SDL.RenderCoordinatesToWindow(Context.Renderer, At.X, At.Y, out X, out Y);
			}
			
			void Button(bool Down, tV3 P, byte Which = 1)
			{
				Position(P, out var X, out var Y);
				var E = new SDL.Event { Type = (uint)(Down ? SDL.EventType.MouseButtonDown : SDL.EventType.MouseButtonUp) };
				E.Button.X = X;
				E.Button.Y = Y;
				E.Button.Button = Which;
				State.Events.Enqueue(E);
				Draw();
			}
			
			void Motion(tV3 P) { Position(P, out var X, out var Y); var E = new SDL.Event { Type = (uint)SDL.EventType.MouseMotion }; E.Motion.X = X; E.Motion.Y = Y; State.Events.Enqueue(E); Draw(); }
			Draw();
			Invoke("voxel-layers");
			Check(State.QuadView.Layers.Enabled && State.Settings.QuadView && !State.History.CanUndo, "Layer mode did not enable orthographic views without document history.");
			var Layers = State.QuadView.Layers;
			
			for (var View = 0; View < 3; View++)
			foreach (var Reverse in new[] { false, true })
			foreach (var Zoom in new[] { 1f, 3.125f })
			{
				Pane(View);
				State.QuadView.Panes[View].Reverse = Reverse;
				State.Editor.RenderEnv._SetScale(2)._Update();
				State.Editor.Zoom = 1;
				State.VoxelViewScale = Zoom;
				State.Editor.ViewCenter = V3();
				Layers.Position = V3();
				Draw();
				Check(State.Pixels.Length == State.TextureSize.X * State.TextureSize.Y, "The layer texture does not use screen resolution.");
				
				if (Native) { Check(Expected[(View, Reverse, Zoom)].SequenceEqual(State.Pixels), $"Layer presentation differs: view={View}, reverse={Reverse}, zoom={Zoom}, differences={Expected[(View, Reverse, Zoom)].Zip(State.Pixels).Count(P => P.First != P.Second)}"); }
				else { Expected[(View, Reverse, Zoom)] = State.Pixels.ToArray(); }
				
				Check(State.History.Index == 0 && State.Editor.Revision == 0, "Layer/view changes entered the document history.");
			}
			
			Pane(0);
			State.QuadView.Panes[0].Reverse = false;
			State.Editor.ViewCenter = V3();
			State.Editor.Zoom = 1;
			State.VoxelViewScale = 3.125f;
			Layers.Position = V3(0, 0, -3);
			Draw();
			var Output = State.TextureSize;
			var ViewSize = mVoxelQuadView.ContentSize(State.QuadView, 0);
			var Origin = mVoxelQuadView.Bounds(State.QuadView, 0).Position + V2(cSidebarWidth, cTabHeight + mVoxelQuadView.Header);
			Origin = V2((int)Math.Round(Origin.X * Context.Scale), (int)Math.Round(Origin.Y * Context.Scale));
			var Verified = 0;
			
			for (var Y = 0; Y < Output.Y; Y++) for (var X = 0; X < Output.X; X++)
			{
				var CX = ((X + .5) * ViewSize.X / Output.X - (ViewSize.X - State.Editor.Canvas.Size.X * State.DisplayZoom) / 2) / State.DisplayZoom - .5;
				var CY = ((Y + .5) * ViewSize.Y / Output.Y - (ViewSize.Y - State.Editor.Canvas.Size.Y * State.DisplayZoom) / 2) / State.DisplayZoom - .5;
				var Cell = mVoxelPlaneRaster.Cell(State.Editor.RenderEnv.Camera, State.Editor.Canvas.Size, CX, CY, State.Editor.ViewCenter, 2, -3);
				if (Cell.X < -2 || Cell.X > 2 || Cell.Y < -2 || Cell.Y > 2) { continue; }
				Check((State.Pixels[Y * Output.X + X] != -1) == mVoxelPlaneRaster.Ghost(Origin.X + X, Origin.Y + Output.Y - 1 - Y), "The screen mask moved with zoom or does not match 0 1 / 0 0.");
				Verified++;
			}
			
			Check(Verified > 25 && State.Editor.Canvas.Color.Cast<tColor>().All(C => C.IsEmpty()), "Ghost context became pickable active geometry.");
			Layers.Position = V3();
			Draw();
			Check(State.Pixels[(Output.Y / 2) * Output.X + Output.X / 2] == unchecked((int)0xff3ffc3f), "Foreground context hid the active editing plane.");
			Layers.Position = V3(0, 0, -3);
			Draw();
			
			if (Screenshots != null)
			{
				var MaskName = Native ? "layer-mask-gpu" : "layer-mask-software";
				Screenshot(State, Context, Screenshots, MaskName);
				using var Bitmap = new System.Drawing.Bitmap(Path.Combine(Screenshots, MaskName + ".bmp"));
				var RedPixels = 0;
				
				for (var Y = Origin.Y; Y < Math.Min(Bitmap.Height, Origin.Y + Output.Y); Y++)
				for (var X = Origin.X; X < Math.Min(Bitmap.Width, Origin.X + Output.X); X++)
				{
					var Color = Bitmap.GetPixel(X, Y);
					if (Color.R != 252 || Color.G != 63 || Color.B != 63) { continue; }
					Check((X & 1) == 1 && (Y & 1) == 0, $"The UI scaled the 25% pattern at physical screen pixel {X},{Y}.");
					RedPixels++;
				}
				
				Check(RedPixels > 20, "The screen-resolution pattern was not visible in the actual SDL output.");
			}
			
			Layers.Position = V3();
			State.VoxelViewScale = 4;
			Draw();
			Layers.Choose = true;
			Button(true, V3(2, -1, 0));
			Button(false, V3(2, -1, 0));
			Layers.Choose = false;
			Check(Layers.Position == V3(2, -1, 0) && State.History.Index == 0, "XY did not set X/Y for the other two views.");
			Pane(1);
			State.Editor.ViewCenter = V3();
			Draw();
			Layers.Choose = true;
			Button(true, V3(-2, -1, 1));
			Button(false, V3(-2, -1, 1));
			Layers.Choose = false;
			Check(Layers.Position == V3(-2, -1, 1), "XZ did not preserve Y while setting X/Z.");
			Pane(2);
			State.Editor.ViewCenter = V3();
			Draw();
			Layers.Choose = true;
			Button(true, V3(-2, 2, -1));
			Button(false, V3(-2, 2, -1));
			Layers.Choose = false;
			Check(Layers.Position == V3(-2, 2, -1), "YZ did not preserve X while setting Y/Z.");
			var Empty = mVoxelSprite.Create(8);
			mVoxelDocuments.Add(State, Empty, null);
			Draw();
			Invoke("voxel-layers");
			Pane(0);
			State.Editor.Zoom = 1;
			State.VoxelViewScale = 5;
			State.Editor.RenderEnv._SetScale(2)._Update();
			State.Editor.ViewCenter = V3();
			Draw();
			Layers = State.QuadView.Layers;
			Invoke("layer-shape-Line");
			State.ControlDown = true;
			State.Editor.SelectedColor = RGB(4, 2, 1);
			Button(true, V3(-2, -2, 0));
			Motion(V3(2, 2, 0));
			Check(State.Editor.TargetBlock.Cast<tColor>().All(C => C.IsEmpty()) && State.History.Index == 0, "The draft modified voxels before release.");
			Button(false, V3(2, 2, 0));
			Check(State.Editor.TargetBlock.Cast<tColor>().Count(C => !C.IsEmpty()) == 5 && State.History.Index == 1, "Line gesture is not exactly one plane edit.");
			mVoxelHistory.Step(State);
			Draw();
			Check(State.Editor.TargetBlock.Cast<tColor>().All(C => C.IsEmpty()), "Undo did not restore the empty plane.");
			mVoxelHistory.Step(State, true);
			Draw();
			Check(State.Editor.TargetBlock.Cast<tColor>().Count(C => !C.IsEmpty()) == 5, "Redo did not restore the line.");
			State.ControlDown = true;
			Button(true, V3(-2, 2, 0));
			Motion(V3(2, -2, 0));
			Key(SDL.Keycode.Escape);
			Button(false, V3(2, -2, 0));
			Check(State.Editor.TargetBlock.Cast<tColor>().Count(C => !C.IsEmpty()) == 5 && State.History.Index == 1, "Escape committed the unfinished shape.");
			State.ControlDown = true;
			Button(true, V3(-2, 2, 0));
			Button(true, V3(0, 0, 0), 3);
			Key(SDL.Keycode.Escape);
			Button(false, V3(-2, 2, 0));
			Check(State.History.Index == 1, "Right click changed the plane or committed the draft.");
			Layers.Position = V3(0, 0, 1);
			Invoke("layer-shape-Fill");
			State.ControlDown = true;
			Button(true, V3(0, 0, 1));
			Button(false, V3(0, 0, 1));
			Check(State.Editor.TargetBlock.Cast<tColor>().Count(C => !C.IsEmpty()) == 69 && State.History.Index == 2, "Flood fill crossed the plane boundary or missed empty cells.");
			Invoke("layer-shape-Brush");
			Invoke("edit-mode-Paint");
			Layers.Position = V3(0, 0, 2);
			State.ControlDown = true;
			Button(true, V3(0, 0, 2));
			Button(false, V3(0, 0, 2));
			Check(State.History.Index == 2 && State.Editor.TargetBlock.Cast<tColor>().Count(C => !C.IsEmpty()) == 69, "Recoloring an empty plane changed voxels or history.");
			Layers.Position = V3(0, 0, 1);
			State.Editor.SelectedColor = RGB(0, 1, 4);
			State.ControlDown = true;
			Button(true, V3(0, 0, 1));
			Button(false, V3(0, 0, 1));
			Check(State.Editor.TargetBlock[4, 4, 5] == RGB(0, 1, 4) && State.Editor.TargetBlock[4, 4, 4] == RGB(4, 2, 1), "Painting targeted a different depth than the editing plane.");
			Invoke("edit-mode-Erase");
			State.ControlDown = true;
			Button(true, V3(0, 0, 1));
			Button(false, V3(0, 0, 1));
			Check(State.Editor.TargetBlock[4, 4, 5].IsEmpty() && !State.Editor.TargetBlock[4, 4, 4].IsEmpty(), "The layer eraser crossed into another plane.");
			Invoke("edit-mode-Build");
			Invoke("layer-shape-Rectangle");
			Invoke("layer-filled");
			Layers.Position = V3(0, 0, -1);
			State.ControlDown = true;
			Button(true, V3(-1, -1, -1));
			Motion(V3(1, 1, -1));
			Button(false, V3(1, 1, -1));
			Check(Enumerable.Range(3, 3).All(X => Enumerable.Range(3, 3).All(Y => !State.Editor.TargetBlock[X, Y, 3].IsEmpty())), "The rectangle tool missed cells on its selected layer.");
			Invoke("layer-shape-Ellipse");
			Layers.Position = V3(0, 0, -2);
			State.ControlDown = true;
			Button(true, V3(-2, -2, -2));
			Motion(V3(2, 2, -2));
			Button(false, V3(2, 2, -2));
			Check(!State.Editor.TargetBlock[4, 4, 2].IsEmpty() && State.Editor.TargetBlock[2, 2, 2].IsEmpty() && Enumerable.Range(0, 8).Sum(X => Enumerable.Range(0, 8).Count(Y => !State.Editor.TargetBlock[X, Y, 2].IsEmpty())) == 21, "The filled ellipse did not rasterize its plane correctly.");
			Invoke("layer-shape-Brush");
			Layers.Width = "3";
			Layers.Position = V3(0, 0, 3);
			State.ControlDown = true;
			Button(true, V3(0, 0, 3));
			Button(false, V3(0, 0, 3));
			Check(Enumerable.Range(0, 8).Sum(X => Enumerable.Range(0, 8).Count(Y => !State.Editor.TargetBlock[X, Y, 7].IsEmpty())) == 5, "Brush width did not affect a bounded circular footprint.");
			Layers.Width = "1";
			var PlaneBytes = State.Editor.TargetBlock.Cast<tColor>().ToArray();
			var PlaneHistory = State.History.Index;
			Pane(3);
			State.ControlDown = true;
			Button(true, V3());
			Button(false, V3());
			Check(PlaneBytes.SequenceEqual(State.Editor.TargetBlock.Cast<tColor>()) && State.History.Index == PlaneHistory, "The free preview painted outside an editing plane.");
			Pane(0);
			
			if (Native)
			{
				var Gpu = (mGpuResidentRenderer.tRenderer)State.Editor.RenderEnv.Renderer!;
				var Upload = Gpu.Statistics.VoxelUploadBytes;
				var Read = Gpu.Statistics.ValidationReadBytes;
				var Pick = Gpu.Statistics.PickReadBytes;
				Layers.Position = V3(0, 0, 2);
				State.Editor.MousePos = V2(-1);
				Draw(false);
				Draw(false);
				Check(Gpu.Statistics.VoxelUploadBytes == Upload && Gpu.Statistics.ValidationReadBytes == Read && Gpu.Statistics.MetadataReadBytes == 0 && Gpu.Statistics.PickReadBytes - Pick <= 64, "Layer switching uploads derived voxels or reads GPU metadata/images.");
			}
			
			if (Screenshots != null) { Screenshot(State, Context, Screenshots, Native ? "layers-gpu" : "layers-software"); }
			var OriginalTab = State.ActiveDocument;
			var LayerPosition = Layers.Position;
			var Custom = mVoxelSprite.Create(8);
			Custom[4, 4, 4].Value = cCustomColor1 | cTransparent;
			CustomColors(Custom).First = RGB(0, 4, 4);
			mVoxelDocuments.Add(State, Custom, null);
			Draw();
			Check(!State.QuadView.Layers.Enabled, "New tabs inherited layer view state from another model.");
			Invoke("voxel-layers");
			Pane(0);
			State.VoxelViewScale = 4;
			Draw();
			Invoke("edit-mode-Pick");
			State.ControlDown = true;
			Button(true, V3());
			Button(false, V3());
			Check(State.Editor.SelectedColor.Value == (cCustomColor1 | cTransparent) && State.History.Index == 0, "The layer pipette lost the custom index/transparency or edited the model.");
			Key(SDL.Keycode.B);
			Check(State.Editor.EditMode != mVoxelEditor.tEditMode.Pick && State.QuadView.Layers.Shape == tShape.Brush, "The brush shortcut did not leave the pipette.");
			mVoxelDocuments.Activate(State, OriginalTab);
			Draw();
			Check(State.QuadView.Layers.Enabled && State.QuadView.Layers.Position == LayerPosition, "Tab switching lost the model's editing planes.");
			Layers = State.QuadView.Layers;
			var SavedHistory = State.History.Index;
			var SavedVoxels = State.Editor.TargetBlock.Cast<tColor>().ToArray();
			Layers.Values[0] = "3";
			Layers.Values[1] = "-2";
			Layers.Values[2] = "1";
			mVoxelLayers.Apply(State);
			Check(Layers.Position == V3(3, -2, 1) && State.History.Index == SavedHistory, "Numeric plane selection changed the document or missed coordinates.");
			Layers.Values[0] = "99";
			mVoxelLayers.Apply(State);
			Check(Layers.Position == V3(3, -2, 1) && Layers.Error.Length > 0, "Out-of-bounds numeric plane selection was accepted.");
			mVoxelLayers.Toggle(State);
			Draw();
			Check(!Layers.Enabled && State.History.Index == SavedHistory && SavedVoxels.SequenceEqual(State.Editor.TargetBlock.Cast<tColor>()) && State.Pixels.Length == State.Editor.Canvas.Size.X * State.Editor.Canvas.Size.Y, "Leaving plane mode changed data/history or retained the screen-sized layer texture.");
			Invoke("voxel-layers");
			Invoke("voxel-quad-view");
			Check(!Layers.Enabled && !mVoxelQuadView.Enabled(State), "Leaving the axis views stranded enabled plane tools in a free view.");
		}
		
		return Checks;
	}
	private static void Screenshot(tWindowState State, mUIContext.tUIContext Context, string DirectoryName, string Name)
	{
		Directory.CreateDirectory(DirectoryName);
		SDL.GetCurrentRenderOutputSize(Context.Renderer, out var W, out var H);
		var Target = SDL.CreateTexture(Context.Renderer, SDL.PixelFormat.ARGB8888, SDL.TextureAccess.Target, W, H);
		
		try
		{
			if (Target == IntPtr.Zero || !SDL.SetRenderTarget(Context.Renderer, Target)) { throw new Exception(SDL.GetError()); }
			SDL.SetRenderScale(Context.Renderer, Context.Scale, Context.Scale);
			mVoxelEditorUI.Draw(State, Context, mUIInput.tSnapshot.Empty);
			var Surface = SDL.RenderReadPixels(Context.Renderer, null);
			
			try { if (Surface == IntPtr.Zero || !SDL.SaveBMP(Surface, Path.Combine(DirectoryName, Name + ".bmp"))) { throw new Exception(SDL.GetError()); } }
			finally { if (Surface != IntPtr.Zero) { SDL.DestroySurface(Surface); } }
		}
		finally { SDL.SetRenderTarget(Context.Renderer, IntPtr.Zero); SDL.DestroyTexture(Target); }
	}
}