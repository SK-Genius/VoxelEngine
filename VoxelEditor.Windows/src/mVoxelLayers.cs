using System;
using System.Collections.Generic;
using System.Linq;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mV3;
using static mVoxelEditorWin;
using static mVoxelRenderer;
using static mVoxelPlaneEditing;

internal static partial class mVoxelLayers
{
	internal sealed class tState
	{
		internal tBool Enabled;
		internal tBool Choose;
		internal tV3 Position;
		internal tV3 Mouse;
		internal tBool Inside;
		internal tShape Shape;
		internal tBool Filled;
		internal tText Width = "1";
		internal readonly tText[] Values = ["0", "0", "0"];
		internal tText Error = "";
		internal tStroke? Stroke;
	}
	internal sealed class tStroke
	{
		internal tInt32 View;
		internal tV3 Start;
		internal tV3 Current;
		internal tV3 Before;
		internal tBool Choose;
		internal tShape Shape;
		internal tInt32 Width;
		internal tBool Filled;
		internal mVoxelEditor.tEditMode Mode;
		internal tColor Color;
		internal HashSet<tV3> Points = new();
	}
	internal static tState State(tWindowState aState) => aState.QuadView.Layers;
	internal static tBool Active(tWindowState aState) => aState.Procedural.Draft == null && mVoxelQuadView.Fixed(aState) && State(aState).Enabled;
	internal static void Sync(tWindowState aState)
	{
		var State = mVoxelLayers.State(aState);
		var Edge = aState.Editor.TargetBlock.GetLength(0);
		State.Position = mV3.Max(V3(-Edge / 2), mV3.Min(V3(Edge - Edge / 2 - 1), State.Position));
		for (var I = 0; I < 3; I++) { State.Values[I] = Component(State.Position, I).ToString(); }
	}
	internal static void Toggle(tWindowState S) => SetMode(S, !State(S).Enabled);

