using System;
using System.IO;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mV3;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class AxisSyncChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext, tText? aScreenshots)
	{
		var Checks = 0;
		var Folder = Path.Combine(Path.GetTempPath(), "VoxelAxisSync-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);
		
		try
		{
			var Source = mVoxelSprite.Create(64);
			
			for (var X = 20; X <= 25; X++)
			for (var Y = 18; Y <= 28; Y++)
			for (var Z = 6; Z <= 42; Z++) { Source[X, Y, Z] = RGB((tNat8)(X % 3 + 1), (tNat8)(Y % 3 + 1), (tNat8)(Z % 3 + 1)); }
			
			var PathName = Path.Combine(Folder, "sync_Turm.van");
			mVoxelSprite.Save(PathName, Source);
			
			foreach (var Native in new[] { false, true })
			{
				Console.WriteLine("Axis synchronization: " + (Native ? "GPU" : "Software"));
				using var State = new tWindowState { ActiveDocument = -1, Editor = mVoxelEditor.Create(V2(720, 640), 1), UIRenderer = aContext.Renderer };
				State.File.AssetsDirectory = State.Settings.Folder = Folder;
				mVoxelDocuments.Add(State, CloneVoxels(Source), PathName);
				State.Settings.QuadView = true;
				State.Editor.MousePos = V2(-1);
				State.Editor.Shadow.Mode = tShadowMode.Off;
				mVoxelMouseTools.Select(State, mVoxelMouseTools.tMode.Pan);
				if (Native) { ToggleRenderer(State); }
				void Draw() { mVoxelEditorUI.Draw(State, aContext, mUIInput.tSnapshot.Empty); NativeCapture.Read(State); }
				void Activate(tInt32 Index) { State.Mouse = null; State.Editor.MousePos = V2(-1); mVoxelQuadView.Activate(State, Index); Draw(); }
				
				(tInt32 Scale, tInt32 Zoom, tReal32 View, mVoxelZoom.tZoomMode Mode, tV3 Center) View(tInt32 Index)
				{
					var P = State.QuadView.Panes[Index];
					return Index == State.QuadView.Active ? (State.Editor.RenderEnv.PatternScale, State.Editor.Zoom, State.VoxelViewScale, State.Editor.ZoomMode, State.Editor.ViewCenter) : (P.Scale, P.Zoom, P.ViewScale, P.ZoomMode, P.Center);
				}
				
				tReal32 Density(tInt32 Index, tV3 Axis)
				{
					var Camera = Index == State.QuadView.Active ? State.Editor.RenderEnv.Camera : State.QuadView.Panes[Index].Camera;
					var Scaling = View(Index);
					return (Axis * Camera.M).Abs().XY().Max() * Scaling.Zoom * Scaling.View;
				}
				
				void Shared() => Check(View(0) == View(1) && View(1) == View(2) && MathF.Abs(Density(0, V3(1, 0, 0)) - Density(1, V3(1, 0, 0))) < .0001f && MathF.Abs(Density(0, V3(0, 1, 0)) - Density(2, V3(0, 1, 0))) < .0001f && MathF.Abs(Density(1, V3(0, 0, 1)) - Density(2, V3(0, 0, 1))) < .0001f, "Axis scale, projected voxel spacing, mode or XYZ offset diverged.");
				
				(tReal32 X, tReal32 Y) At(tInt32 Index)
				{
					var Rect = aContext.State.ElementRectsPrev[new("voxel-view-" + Index)];
					return (Rect.Pos.X + Rect.Size.X * .65f, Rect.Pos.Y + Rect.Size.Y * .6f);
				}
				
				void Motion(tReal32 X, tReal32 Y)
				{
					SDL.RenderCoordinatesToWindow(aContext.Renderer, X, Y, out var WX, out var WY);
					var E = new SDL.Event { Type = (tNat32)SDL.EventType.MouseMotion };
					E.Motion.X = WX;
					E.Motion.Y = WY;
					State.Events.Enqueue(E);
					Draw();
				}
				
				void Button(tBool Down, tReal32 X, tReal32 Y)
				{
					SDL.RenderCoordinatesToWindow(aContext.Renderer, X, Y, out var WX, out var WY);
					var E = new SDL.Event { Type = (tNat32)(Down ? SDL.EventType.MouseButtonDown : SDL.EventType.MouseButtonUp) };
					E.Button.Button = 1;
					E.Button.Clicks = 1;
					E.Button.X = WX;
					E.Button.Y = WY;
					State.Events.Enqueue(E);
					Draw();
				}
				
				void Wheel(tInt32 Index)
				{
					var P = At(Index);
					SDL.RenderCoordinatesToWindow(aContext.Renderer, P.X, P.Y, out var WX, out var WY);
					var E = new SDL.Event { Type = (tNat32)SDL.EventType.MouseWheel };
					E.Wheel.MouseX = WX;
					E.Wheel.MouseY = WY;
					E.Wheel.Y = 1;
					State.Events.Enqueue(E);
					Draw();
				}
				
				void Key(SDL.Keycode Keycode, tBool Down = true)
				{
					var E = new SDL.Event { Type = (tNat32)(Down ? SDL.EventType.KeyDown : SDL.EventType.KeyUp) };
					E.Key.Key = Keycode;
					State.Events.Enqueue(E);
					Draw();
				}
				
				Draw();
				Shared();
				State.Editor.RenderEnv._SetScale(3)._Update();
				State.Editor.ViewCenter = V3(11, -7, 5);
				Draw();
				var Free = View(3);
				var FreeDir = State.Editor.RenderEnv.Dir;
				var FreeAngle = State.Editor.RenderEnv.Angle;
				
				foreach (var Index in new[] { 0, 1, 2 })
				{
					Activate(Index);
					var BeforeZoom = View(Index);
					Wheel(Index);
					Shared();
					Check(View(Index).Scale * View(Index).Zoom * View(Index).View > BeforeZoom.Scale * BeforeZoom.Zoom * BeforeZoom.View && View(3) == Free, "Axis wheel zoom did not propagate or changed the free view.");
					var BeforePan = View(Index);
					var P = At(Index);
					Button(true, P.X, P.Y);
					Motion(P.X + 24, P.Y + 18);
					Shared();
					Check(View(Index).Center != BeforePan.Center && View(3) == Free, "Dragging did not synchronize the axis offsets independently of the free view.");
					Key(SDL.Keycode.Escape);
					Button(false, P.X + 24, P.Y + 18);
					Shared();
					Check(View(Index) == BeforePan, "Escape did not restore all three axis views after panning.");
					P = At(Index);
					Button(true, P.X, P.Y);
					Motion(P.X - 18, P.Y + 15);
					Button(false, P.X - 18, P.Y + 15);
					Shared();
					Check(View(Index).Center != BeforePan.Center, "Releasing the pan lost the shared offset.");
					var BeforeSide = View(Index);
					aContext.QueueUIAutomationRequest(new(new("voxel-view-side-" + Index), mUIAutomationShared.tAction.Invoke, null));
					Draw();
					Draw();
					Shared();
					Check(View(Index) == BeforeSide && View(3) == Free, "Switching an axis side changed the common offset or scale.");
					State.Mouse = null;
					Key(SDL.Keycode.F);
					Shared();
					Check(View(3) == Free, "Framing an axis altered the free view.");
				}
				
				Check(State.QuadView.Panes[3].Direction == FreeDir && State.QuadView.Panes[3].Angle == FreeAngle, "Axis side changes altered the free camera orientation.");
				Activate(3);
				var Axes = View(0);
				Wheel(3);
				Check(View(0) == Axes && View(1) == Axes && View(2) == Axes && View(3) != Free, "Zooming the free view changed the synchronized axes.");
				var FP = At(3);
				Button(true, FP.X, FP.Y);
				Motion(FP.X + 20, FP.Y - 15);
				Button(false, FP.X + 20, FP.Y - 15);
				Check(View(0) == Axes && View(1) == Axes && View(2) == Axes, "Panning the free view changed axis offsets.");
				Activate(1);
				State.Mouse = null;
				Key(SDL.Keycode.Home);
				Shared();
				Check(View(0).Center == V3(), "Home did not reset all three axis offsets.");
				var BeforeSpace = View(1);
				Key(SDL.Keycode.Space);
				Shared();
				Check(State.Editor.ShowSmoothing, "The held smoothing preview did not activate.");
				Key(SDL.Keycode.Space, false);
				Shared();
				Check(View(1) == BeforeSpace && !State.Editor.ShowSmoothing, "Releasing Space did not restore the synchronized scale.");
				mVoxelWorkspace.SetZoomMode(State, mVoxelZoom.tZoomMode.Pixel);
				Draw();
				Activate(2);
				Wheel(2);
				Shared();
				var PixelAxes = View(0);
				Check(PixelAxes.Mode == mVoxelZoom.tZoomMode.Pixel && PixelAxes.Scale == 1, "Pixel zoom was not synchronized as a common pixel scale.");
				mVoxelDocuments.Add(State, mVoxelSprite.Create(16), null);
				Draw();
				mVoxelDocuments.Activate(State, 0);
				Draw();
				Shared();
				Check(View(0) == PixelAxes, "Switching document tabs lost the synchronized axis view.");
				mVoxelWorkspace.SetPattern(State, new(Path.Combine(AppContext.BaseDirectory, "Patterns1_2x5.txt")));
				Draw();
				Shared();
				Check(State.Patterns.Error.Length == 0 && State.Editor.RenderEnv.PatternFileWatcher.File.Name == "Patterns1_2x5.txt", "Pattern changes failed in synchronized views.");
				Check(State.Editor.Revision == State.File.SavedRevision && State.History.Index == 0 && Source.Cast<tColor>().SequenceEqual(State.Editor.TargetBlock.Cast<tColor>()), "Synchronizing views changed voxel data or document history.");
				
				if (Native && aScreenshots != null)
				{
					mVoxelWorkspace.SetPattern(State, new(Path.Combine(AppContext.BaseDirectory, "Patterns4_6x9.txt")));
					mVoxelWorkspace.SetZoomMode(State, mVoxelZoom.tZoomMode.Voxel);
					Draw();
					Activate(1);
					Key(SDL.Keycode.F);
					Activate(3);
					Key(SDL.Keycode.F);
					Directory.CreateDirectory(aScreenshots);
					SDL.GetCurrentRenderOutputSize(aContext.Renderer, out var W, out var H);
					var Target = SDL.CreateTexture(aContext.Renderer, SDL.PixelFormat.ARGB8888, SDL.TextureAccess.Target, W, H);
					
					try
					{
						if (Target == IntPtr.Zero || !SDL.SetRenderTarget(aContext.Renderer, Target)) { throw new Exception(SDL.GetError()); }
						SDL.SetRenderScale(aContext.Renderer, aContext.Scale, aContext.Scale);
						Draw();
						var Surface = SDL.RenderReadPixels(aContext.Renderer, null);
						
						try { Check(Surface != IntPtr.Zero && SDL.SaveBMP(Surface, Path.Combine(aScreenshots, "voxel-axis-sync.bmp")), "Synchronized view screenshot failed."); }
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