using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using static mV2;
using static mV3;
using static mVoxelEditing;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static partial class mVoxelSelection
{
	internal enum tTool { None, Select, Deselect, Move, Scale, Shear, Transform }
	internal sealed class tState
	{
		internal tDocument? Model;
		internal tTool Tool;
		internal tShape Shape;
		internal tBool FrontOnly;
		internal tBool MultiPlane;
		internal tBool Intersection;
		internal tCombine Combine;
		internal tText Radius = "1";
		internal readonly Dictionary<tPlane, HashSet<tV3>> Masks = new();
		internal tStroke? Stroke;
		internal tTransform? Transform;
		internal Vector2 MouseLocal;
		internal tBool MouseInside;
		internal tText Error = "";
	}
	internal sealed class tStroke
	{
		internal tTool Operation;
		internal tPlane Plane;
		internal tV3 Start;
		internal tV3 Current;
		internal tV2 ScreenStart;
		internal tV2 ScreenCurrent;
		internal readonly HashSet<tV3> Candidates = new();
		internal Vector3 Translation;
		internal Matrix4x4 Linear = Matrix4x4.Identity;
	}

	internal static tBool HasSelection(tWindowState aState) => aState.Scene == null && aState.Selection.Model?.SelectedCount > 0;
	internal static tBool IsSelecting(tWindowState aState) => aState.Procedural.Draft == null && aState.Selection.Tool != tTool.None && mVoxelEditorCommands.IsVoxelItem(aState);
	internal static tDocument Model(tWindowState aState)
	{
		if (aState.Selection.Model is not { } Model || !ReferenceEquals(Model.Original, aState.Editor.TargetBlock)) { aState.Selection.Model = new(aState.Editor.TargetBlock); }
		return aState.Selection.Model;
	}
	internal static tColor[,,] Merged(tWindowState aState) => HasSelection(aState) ? Model(aState).Merge() : aState.Editor.TargetBlock;
	internal static tInt64 RenderRevision(tWindowState aState) => (aState.Editor.Revision << 32) ^ (aState.Selection.Model?.Version ?? 0);

	internal static void Changed(tWindowState aState)
	{
		if (aState.Selection.Model is { } Model) { aState.Editor.TargetBlock = Model.Original; }
		aState.Editor.RenderEnv.SpriteBuffer.Clear();
		aState.Editor.RenderEnv.SpriteClips.Clear();
		aState.Editor.RenderEnv.ShadowBuffer.Clear();
		mVoxelDocuments.Capture(aState);
	}

	internal static void SelectAll(tWindowState aState)
	{
		if (!mVoxelEditorCommands.IsVoxelItem(aState)) { return; }
		Model(aState).SelectAll();
		Changed(aState);
	}
	internal static void Release(tWindowState aState)
	{
		aState.Selection.Masks.Clear();
		if (!HasSelection(aState)) { return; }
		Model(aState).DeselectAll();
		aState.Selection.Masks.Clear();
		Changed(aState);
	}
	internal static void Execute(tWindowState aState, Func<tDocument, tResult> aAction)
	{
		if (!mVoxelEditorCommands.IsVoxelItem(aState)) { return; }
		var State = aState.Selection;
		mVoxelEditorFiles.CancelInteraction(aState, false);
		mVoxelHistory.Begin(aState);
		
		try
		{
			aAction(Model(aState));
			State.Error = "";
			State.Masks.Clear();
			Changed(aState);
			mVoxelHistory.Commit(aState);
			mVoxelDocuments.Capture(aState);
		}
		catch (ArgumentException Error) { State.Error = Error.Message; mVoxelHistory.Discard(aState); }
	}
	internal static void Stamp(tWindowState aState) { if (HasSelection(aState)) { Execute(aState, M => M.Stamp()); } }
	internal static void Delete(tWindowState aState) { if (HasSelection(aState)) { Execute(aState, M => M.DeleteSelection()); } }
	internal static void Tool(tWindowState aState, tTool aTool)
	{
		mVoxelEditorFiles.CancelInteraction(aState);
		aState.Selection.Tool = aTool;
		aState.MouseTools.Mode = mVoxelMouseTools.tMode.Edit;
		if (aTool != tTool.None && !aState.Settings.QuadView) { mVoxelQuadView.Toggle(aState); }
		if (aTool != tTool.None && aState.QuadView.Initialized) { mVoxelQuadView.Activate(aState, aTool == tTool.Transform && aState.QuadView.Active < 3 ? aState.QuadView.Active : 0); }
		aState.Editor.MousePos = V2(-1);
		aState.Mouse = null;
	}

	internal static void ApplyPendingMasks(tWindowState aState)
	{
		var State = aState.Selection;
		if (State.Masks.Count == 0) { return; }
		ApplyMask(aState, CombinedMask(State));
		State.Masks.Clear();
	}

	internal static void ApplyMask(tWindowState aState, IEnumerable<tV3> aPositions)
	{
		var Mode = aState.Selection.Tool == tTool.Deselect ? tCombine.Subtract : aState.Selection.Combine;
		Model(aState).Select(aPositions, Mode);
		Changed(aState);
	}
	internal static HashSet<tV3> CombinedMask(tState aState)
	{
		HashSet<tV3>? Result = null;
		
		foreach (var Mask in aState.Masks.Values)
		{
			if (Result == null) { Result = new(Mask); }
			else if (aState.Intersection) { Result.IntersectWith(Mask); }
			else { Result.UnionWith(Mask); }
		}
		
		return Result ?? [];
	}

	internal static tBool Begin(tWindowState aState)
	{
		if (!IsSelecting(aState) || !mVoxelQuadView.Fixed(aState)) { return false; }
		if (aState.Selection.Tool == tTool.Transform) { return BeginTransform(aState); }
		var Axis = aState.QuadView.Active;
		var State = aState.Selection;
		if (State.Tool is tTool.Move or tTool.Scale or tTool.Shear && !HasSelection(aState)) { return false; }
		if (!Point(aState, out var Start)) { return false; }
		State.Error = "";
		State.Stroke = new() { Operation = State.Tool, Plane = (tPlane)Axis, Start = Start, Current = Start, ScreenStart = aState.Editor.MousePos, ScreenCurrent = aState.Editor.MousePos };
		Motion(aState);
		return true;
	}
	private static tBool Point(tWindowState aState, out tV3 aPoint)
	{
		var Pivot = aState.Selection.Model?.Pivot ?? Vector3.Zero;
		return mVoxelNavigation.Plane(aState, aState.Editor.MousePos, V3((tInt32)Pivot.X, (tInt32)Pivot.Y, (tInt32)Pivot.Z), aState.Editor.ViewCenter, out aPoint);
	}
	internal static void Motion(tWindowState aState)
	{
		if (aState.Selection.Transform != null) { TransformMotion(aState); return; }
		var State = aState.Selection;
		if (State.Stroke is not { } Stroke || aState.Editor.MousePos.X < 0 || !Point(aState, out var Current)) { return; }
		var Previous = Stroke.Current;
		Stroke.Current = Current;
		Stroke.ScreenCurrent = aState.Editor.MousePos;
		
		if (Stroke.Operation is tTool.Select or tTool.Deselect)
		{
			if (!Number(State.Radius, out var Radius) || Radius <= 0) { State.Error = "Brush radius must be positive."; return; }
			var Region = new tRegion(Stroke.Plane, State.Shape, Coordinates(State.Shape == tShape.Brush ? Previous : Stroke.Start, Stroke.Plane), Coordinates(Current, Stroke.Plane), Radius, State.FrontOnly ? tDepth.Front : tDepth.Column, aState.QuadView.Panes[aState.QuadView.Active].Reverse);
			if (State.Shape != tShape.Brush) { Stroke.Candidates.Clear(); }
			Stroke.Candidates.UnionWith(Model(aState).Query(Region));
			State.Error = "";
			return;
		}
		
		var Delta = Current - Stroke.Start;
		var U = Stroke.Plane == tPlane.YZ ? 1 : 0;
		var V = Stroke.Plane == tPlane.XY ? 1 : 2;
		var D = new[] { Delta.X, Delta.Y, Delta.Z };
		
		if (State.Tool == tTool.Move) { Stroke.Translation = new(Delta.X, Delta.Y, Delta.Z); }
		else if (State.Tool == tTool.Scale)
		{
			var Scale = Vector3.One;
			Scale[U] = MathF.Max(.1f, 1 + D[U] / 10f);
			Scale[V] = MathF.Max(.1f, 1 + D[V] / 10f);
			Stroke.Linear = Matrix4x4.CreateScale(Scale);
		}
		else
		{
			Stroke.Linear = Matrix4x4.Identity;
			
			if (Stroke.Plane == tPlane.XY) { Stroke.Linear.M21 = D[0] / 10f; }
			else if (Stroke.Plane == tPlane.XZ) { Stroke.Linear.M31 = D[0] / 10f; }
			else { Stroke.Linear.M32 = D[1] / 10f; }
		}
	}
	internal static void End(tWindowState aState, tBool aApply)
	{
		if (aState.Selection.Transform != null) { EndTransform(aState, aApply); return; }
		var State = aState.Selection;
		if (State.Stroke is not { } Stroke) { return; }
		State.Stroke = null;
		if (!aApply || State.Error.Length > 0) { return; }
		if (Stroke.Operation is not (tTool.Select or tTool.Deselect)) { Execute(aState, M => M.Transform(Stroke.Linear, Stroke.Translation)); return; }
		
		if (State.MultiPlane)
		{
			if (!State.Masks.TryGetValue(Stroke.Plane, out var Mask)) { State.Masks[Stroke.Plane] = Mask = new(); }
			Mask.UnionWith(Stroke.Candidates);
		}
		else { ApplyMask(aState, Stroke.Candidates); }
	}
	internal static tBool Number(tText aText, out tReal32 aValue) => (float.TryParse(aText, NumberStyles.Float, CultureInfo.InvariantCulture, out aValue) || float.TryParse(aText, NumberStyles.Float, CultureInfo.CurrentCulture, out aValue)) && float.IsFinite(aValue);
}