	internal static void SetMode(tWindowState S, tBool Enabled)
	{
		if (S.MeshImport != null || !mVoxelEditorCommands.IsVoxelItem(S) || State(S).Enabled == Enabled) { return; }
		mVoxelEditorFiles.CancelInteraction(S);
		var Layers = State(S);
		Layers.Enabled = Enabled;
		Layers.Choose = false;
		if (!Enabled) { return; }
		if (!mVoxelQuadView.Enabled(S)) { mVoxelQuadView.Toggle(S); }
		if (S.QuadView.Initialized && S.QuadView.Active >= 3) { mVoxelQuadView.Activate(S, 0); }
		Sync(S);
	}
	internal static void Mouse(tWindowState aState, tReal32 aX, tReal32 aY, tV2 aOrigin, tV2 aView, tBool aInside)
	{
		if (!Active(aState)) { return; }
		var State = mVoxelLayers.State(aState);
		State.Inside = aInside;
		var Canvas = aState.Editor.Canvas.Size;
		var Zoom = aState.DisplayZoom;
		var X = (aX - aOrigin.X - (aView.X - Canvas.X * Zoom) / 2) / Zoom - .5;
		var Y = Canvas.Y - .5 - (aY - aOrigin.Y - (aView.Y - Canvas.Y * Zoom) / 2) / Zoom;
		var Axis = mVoxelPlaneEditing.Axis(aState.QuadView.Active);
		State.Mouse = mVoxelPlaneRaster.Cell(aState.Editor.RenderEnv.Camera, Canvas, X, Y, aState.Editor.ViewCenter, Axis, Component(State.Position, Axis));
	}
	internal static tBool Begin(tWindowState aState)
	{
		if (!Active(aState) || !mVoxelLayers.State(aState).Inside) { return false; }
		var State = mVoxelLayers.State(aState);
		var Choose = State.Choose;
		var Width = 1;
		if (!Choose && State.Shape is tShape.Brush or tShape.Line && aState.Editor.EditMode != mVoxelEditor.tEditMode.Pick && (!int.TryParse(State.Width, out Width) || Width < 1 || Width > 33 || Width % 2 == 0)) { State.Error = "Brush width: odd number from 1 to 33."; return false; }
		State.Error = "";
		
		if (!Choose && aState.Editor.EditMode == mVoxelEditor.tEditMode.Pick)
		{
			var Color = mVoxelPlaneRaster.Sample(aState.Editor.TargetBlock, mVoxelSelection.HasSelection(aState) ? mVoxelSelection.Model(aState).Selected : null, State.Mouse);
			if (!Color.IsEmpty()) { aState.Editor.SelectedColor = Color; }
			return false;
		}
		
		State.Stroke = new() { View = aState.QuadView.Active, Start = State.Mouse, Current = State.Mouse, Before = State.Position, Choose = Choose, Shape = State.Shape, Width = Width, Filled = State.Filled, Mode = aState.Editor.EditMode, Color = aState.Editor.SelectedColor };
		
		if (!Choose && State.Shape == tShape.Fill)
		{
			var Model = mVoxelSelection.Model(aState);
			State.Stroke.Points = Flood(Model.SelectedCount > 0 ? Model.Selected : Model.Original, aState.QuadView.Active, State.Mouse);
		}
		
		Motion(aState);
		return true;
	}
	internal static void Motion(tWindowState aState)
	{
		var State = mVoxelLayers.State(aState);
		if (State.Stroke is not { } Stroke || !State.Inside) { return; }
		var Previous = Stroke.Current;
		Stroke.Current = State.Mouse;
		
		if (Stroke.Choose)
		{
			State.Position = With(State.Mouse, mVoxelPlaneEditing.Axis(Stroke.View), Component(Stroke.Before, mVoxelPlaneEditing.Axis(Stroke.View)));
			Sync(aState);
		}
		else if (Stroke.Shape != tShape.Fill)
		{
			var Points = mVoxelPlaneEditing.Points(Stroke.View, Component(Stroke.Before, mVoxelPlaneEditing.Axis(Stroke.View)), Stroke.Shape == tShape.Brush ? Previous : Stroke.Start, Stroke.Current, Stroke.Shape, Stroke.Width, Stroke.Filled, aState.Editor.TargetBlock.GetLength(0));
			if (Stroke.Shape != tShape.Brush) { Stroke.Points.Clear(); }
			Stroke.Points.UnionWith(Points);
		}
	}
	internal static void End(tWindowState aState, tBool aCommit)
	{
		var State = mVoxelLayers.State(aState);
		var Stroke = State.Stroke;
		State.Stroke = null;
		if (Stroke == null) { return; }
		if (Stroke.Choose) { if (!aCommit) { State.Position = Stroke.Before; Sync(aState); } return; }
		if (!aCommit || Stroke.Points.Count == 0) { return; }
		mVoxelHistory.Begin(aState);
		var Model = mVoxelSelection.Model(aState);
		Model.Paint(Stroke.Points, Stroke.Mode == mVoxelEditor.tEditMode.Erase ? default : Stroke.Color, Stroke.Mode == mVoxelEditor.tEditMode.Build);
		mVoxelSelection.Changed(aState);
		mVoxelHistory.Commit(aState);
		mVoxelDocuments.Capture(aState);
	}
	internal static unsafe void Render(tWindowState aState, mUIContext.tUIContext aContext, tV2 aCanvas, tV2 aView)
	{
		ref var Editor = ref aState.Editor;
		var Output = V2(Math.Max(1, (int)Math.Round(aView.X * aContext.Scale)), Math.Max(1, (int)Math.Round(aView.Y * aContext.Scale)));
		var Position = mVoxelQuadView.Bounds(aState.QuadView, aState.QuadView.Active).Position + V2(mVoxelEditorLayout.Left(aState), cTabHeight + mVoxelQuadView.Header);
		var Origin = V2((int)Math.Round(Position.X * aContext.Scale), (int)Math.Round(Position.Y * aContext.Scale));
		var Gpu = Editor.RenderEnv.Renderer as mGpuResidentRenderer.tRenderer;
		
		if (aState.Texture == IntPtr.Zero || aState.TextureSize != Output || aState.GpuSurface != (Gpu != null))
		{
			if (aState.Texture != IntPtr.Zero) { SDL.DestroyTexture(aState.Texture); }
			aState.Texture = SDL.CreateTexture(aContext.Renderer, SDL.PixelFormat.ARGB8888, Gpu == null ? SDL.TextureAccess.Streaming : SDL.TextureAccess.Static, Output.X, Output.Y);
			if (aState.Texture == IntPtr.Zero) { throw new InvalidOperationException(SDL.GetError()); }
			SDL.SetTextureScaleMode(aState.Texture, SDL.ScaleMode.Nearest);
			aState.TextureSize = Output;
			aState.GpuSurface = Gpu != null;
		}
		
		Editor.Canvas = CreateSprite(aCanvas, Gpu == null);
		Editor.Shadow = CreateShadow(V2(), V2(), Editor.Shadow.Mode);
		var State = mVoxelLayers.State(aState);
		var Axis = mVoxelPlaneEditing.Axis(aState.QuadView.Active);
		var Edge = Editor.TargetBlock.GetLength(0);
		if (!State.Position.IsInRange(V3(-Edge / 2), V3(Edge - Edge / 2 - 1))) { Sync(aState); }
		var Plane = Component(State.Position, Axis);
		var Selection = mVoxelSelection.HasSelection(aState) ? mVoxelSelection.Model(aState).Selected : null;
		
		if (Gpu != null)
		{
			SDL.FlushRenderer(aContext.Renderer);
			var Texture = (tNat32)SDL.GetNumberProperty(SDL.GetTextureProperties(aState.Texture), SDL.Props.TextureOpenGLTextureNumber, 0);
			if (Texture == 0) { throw new NotSupportedException("The layer view requires an OpenGL UI texture."); }
			Gpu.Begin(Editor.RenderEnv.Camera, Editor.RenderEnv.LightDirection, aCanvas, V2(), V2(), V3(), tShadowMode.Off);
			var Original = Gpu.GetAsset(Editor.TargetBlock, mVoxelSelection.RenderRevision(aState));
			var Selected = Selection == null ? null : Gpu.GetAsset(Selection, mVoxelSelection.RenderRevision(aState));
			Gpu.RenderLayers(Texture, Original, Selected, Output, aView, Origin, aState.DisplayZoom, Editor.ViewCenter, Axis, Plane, CustomColors(Editor.TargetBlock), mVoxelLightingUI.Packed(aState.Settings.BackgroundColor));
			aState.Pixels = [];
			return;
		}
		
		aState.Pixels = new tInt32[Output.X * Output.Y];
		for (var Y = 0; Y < Output.Y; Y++) for (var X = 0; X < Output.X; X++) { aState.Pixels[Y * Output.X + X] = mVoxelPlaneRaster.Pixel(Editor.TargetBlock, Selection, Editor.RenderEnv.Camera, aCanvas, aState.DisplayZoom, aView, Output, Origin, Editor.ViewCenter, Axis, Plane, X, Y, mVoxelLightingUI.Packed(aState.Settings.BackgroundColor)); }
		
		for (var Y = 0; Y < aCanvas.Y; Y++) for (var X = 0; X < aCanvas.X; X++)
		{
			var P = mVoxelPlaneRaster.Cell(Editor.RenderEnv.Camera, aCanvas, X, Y, Editor.ViewCenter, Axis, Plane);
			Editor.Canvas.Color[X, Y] = mVoxelPlaneRaster.Sample(Editor.TargetBlock, Selection, P);
			Editor.Canvas.Deep[X, Y] = Editor.Canvas.Color[X, Y].IsEmpty() ? short.MaxValue : (tInt16)(((P - Editor.ViewCenter) * Editor.RenderEnv.Camera.M).Z + Editor.RenderEnv.Camera.DepthOffset);
			Editor.Canvas.PosBits[X, Y] = (tNat8)((((P.X - Editor.ViewCenter.X) & 3) << 4) | (((P.Y - Editor.ViewCenter.Y) & 3) << 2) | ((P.Z - Editor.ViewCenter.Z) & 3));
		}
		
		fixed (tInt32* Pixels = aState.Pixels) { if (!SDL.UpdateTexture(aState.Texture, IntPtr.Zero, (IntPtr)Pixels, Output.X * 4)) { throw new InvalidOperationException(SDL.GetError()); } }
	}
}