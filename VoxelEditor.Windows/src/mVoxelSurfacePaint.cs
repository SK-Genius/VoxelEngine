using System;
using System.Collections.Generic;
using System.Numerics;
using static mV2;
using static mV3;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class mVoxelSurfacePaint
{
	internal const tInt32 cMaxDiameter = 256;

	internal sealed class tStroke
	{
		internal required mVoxelSurfacePicker Picker;
		internal required mVoxelEditing.tDocument Model;
		internal required tColor[,,] Grid;
		internal required tColor Ink;
		internal required tCamera Camera;
		internal required tV3 Center;
		internal required tV2 Canvas;
		internal required tV2 Viewport;
		internal required tReal32 Zoom;
		internal required tBool Smoothing;
		internal required tInt32 Diameter;
		internal required tBool Round;
		internal Vector2? Previous;
		internal mVoxelEditing.tSnapshot? Before;
		internal readonly HashSet<tV2> Visited = new();
		internal readonly HashSet<tV3> Points = new();
	}

	internal static tBool Active(tWindowState aState) =>
	mVoxelEditorCommands.IsVoxelItem(aState) && aState.Procedural.Draft == null && aState.MeshImport == null && !aState.QuadView.Layers.Enabled
	&& !mVoxelSelection.IsSelecting(aState) && aState.MouseTools.Mode == mVoxelMouseTools.tMode.Edit
	&& aState.Editor.EditMode == mVoxelEditor.tEditMode.Paint && !aState.MouseTools.PaintShape;

	internal static void Begin(tWindowState aState)
	{
		ref var Editor = ref aState.Editor;
		
		if (Editor.SelectedColor.IsEmpty())
		{
			return;
		}

		var Model = mVoxelSelection.Model(aState);
		var Grid = Model.SelectedCount == 0 ? Model.Original : Model.Selected;
		// Keep the stroke on the same surface when its ink changes transparency.
		var Snapshot = CloneVoxels(Grid);
		var Smoothing = Editor.ShowSmoothing && Editor.RenderEnv.SmoothingEnabled;
		var Camera = Editor.RenderEnv.Camera;
		
		aState.Pointer.PaintStroke = new()
		{
			Picker = new(Snapshot, Camera, Editor.Canvas.Size, Editor.ViewCenter, Smoothing),
			Model = Model,
			Grid = Grid,
			Ink = Editor.SelectedColor,
			Camera = Camera,
			Center = Editor.ViewCenter,
			Canvas = Editor.Canvas.Size,
			Viewport = aState.ViewportSize,
			Zoom = aState.DisplayZoom,
			Smoothing = Smoothing,
			Diameter = aState.MouseTools.PaintDiameter,
			Round = aState.MouseTools.RoundPaint,
		};

		if (aState.Animation is { } Animation)
		{
			Animation.Playing = false;
		}

		Motion(aState);
	}

	internal static void Motion(tWindowState aState)
	{
		if (aState.Pointer.PaintStroke is not { } Stroke)
		{
			return;
		}

		if (!aState.Selection.MouseInside)
		{
			Stroke.Previous = null;
			return;
		}

		ref var Editor = ref aState.Editor;
		var Camera = Editor.RenderEnv.Camera;
		
		if (
			Stroke.Canvas != Editor.Canvas.Size || Stroke.Viewport != aState.ViewportSize || Stroke.Zoom != aState.DisplayZoom
			|| Stroke.Center != Editor.ViewCenter || !Stroke.Camera.M.Equals(Camera.M) || Stroke.Camera.Step != Camera.Step
			|| Stroke.Camera.Samples != Camera.Samples || !SamePattern(Stroke.Camera, Camera)
			|| Stroke.Smoothing != (Editor.ShowSmoothing && Editor.RenderEnv.SmoothingEnabled)
		)
		{
			End(aState, false);
			return;
		}

		Stroke.Camera = Camera;
		var Point = aState.Selection.MouseLocal;
		var Alignment = Stroke.Diameter % 2 == 0 ? -.5f : 0f;
		var EndPoint = new Vector2(MathF.Floor(Point.X) + Alignment, MathF.Floor(Point.Y) + Alignment);
		var Start = Stroke.Previous ?? EndPoint;
		Stroke.Previous = EndPoint;
		
		if (Stroke.Diameter > 1 || Start != EndPoint)
		{
			Sweep(Stroke, Start, EndPoint);
		}
		
		AddHit(Stroke, Editor.MousePos);
	}

	private static tBool SamePattern(tCamera aBefore, tCamera aCurrent)
	{
		if (aBefore.NormalPattern == aCurrent.NormalPattern && aBefore.DeepPattern == aCurrent.DeepPattern)
		{
			return true;
		}

		// Rendering another pane can recreate the active pane's pattern arrays.
		var Size = aBefore.NormalPattern.GetSize();
		
		if (Size != aCurrent.NormalPattern.GetSize())
		{
			return false;
		}

		for (var X = 0; X < Size.X; X++)
		{
			for (var Y = 0; Y < Size.Y; Y++)
			{
				if (aBefore.NormalPattern[X, Y] != aCurrent.NormalPattern[X, Y] || aBefore.DeepPattern[X, Y] != aCurrent.DeepPattern[X, Y])
				{
					return false;
				}
			}
		}

		return true;
	}

	private static void Sweep(tStroke aStroke, Vector2 aStart, Vector2 aEnd)
	{
		var Radius = aStroke.Diameter * .5f;
		var Delta = aEnd - aStart;
		var LengthSquared = Delta.LengthSquared();
		var MinY = Math.Max(0, (tInt32)MathF.Ceiling(MathF.Min(aStart.Y, aEnd.Y) - Radius));
		var MaxY = Math.Min(aStroke.Viewport.Y - 1, (tInt32)MathF.Floor(MathF.Max(aStart.Y, aEnd.Y) + Radius));
		var OffsetX = (aStroke.Viewport.X - aStroke.Canvas.X * aStroke.Zoom) * .5f;
		var OffsetY = (aStroke.Viewport.Y - aStroke.Canvas.Y * aStroke.Zoom) * .5f;

		for (var Y = MinY; Y <= MaxY; Y++)
		{
			// Limit each row to the part of the segment that can touch it.
			var T0 = 0f;
			var T1 = 1f;
			
			if (Delta.Y != 0)
			{
				var A = (Y - Radius - aStart.Y) / Delta.Y;
				var B = (Y + Radius - aStart.Y) / Delta.Y;
				T0 = MathF.Max(0, MathF.Min(A, B));
				T1 = MathF.Min(1, MathF.Max(A, B));
			}

			var X0 = aStart.X + T0 * Delta.X;
			var X1 = aStart.X + T1 * Delta.X;
			var MinX = Math.Max(0, (tInt32)MathF.Ceiling(MathF.Min(X0, X1) - Radius));
			var MaxX = Math.Min(aStroke.Viewport.X - 1, (tInt32)MathF.Floor(MathF.Max(X0, X1) + Radius));
			var PixelY = aStroke.Canvas.Y - 1 - (tInt32)MathF.Floor((Y + .5f - OffsetY) / aStroke.Zoom);

			for (var X = MinX; X <= MaxX; X++)
			{
				if (aStroke.Round)
				{
					var P = new Vector2(X, Y) - aStart;
					var T = LengthSquared == 0 ? 0 : Math.Clamp(Vector2.Dot(P, Delta) / LengthSquared, 0, 1);
					
					if (Vector2.DistanceSquared(P, T * Delta) > Radius * Radius)
					{
						continue;
					}
				}

				var PixelX = (tInt32)MathF.Floor((X + .5f - OffsetX) / aStroke.Zoom);
				AddHit(aStroke, V2(PixelX, PixelY));
			}
		}
	}

	private static void AddHit(tStroke aStroke, tV2 aPixel)
	{
		if (
			!aPixel.IsInRange(V2(), aStroke.Canvas - V2(1)) || !aStroke.Visited.Add(aPixel)
			|| !aStroke.Picker.TryPick(aPixel, out var Point)
		)
		{
			return;
		}

		var Size = aStroke.Model.Size;
		var Index = Point + (Size >> 1);
		
		if (Index.IsInRange(V3(), Size - V3(1)) && aStroke.Grid[Index.X, Index.Y, Index.Z] != aStroke.Ink)
		{
			aStroke.Points.Add(Point);
		}
	}

	internal static void Apply(tWindowState aState)
	{
		if (aState.Pointer.PaintStroke is not { } Stroke || Stroke.Points.Count == 0)
		{
			return;
		}

		if (Stroke.Before == null)
		{
			if (!mVoxelHistory.Begin(aState))
			{
				return;
			}

			Stroke.Before = aState.History.Pending!.VoxelSelection;
		}

		if (Stroke.Model.Paint(Stroke.Points, Stroke.Ink).Change != mVoxelEditing.tChange.None)
		{
			mVoxelSelection.Changed(aState);
		}

		Stroke.Points.Clear();
	}

	internal static void End(tWindowState aState, tBool aCommit)
	{
		if (aCommit)
		{
			Motion(aState);
			Apply(aState);
		}

		var Stroke = aState.Pointer.PaintStroke;
		aState.Pointer.PaintStroke = null;
		
		if (Stroke?.Before is not { } Before)
		{
			return;
		}

		if (aCommit)
		{
			mVoxelHistory.Commit(aState);
			return;
		}

		Stroke.Model.Restore(Before);
		mVoxelHistory.Discard(aState);
		mVoxelSelection.Changed(aState);
		mVoxelAnimationEditor.Store(aState);
	}
}