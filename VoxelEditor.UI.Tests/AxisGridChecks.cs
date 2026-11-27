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

internal static class AxisGridChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext, tText? aScreenshots)
	{
		var Checks = 0;
		var Folder = Path.Combine(Path.GetTempPath(), "VoxelAxisGrid-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);
		
		try
		{
			var Source = mVoxelSprite.Create(32);
			
			for (var X = 0; X < 32; X++)
			for (var Y = 0; Y < 32; Y++)
			for (var Z = 0; Z < 32; Z++) { Source[X, Y, Z] = RGB((tNat8)(1 + X / 8), (tNat8)(1 + Y / 8), (tNat8)(1 + Z / 8)); }
			
			var Item = Path.Combine(Folder, "grid_Wuerfel.vxx");
			mVoxelSprite.Save(Item, Source);
			
			foreach (var Native in new[] { false, true })
			{
				Console.WriteLine("Axis grid: " + (Native ? "GPU" : "Software"));
				using var State = new tWindowState { ActiveDocument = -1, Editor = mVoxelEditor.Create(V2(720, 640), 1), UIRenderer = aContext.Renderer };
				State.File.AssetsDirectory = State.Settings.Folder = Folder;
				mVoxelDocuments.Add(State, CloneVoxels(Source), Item);
				State.Settings.QuadView = true;
				State.Editor.ZoomMode = mVoxelZoom.tZoomMode.Voxel;
				State.Editor.EditMode = mVoxelEditor.tEditMode.Pick;
				State.Editor.MousePos = V2(-1);
				State.Editor.Shadow.Mode = tShadowMode.Off;
				if (Native) { ToggleRenderer(State); }
				
				void Draw(tBool Capture = true)
				{
					SDL.GetRenderDrawBlendMode(aContext.Renderer, out var Previous);
					mVoxelEditorUI.Draw(State, aContext, mUIInput.tSnapshot.Empty);
					SDL.GetRenderDrawBlendMode(aContext.Renderer, out var After);
					Check(Previous == After, "Drawing the translucent grid changed the caller's SDL blend mode.");
					if (Capture) { NativeCapture.Read(State); }
				}
				
				void Invoke(tText Id) { aContext.QueueUIAutomationRequest(new(new(Id), mUIAutomationShared.tAction.Invoke, null)); Draw(); Draw(); }
				mUICommands.tDrawGroup Grid(tInt32 Index, mVoxelMetrics.tMetrics? Metrics = null) => (mUICommands.tDrawGroup)mVoxelAxisGrid.Overlay(Index, State.Editor.RenderEnv.Camera, State.Editor.Canvas.Size, State.DisplayZoom, State.ViewportSize, State.Editor.ViewCenter, State.Editor.TargetBlock.GetLength(0), Metrics ?? mVoxelMetrics.Default).Single();
				
				void CheckEdges(tInt32 Index)
				{
					var Canvas = State.Editor.Canvas;
					var Occupied = Enumerable.Range(0, Canvas.Size.X * Canvas.Size.Y).Where(I => !Canvas.Color[I % Canvas.Size.X, I / Canvas.Size.X].IsEmpty()).ToArray();
					var Rects = Grid(Index).Items.Cast<mUICommands.tFillRect>().ToArray();
					
					foreach (var Horizontal in new[] { true, false })
					{
						var Limit = Horizontal ? State.ViewportSize.X : State.ViewportSize.Y;
						var RasterExtent = Horizontal ? Canvas.Size.X : Canvas.Size.Y;
						var Coordinates = Occupied.Select(I => Horizontal ? I % Canvas.Size.X : Canvas.Size.Y - 1 - I / Canvas.Size.X).ToArray();
						var Start = (Limit - RasterExtent * State.DisplayZoom) / 2;
						
						foreach (var Edge in new[] { Coordinates.Min(), Coordinates.Max() + 1 })
						{
							// A clipped viewport edge is not a voxel boundary.
							if (Edge == 0 || Edge == RasterExtent) { continue; }
							var Expected = Start + Edge * State.DisplayZoom;
							var Distance = Rects.Where(R => Horizontal ? R.Size.Y == State.ViewportSize.Y : R.Size.X == State.ViewportSize.X).Select(R => Math.Abs((Horizontal ? R.Pos.X + R.Size.X / 2 : R.Pos.Y + R.Size.Y / 2) - Expected)).Min();
							Check(Distance <= State.DisplayZoom + .5f, "The voxel grid does not follow the rendered cube boundary in view " + Index + ": " + Distance + "; horizontal=" + Horizontal + "; edge=" + Edge + "; expected=" + Expected + "; lines=" + tText.Join(",", Rects.Where(R => Horizontal ? R.Size.Y == State.ViewportSize.Y : R.Size.X == State.ViewportSize.X).Select(R => Horizontal ? R.Pos.X + R.Size.X / 2 : R.Pos.Y + R.Size.Y / 2)) + "; camera=" + State.Editor.RenderEnv.Camera.M + "; canvas=" + Canvas.Size);
						}
					}
					
					Check(Rects.All(R => R.Pos.X >= 0 && R.Pos.Y >= 0 && R.Pos.X + R.Size.X <= State.ViewportSize.X + .01f && R.Pos.Y + R.Size.Y <= State.ViewportSize.Y + .01f), "Grid geometry escaped its viewport.");
					Check(Rects.Where(R => R.Size.Y == State.ViewportSize.Y).Select(R => MathF.Round(R.Size.X)).Distinct().Order().SequenceEqual(new[] { 1f, 2f, 3f }), "Voxel, substep and full-step lines do not have distinct increasing thickness.");
				}
				
				Draw();
				Check(Enumerable.Range(0, 3).All(I => aContext.State.ElementRectsPrev.ContainsKey(new("voxel-grid-" + I))) && !aContext.State.ElementRectsPrev.ContainsKey(new("voxel-grid-3")), "The raster is not restricted to the three axis views.");
				
				foreach (var Index in new[] { 0, 1, 2 })
				{
					mVoxelQuadView.Activate(State, Index);
					Draw();
					CheckEdges(Index);
					State.Editor.ViewCenter += V3(2, -1, 3);
					Draw();
					CheckEdges(Index);
					Invoke("voxel-view-side-" + Index);
					CheckEdges(Index);
					Invoke("voxel-view-side-" + Index);
					State.Editor.ViewCenter -= V3(2, -1, 3);
					Draw();
					var Before = Grid(Index).Items.Cast<mUICommands.tFillRect>().Where(R => R.Size.Y == State.ViewportSize.Y && Math.Abs(R.Size.X - 2) < .01f).Select(R => R.Pos.X).ToArray();
					var Nine = Grid(Index, new(27, 9, 81, 81)).Items.Cast<mUICommands.tFillRect>().Where(R => R.Size.Y == State.ViewportSize.Y && Math.Abs(R.Size.X - 2) < .01f).Select(R => R.Pos.X).ToArray();
					Check(!Before.SequenceEqual(Nine), "Changing the substep from 8 to 9 did not change the raster spacing.");
				}
				
				mVoxelQuadView.Activate(State, 0);
				Draw();
				var PickPoint = State.Editor.Canvas.Size / 2;
				var Pick = State.Editor.RenderEnv.GetPixel(State.Editor.Canvas, PickPoint);
				var Revision = State.Editor.Revision;
				mVoxelWorkspace.SetZoomMode(State, mVoxelZoom.tZoomMode.Pixel);
				State.VoxelViewScale = 1.75f;
				Draw();
				CheckEdges(0);
				State.VoxelViewScale = 1f / 27;
				Draw();
				Check(Grid(0).Items.Cast<mUICommands.tFillRect>().All(R => R.Size.Y == State.ViewportSize.Y ? R.Size.X >= 3 : R.Size.Y >= 3), "Distant views retained dense voxel or substep lines.");
				mVoxelWorkspace.SetZoomMode(State, mVoxelZoom.tZoomMode.Voxel);
				mVoxelNavigation.Frame(State, true);
				Draw();
				var AfterPick = State.Editor.RenderEnv.GetPixel(State.Editor.Canvas, State.Editor.Canvas.Size / 2);
				Check(Pick.Color == AfterPick.Color && Pick.Position == AfterPick.Position && Pick.Depth == AfterPick.Depth && State.Editor.Revision == Revision && State.History.Index == 0 && Source.Cast<tColor>().SequenceEqual(State.Editor.TargetBlock.Cast<tColor>()), "Grid viewing changed picking, source voxels or document history.");
				
				if (Native && aScreenshots != null)
				{
					mVoxelQuadView.Activate(State, 3);
					Draw();
					Directory.CreateDirectory(aScreenshots);
					SDL.GetCurrentRenderOutputSize(aContext.Renderer, out var W, out var H);
					var Target = SDL.CreateTexture(aContext.Renderer, SDL.PixelFormat.ARGB8888, SDL.TextureAccess.Target, W, H);
					
					try
					{
						if (Target == IntPtr.Zero || !SDL.SetRenderTarget(aContext.Renderer, Target)) { throw new Exception(SDL.GetError()); }
						SDL.SetRenderScale(aContext.Renderer, aContext.Scale, aContext.Scale);
						Draw();
						var Surface = SDL.RenderReadPixels(aContext.Renderer, null);
						
						try { Check(Surface != IntPtr.Zero && SDL.SaveBMP(Surface, Path.Combine(aScreenshots, "voxel-axis-grid.bmp")), "Axis raster screenshot failed."); }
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
			Check(Gpu.Statistics.VoxelUploadBytes == Upload && Gpu.Statistics.ValidationReadBytes == 0 && Gpu.Statistics.MetadataReadBytes == 0 && Gpu.BufferReadBytes == Gpu.Statistics.PickReadBytes && Gpu.BufferCopyBytes == 0 && Production.Pixels.Length == 0 && Production.Editor.Canvas.Color.Length == 0, "The normal GPU axis raster performed forbidden transfers or constructed CPU image buffers.");
		}
		finally { Directory.Delete(Folder, true); }
		
		return Checks;
		void Check(tBool Value, tText Message) { if (!Value) { throw new Exception(Message); } Checks++; }
	}
}