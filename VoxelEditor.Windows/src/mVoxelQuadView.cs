using System;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mV3;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class mVoxelQuadView
{
	internal const tInt32 Header = 28;
	internal static readonly tText[] Labels = ["Top (XY)", "Front (XZ)", "Right (YZ)", "Free"];

	internal sealed class tPane
	{
		internal tInt32 Direction;
		internal tInt32 Angle;
		internal tInt32 Scale = 1;
		internal tInt32 Zoom = 1;
		internal tInt32 Step = 1;
		internal tCamera Camera;
		internal tBool Reverse;
		internal mVoxelZoom.tZoomMode ZoomMode;
		internal tReal32 ViewScale = 1;
		internal tV3 Center;
		internal tSprite Canvas = CreateSprite(V2(), false);
		internal tShadow Shadow = CreateShadow(V2(), V2());
		internal IntPtr Texture;
		internal tV2 TextureSize;
		internal tBool GpuSurface;
		internal tInt32[] Pixels = [];
	}

	internal sealed class tState : IDisposable
	{
		internal tBool Initialized;
		internal tInt32 Active = 3;
		internal tV2 Extent;
		internal readonly tPane[] Panes = [new(), new(), new(), new()];
		internal readonly mVoxelLayers.tState Layers = new();
		public void Dispose()
		{
			foreach (var Pane in Panes)
			{
				if (Pane.Texture != IntPtr.Zero) { SDL.DestroyTexture(Pane.Texture); Pane.Texture = IntPtr.Zero; }
			}
			
			Initialized = false;
		}
	}

	internal static tBool Enabled(tWindowState aState) => aState.Settings.QuadView && mVoxelEditorCommands.IsVoxelItem(aState);
	internal static tBool Fixed(tWindowState aState) => Enabled(aState) && aState.QuadView.Active != 3;
	internal static tText Label(tState aQuad, tInt32 aIndex) => aQuad.Panes[aIndex].Reverse
	? aIndex switch { 0 => "Bottom (XY)", 1 => "Back (XZ)", 2 => "Left (YZ)", _ => Labels[aIndex] } : Labels[aIndex];

	internal static (tV2 Position, tV2 Size) Bounds(tState aQuad, tInt32 aIndex)
	{
		var Column = aIndex is 2 or 3 ? 1 : 0;
		var Row = aIndex is 1 or 2 ? 1 : 0;
		var Width = Math.Max(1, (aQuad.Extent.X - 4) / 2);
		var Height = Math.Max(1, (aQuad.Extent.Y - 4) / 2);
		var X = Column * (Width + 4);
		var Y = Row * (Height + 4);
		return (V2(X, Y), V2(Math.Max(1, Column == 0 ? Width : aQuad.Extent.X - X), Math.Max(1, Row == 0 ? Height : aQuad.Extent.Y - Y)));
	}

	internal static tV2 InputSize(tWindowState aState, tV2 aSingleSize) => Enabled(aState)
	? ContentSize(aState.QuadView, aState.QuadView.Active) : aSingleSize;

	internal static tV2 ContentSize(tState aQuad, tInt32 aIndex)
	{
		var Size = Bounds(aQuad, aIndex).Size;
		return V2(Size.X, Math.Max(1, Size.Y - Header));
	}

	internal static void Toggle(tWindowState aState)
	{
		if (!mVoxelEditorCommands.IsVoxelItem(aState)) { return; }
		mVoxelEditorFiles.CancelInteraction(aState);
		mVoxelZoomUI.EndSmooth(aState);
		if (Enabled(aState) && aState.QuadView.Initialized) { Activate(aState, 3); }
		aState.Settings.QuadView = !aState.Settings.QuadView;
		if (!aState.Settings.QuadView) { aState.QuadView.Layers.Enabled = false; }
		aState.Editor.MousePos = V2(-1);
		if (aState.QuadView.Extent.X > 0) { Layout(aState, aState.QuadView.Extent); }
	}

	internal static void Layout(tWindowState aState, tV2 aExtent)
	{
		var Quad = aState.QuadView;
		Quad.Extent = aExtent;
		
		if (!Enabled(aState))
		{
			if (Quad.Initialized && Quad.Active != 3) { Activate(aState, 3); }
			aState.ViewportSize = aExtent;
			return;
		}
		
		if (!Quad.Initialized)
		{
			Quad.Initialized = true;
			Quad.Active = 3;
			Store(aState);
			
			for (var I = 0; I < 3; I++)
			{
				var Pane = Quad.Panes[I];
				Pane.Direction = Quad.Panes[3].Direction;
				Pane.Angle = Quad.Panes[3].Angle;
				Pane.Scale = Quad.Panes[3].Scale;
				Pane.Zoom = Quad.Panes[3].Zoom;
				Pane.ZoomMode = Quad.Panes[3].ZoomMode;
				Pane.ViewScale = Quad.Panes[3].ViewScale;
				Pane.Center = Quad.Panes[3].Center;
			}
			
			for (var I = 0; I < 4; I++)
			{
				Load(aState, I);
				aState.ViewportSize = ContentSize(Quad, I);
				LockCamera(aState);
				mVoxelNavigation.Frame(aState, true);
				Store(aState, false);
			}
			
			// Use the most restrictive orthographic fit, so all three views start
			// at one scale while the free view retains its independent fit.
			var Fit = Quad.Panes.Take(3).MinBy(P => P.Scale * P.Zoom * P.ViewScale)!;
			foreach (var Pane in Quad.Panes.Take(3)) { CopyAxisView(Fit.Scale, Fit.Zoom, Fit.ViewScale, Fit.ZoomMode, Fit.Center, Pane); }
			
			Load(aState, 3);
		}
		
		aState.ViewportSize = ContentSize(Quad, Quad.Active);
	}

	// Frame ownership moves between the window and its inactive panes. The active
	// pane is rendered last, so the resident GPU frame always serves its picking.
	internal static void Store(tWindowState aState, tBool aSynchronizeAxes = true)
	{
		if (aSynchronizeAxes) { SynchronizeAxes(aState); }
		var Pane = aState.QuadView.Panes[aState.QuadView.Active];
		var Editor = aState.Editor;
		Pane.Direction = Editor.RenderEnv.Dir;
		Pane.Angle = Editor.RenderEnv.Angle;
		Pane.Scale = Editor.RenderEnv.PatternScale;
		Pane.Zoom = Editor.Zoom;
		Pane.Step = Editor.RenderEnv.Camera.Step;
		Pane.Camera = Editor.RenderEnv.Camera;
		Pane.ZoomMode = Editor.ZoomMode;
		Pane.ViewScale = aState.VoxelViewScale;
		Pane.Center = Editor.ViewCenter;
		Pane.Canvas = Editor.Canvas;
		Pane.Shadow = Editor.Shadow;
		Pane.Texture = aState.Texture;
		Pane.TextureSize = aState.TextureSize;
		Pane.GpuSurface = aState.GpuSurface;
		Pane.Pixels = aState.Pixels;
		aState.Texture = IntPtr.Zero;
		aState.TextureSize = V2();
		aState.Pixels = [];
	}

	private static void CopyAxisView(tInt32 aScale, tInt32 aZoom, tReal32 aViewScale, mVoxelZoom.tZoomMode aMode, tV3 aCenter, tPane aPane)
	{
		aPane.Scale = aScale;
		aPane.Zoom = aZoom;
		aPane.ViewScale = aViewScale;
		aPane.ZoomMode = aMode;
		aPane.Center = aCenter;
	}

	internal static void SynchronizeAxes(tWindowState aState)
	{
		if (!aState.QuadView.Initialized || !Fixed(aState)) { return; }
		foreach (var Pane in aState.QuadView.Panes.Take(3)) { CopyAxisView(aState.Editor.RenderEnv.PatternScale, aState.Editor.Zoom, aState.VoxelViewScale, aState.Editor.ZoomMode, aState.Editor.ViewCenter, Pane); }
	}

	internal static void Detach(tWindowState aState)
	{
		if (aState.QuadView.Initialized) { Store(aState); }
	}

	internal static void Load(tWindowState aState, tInt32 aIndex)
	{
		var Quad = aState.QuadView;
		Quad.Active = aIndex;
		var Pane = Quad.Panes[aIndex];
		ref var Editor = ref aState.Editor;
		Editor.RenderEnv.Dir = Pane.Direction;
		Editor.RenderEnv.Angle = Pane.Angle;
		if (Editor.RenderEnv.PatternScale != Pane.Scale) { Editor.RenderEnv._SetScale(Pane.Scale); }
		Editor.RenderEnv._Update();
		Editor.RenderEnv.Camera.PixelStep = Pane.Step;
		Editor.Zoom = Pane.Zoom;
		Editor.ZoomMode = Pane.ZoomMode;
		aState.VoxelViewScale = Pane.ViewScale;
		Editor.ViewCenter = Pane.Center;
		Editor.Canvas = Pane.Canvas;
		var ShadowMode = Editor.Shadow.Mode;
		Editor.Shadow = Pane.Shadow;
		Editor.Shadow.Mode = ShadowMode;
		if (aState.Texture != IntPtr.Zero && aState.Texture != Pane.Texture) { SDL.DestroyTexture(aState.Texture); }
		aState.Texture = Pane.Texture;
		aState.TextureSize = Pane.TextureSize;
		aState.GpuSurface = Pane.GpuSurface;
		aState.Pixels = Pane.Pixels;
		Pane.Texture = IntPtr.Zero;
		Pane.Pixels = [];
	}

	internal static void Activate(tWindowState aState, tInt32 aIndex)
	{
		if (aState.QuadView.Active == aIndex) { return; }
		Store(aState);
		Load(aState, aIndex);
		aState.Editor.MousePos = V2(-1);
	}

	internal static void ClearSoftwareFrames(tState aQuad)
	{
		foreach (var Pane in aQuad.Panes)
		{
			Pane.Canvas = CreateSprite(Pane.Canvas.Size, false);
			Pane.Shadow = CreateShadow(V2(), V2());
			Pane.Pixels = [];
		}
	}

	internal static void SetZoomMode(tWindowState aState, mVoxelZoom.tZoomMode aMode)
	{
		var Quad = aState.QuadView;
		if (!Quad.Initialized) { return; }
		
		for (var I = 0; I < 4; I++)
		{
			var Pane = Quad.Panes[I];
			
			if (I == Quad.Active)
			{
				Pane.Scale = aState.Editor.RenderEnv.PatternScale;
				Pane.Zoom = aState.Editor.Zoom;
				Pane.ViewScale = aState.VoxelViewScale;
			}
			else if (Pane.ZoomMode != aMode)
			{
				var Total = Pane.Zoom * Pane.ViewScale * Pane.Scale;
				Pane.Zoom = 1;
				Pane.Scale = aMode == mVoxelZoom.tZoomMode.Pixel ? 1 : Math.Clamp((tInt32)Total, 1, 36);
				Pane.ViewScale = aMode == mVoxelZoom.tZoomMode.Pixel ? Total : MathF.Min(1, Total);
			}
			
			Pane.ZoomMode = aMode;
		}
		
		SynchronizeAxes(aState);
	}

	internal readonly record struct tViewSettings(tInt32 Direction, tInt32 Angle, tInt32 Scale, tInt32 Zoom, tReal32 ViewScale, mVoxelZoom.tZoomMode Mode);

	internal static tViewSettings[]? CaptureViewSettings(tWindowState aState) =>
	aState.QuadView.Initialized
	? aState.QuadView.Panes.Select(P => new tViewSettings(P.Direction, P.Angle, P.Scale, P.Zoom, P.ViewScale, P.ZoomMode)).ToArray()
	: null;

	internal static void RestoreViewSettings(tWindowState aState, tViewSettings[]? aViews, tBool aPatternChanged)
	{
		if (aViews == null) { return; }

		for (var I = 0; I < aViews.Length; I++)
		{
			var Pane = aState.QuadView.Panes[I];
			var View = aViews[I];
			CopyAxisView(View.Scale, View.Zoom, View.ViewScale, View.Mode, Pane.Center, Pane);

			if (aPatternChanged)
			{
				Pane.Direction = View.Direction;
				Pane.Angle = View.Angle;
			}
		}
	}

	internal static void PatternChanged(tWindowState aState, tInt32 aDirections, tInt32 aAngles)
	{
		if (!aState.QuadView.Initialized) { return; }
		
		for (var I = 0; I < 4; I++)
		{
			var Pane = aState.QuadView.Panes[I];
			
			if (I == aState.QuadView.Active) { Pane.Direction = aState.Editor.RenderEnv.Dir; Pane.Angle = aState.Editor.RenderEnv.Angle; }
			else
			{
				Pane.Direction = (tInt32)Math.Round(Pane.Direction / (tReal64)aDirections * aState.Editor.RenderEnv.Matrixes.GetLength(0));
				Pane.Angle = (tInt32)Math.Round(Pane.Angle / (tReal64)Math.Max(1, aAngles - 1) * (aState.Editor.RenderEnv.Matrixes.GetLength(1) - 1));
			}
		}
	}

	internal static void LockCamera(tWindowState aState)
	{
		if (!Fixed(aState)) { return; }
		ref var Env = ref aState.Editor.RenderEnv;
		Env.Dir = 0;
		Env.Angle = 0;
		var Reverse = aState.QuadView.Panes[aState.QuadView.Active].Reverse;
		if (aState.QuadView.Active == 0 && Reverse) { Env.Angle = Env.Matrixes.GetLength(1) - 1; }
		
		if (aState.QuadView.Active != 0)
		{
			for (var A = 0; A < Env.Matrixes.GetLength(1); A++)
			{
				var M = Env.Matrixes[0, A];
				if (M.Y.X == 0 && M.Y.Y == 0 && M.Y.Z > 0) { Env.Angle = A; break; }
			}
			
			if (aState.QuadView.Active == 2)
			{
				for (var D = 0; D < 4; D++)
				{
					Env.Dir = D * Env.Matrixes.GetLength(0);
					Env._Update();
					if (Env.Camera.M.Z.X < 0 && Env.Camera.M.Z.Y == 0) { break; }
				}
			}
			
			if (Reverse) { Env.Dir += 2 * Env.Matrixes.GetLength(0); }
		}
		
		Env._Update();
	}

	internal static tBool Locate(tWindowState aState, tReal32 aX, tReal32 aY, mUIContext.tUIContext aContext, out tV2 aOrigin, out tV2 aSize)
	{
		var Quad = aState.QuadView;
		var Found = -1;
		
		for (var I = 0; I < 4; I++)
		{
			var (Position, Size) = Bounds(Quad, I);
			if (aX >= mVoxelEditorLayout.Left(aState) + Position.X && aY >= cTabHeight + Position.Y + Header && aX < mVoxelEditorLayout.Left(aState) + Position.X + Size.X && aY < cTabHeight + Position.Y + Size.Y) { Found = I; break; }
		}
		
		var Locked = aState.Pointer.Kind != mVoxelPointer.tKind.None || aState.HeldScaling.HasValue;
		
		if (Found >= 0 && Found != Quad.Active && !Locked)
		{
			Activate(aState, Found);
			aState.ViewportSize = ContentSize(Quad, Found);
			RenderFrame(aState, aContext, aState.ViewportSize);
		}
		
		aOrigin = Bounds(Quad, Quad.Active).Position + V2(mVoxelEditorLayout.Left(aState), cTabHeight + Header);
		aSize = ContentSize(Quad, Quad.Active);
		return Found == Quad.Active;
	}

	internal static void Render(tWindowState aState, mUIContext.tUIContext aContext, tV2 aExtent)
	{
		if (!Enabled(aState))
		{
			RenderFrame(aState, aContext, aExtent);
			mVoxelPixelPresentation.Filter(aState, aContext, 4);
			return;
		}
		
		var Start = System.Diagnostics.Stopwatch.GetTimestamp();
		var Quad = aState.QuadView;
		var Active = Quad.Active;
		var Mouse = aState.Editor.MousePos;
		mVoxelZoomUI.Normalize(aState);
		Store(aState);
		
		foreach (var Index in Enumerable.Range(0, 4).Where(I => I != Active).Append(Active))
		{
			Load(aState, Index);
			aState.Editor.MousePos = Index == Active ? Mouse : V2(-1);
			aState.ViewportSize = ContentSize(Quad, Index);
			RenderFrame(aState, aContext, aState.ViewportSize);
			mVoxelPixelPresentation.Filter(aState, aContext, Index);
			if (Index != Active) { Store(aState, false); }
		}
		
		aState.RenderMilliseconds = System.Diagnostics.Stopwatch.GetElapsedTime(Start).TotalMilliseconds;
	}

	internal static void FrameAll(tWindowState S)
	{
		if (!S.QuadView.Initialized) { return; }
		var Active = S.QuadView.Active;
		Store(S);
		
		for (var I = 0; I < 4; I++)
		{
			Load(S, I);
			S.ViewportSize = ContentSize(S.QuadView, I);
			LockCamera(S);
			mVoxelNavigation.Frame(S, true);
			Store(S, false);
		}
		
		var Fit = S.QuadView.Panes.Take(3).MinBy(P => P.Scale * P.Zoom * P.ViewScale)!;
		foreach (var Pane in S.QuadView.Panes.Take(3)) { CopyAxisView(Fit.Scale, Fit.Zoom, Fit.ViewScale, Fit.ZoomMode, Fit.Center, Pane); }
		Load(S, Active);
		S.ViewportSize = ContentSize(S.QuadView, Active);
	}

	internal static void Draw(mRef.tRef<tUIPanel> aRoot, tWindowState aState, tV2 aExtent)
	{
		var Root = aRoot.RequireOpenPanel();
		using var View = new mRef.tRef<tUIPanel>(Root with { Draw = new((mVoxelEditorLayout.Left(aState), cTabHeight), (aExtent.X, aExtent.Y), new("viewport"), [new mUICommands.tFillRect(default, (aExtent.X, aExtent.Y), new((tNat8)aState.Settings.BackgroundColor.X, (tNat8)aState.Settings.BackgroundColor.Y, (tNat8)aState.Settings.BackgroundColor.Z))]), IsRoot = false, Size = default });
		var Metrics = mVoxelMetrics.Read(aState.File.AssetsDirectory);
		
		for (var I = 0; I < 4; I++)
		{
			var (Position, Size) = Bounds(aState.QuadView, I);
			var Current = I == aState.QuadView.Active;
			var Pane = aState.QuadView.Panes[I];
			var Canvas = Current ? aState.Editor.Canvas : Pane.Canvas;
			var Texture = aState.FilteredViews[I].Visible(Current ? aState.Texture : Pane.Texture);
			var Zoom = Current ? aState.DisplayZoom : Pane.Zoom * Pane.ViewScale * Pane.Step;
			var W = Canvas.Size.X * Zoom;
			var H = Canvas.Size.Y * Zoom;
			if (I < 3 && aState.Procedural.Draft == null && aState.QuadView.Layers.Enabled) { W = Size.X; H = Size.Y - Header; }
			var Camera = Current ? aState.Editor.RenderEnv.Camera : Pane.Camera;
			var Center = Current ? aState.Editor.ViewCenter : Pane.Center;
			var ContentSize = V2(Size.X, Math.Max(1, Size.Y - Header));
			View.Set(mUI.AddElementDraw(View.RequireOpenPanel(), new((Position.X, Position.Y + Header), (ContentSize.X, ContentSize.Y), new("voxel-view-" + I), [new mUICommands.tDrawTexture(((Size.X - W) / 2, (Size.Y - Header - H) / 2), (W, H), Texture, FlipVertical: true), ..mVoxelAxisGrid.Overlay(I, Camera, Canvas.Size, Zoom, ContentSize, Center, aState.Editor.TargetBlock.GetSize(), Metrics, aState.Settings.GridColor), ..mVoxelSelection.Overlay(aState, Camera, Canvas.Size, Zoom, ContentSize, Center, I), ..mVoxelMeshGizmo.Overlay(aState, Camera, Canvas.Size, Zoom, ContentSize, Center, I), ..mVoxelShapeGizmo.Overlay(aState, Camera, Canvas.Size, Zoom, ContentSize, Center, I), ..mVoxelLayers.Overlay(aState, I, Camera, Canvas.Size, Zoom, ContentSize, Center)])));
			var Parent = View.RequireOpenPanel();
			using var Title = new mRef.tRef<tUIPanel>(Parent with { Draw = new((Position.X, Position.Y), (Size.X, Header), new("voxel-view-title-" + I), [new mUICommands.tFillRect(default, (Size.X, Header), Current ? new(25, 102, 145) : new(35, 46, 57))]), IsRoot = false, Size = default });
			
			if (I == 3) { Title.AddText(aState.QuadView.Layers.Enabled ? "Free / Preview" : Labels[I]); }
			else if (Title.AddButton(new("voxel-view-side-" + I), Label(aState.QuadView, I) + (aState.QuadView.Layers.Enabled ? " / " + "XYZ"[mVoxelPlaneEditing.Axis(I)] + "=" + mVoxelPlaneEditing.Component(aState.QuadView.Layers.Position, mVoxelPlaneEditing.Axis(I)) : "") + " <>", Style => Style with { PaddingX = 4, PaddingY = 1 }))
			{
				mVoxelEditorFiles.CancelInteraction(aState);
				Activate(aState, I);
				Pane.Reverse = !Pane.Reverse;
			}
			
			var Result = Title.RequireOpenPanel();
			View.Set(mUI.AddElementDraw(Parent with { State = Result.State, AutomationRequests = Result.AutomationRequests, FocusOrderCurrent = Result.FocusOrderCurrent }, Result.Draw));
		}
		
		var Done = View.RequireOpenPanel();
		aRoot.Set(mUI.AddElementDraw(Root with { State = Done.State, AutomationRequests = Done.AutomationRequests, FocusOrderCurrent = Done.FocusOrderCurrent }, Done.Draw));
	}
}