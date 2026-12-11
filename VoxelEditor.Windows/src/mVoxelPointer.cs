using System;
using static mEvents;
using static mVoxelEditorWin;

internal static class mVoxelPointer
{
	internal enum tKind
	{
		None,
		SelectObjects,
		PlaceObjects,
		Zoom,
		Pan,
		RotateView,
		RotateLight,
		VoxelAction,
		SurfacePaint,
		VoxelSelection,
		MeshTransform,
		ShapeTransform,
		VoxelLayer,
		MoveObjects,
		RotateObjects,
	}

	internal sealed class tPointer
	{
		internal tKind Kind;
		internal mVoxelMouseBindings.tBinding? ToolsBefore;
		internal tNat8 Button;
		internal (tReal32 X, tReal32 Y) Start;
		internal mV2.tV2 StartPixel;
		internal (tReal32 X, tReal32 Y) LastRotation;
		internal (tReal32 X, tReal32 Y) FineMotion;
		internal tInt32 Direction;
		internal tInt32 Angle;
		internal mV3.tV3 PanCenter;
		internal tReal32 LightDirection;
		internal tReal32 LightHeight;
		internal mV3.tV3 Light;
		internal tInt32 Hit;
		internal tBool ToggleSelection;
		internal tBool Moved;
		internal tKeys EditKey;
		internal mVoxelZoomUI.tScaling? Scaling;
		internal tInt32 ZoomSteps;
		internal mVoxelSurfacePaint.tStroke? PaintStroke;
	}

	internal static void Down(tWindowState aState, tNat8 aButton, tReal32 aX, tReal32 aY)
	{
		if (aState.Pointer.Kind != tKind.None) { return; }
		
		if (aState.Procedural.Draft != null && aButton == 1)
		{
			if (mVoxelShapeGizmo.Begin(aState)) { aState.Pointer.Kind = tKind.ShapeTransform; aState.Pointer.Button = aButton; }
			return;
		}
		
		if (!mVoxelMouseBindings.Begin(aState, aButton)) { return; }
		
		try { Start(aState, aButton, aX, aY); }
		finally { if (aState.Pointer.Kind == tKind.None) { mVoxelMouseBindings.End(aState); } }
	}

	private static void Start(tWindowState aState, tNat8 aButton, tReal32 aX, tReal32 aY)
	{
		var P = aState.Pointer;
		var Mode = aState.MouseTools.Mode;
		P.Button = aButton;
		P.Start = (aX, aY);
		P.StartPixel = aState.Editor.MousePos;
		P.Moved = false;
		P.Direction = aState.Editor.RenderEnv.Dir;
		P.Angle = aState.Editor.RenderEnv.Angle;
		P.Hit = -1;
		P.ToggleSelection = aState.Scene != null && aState.ControlDown;

		if (aState.Scene != null)
		{
			if (Mode == mVoxelMouseTools.tMode.Place && !P.ToggleSelection) { P.Kind = tKind.PlaceObjects; return; }
			var Missing = mVoxelMissingAssets.Hit(aState, aX - mVoxelEditorLayout.Left(aState), aY - cTabHeight);
			P.Hit = Missing >= 0 ? Missing : mVoxelSceneEditor.Pick(aState, P.StartPixel);
			
			if (Mode is mVoxelMouseTools.tMode.Move or mVoxelMouseTools.tMode.Rotate)
			{
				P.Kind = P.Hit < 0 ? tKind.SelectObjects : Mode == mVoxelMouseTools.tMode.Move ? tKind.MoveObjects : tKind.RotateObjects;
				P.LastRotation = P.Start;
				P.FineMotion = default;
				return;
			}

			if (P.ToggleSelection || Mode == mVoxelMouseTools.tMode.Edit) { P.Kind = tKind.SelectObjects; return; }
		}

		if (Mode == mVoxelMouseTools.tMode.Pan)
		{
			P.Kind = tKind.Pan;
			P.PanCenter = mVoxelNavigation.Center(aState);
			if (aState.Scene != null) { P.Scaling = mVoxelZoomUI.Capture(aState); }
			mVoxelNavigation.BeginPan(aState);
			return;
		}
		
		if (Mode == mVoxelMouseTools.tMode.Orbit) { if (!mVoxelQuadView.Fixed(aState)) { P.Kind = tKind.RotateView; } return; }
		if (Mode == mVoxelMouseTools.tMode.Zoom) { P.Kind = tKind.Zoom; P.Scaling = mVoxelZoomUI.Capture(aState); P.ZoomSteps = 0; return; }
		
		if (Mode == mVoxelMouseTools.tMode.Light)
		{
			P.Kind = tKind.RotateLight;
			P.LightDirection = aState.LightDirection;
			P.LightHeight = aState.LightHeight;
			P.Light = aState.Editor.RenderEnv.LightDirection;
			return;
		}
		
		if (aState.Procedural.Draft != null) { return; }
		if (aState.MeshImport != null) { if (mVoxelMeshGizmo.Begin(aState)) { P.Kind = tKind.MeshTransform; } return; }
		if (mVoxelSelection.IsSelecting(aState)) { if (mVoxelSelection.Begin(aState)) { P.Kind = tKind.VoxelSelection; } return; }
		
		if (aState.QuadView.Layers.Enabled)
		{
			var Origin = mVoxelEditorLayout.Origin(aState) + mVoxelQuadView.Bounds(aState.QuadView, aState.QuadView.Active).Position + mV2.V2(0, mVoxelQuadView.Header);
			mVoxelLayers.Mouse(aState, aX, aY, Origin, mVoxelQuadView.ContentSize(aState.QuadView, aState.QuadView.Active), true);
			if (mVoxelLayers.Begin(aState)) { P.Kind = tKind.VoxelLayer; }
			return;
		}
		
		if (mVoxelSurfacePaint.Active(aState))
		{
			P.Kind = tKind.SurfacePaint;
			mVoxelSurfacePaint.Begin(aState);
			return;
		}

		P.Kind = tKind.VoxelAction;
		if (aState.Editor.EditMode == mVoxelEditor.tEditMode.Pick) { mVoxelEditorCommands.Sample(aState, false); return; }
		aState.Editor.Keys = (aState.MouseTools.Ellipse ? tKeys.Alt : tKeys.None) | (aState.MouseTools.Square ? tKeys.Shift : tKeys.None);
		P.EditKey = aState.Editor.EditMode == mVoxelEditor.tEditMode.Erase ? tKeys.MouseRight : tKeys.MouseLeft;
		Update(aState, new tKeyDown(P.EditKey));
	}

	internal static void Motion(tWindowState aState, tReal32 aX, tReal32 aY)
	{
		var P = aState.Pointer;
		
		if (P.Kind == tKind.SurfacePaint)
		{
			mVoxelSurfacePaint.Motion(aState);
			return;
		}

		if (P.Kind == tKind.ShapeTransform) { mVoxelShapeGizmo.Motion(aState); }
		if (P.Kind == tKind.MeshTransform) { mVoxelMeshGizmo.Motion(aState); }
		if (P.Kind == tKind.VoxelSelection) { mVoxelSelection.Motion(aState); }
		if (P.Kind == tKind.VoxelLayer) { mVoxelLayers.Motion(aState); }
		var DX = aX - P.Start.X;
		var DY = aY - P.Start.Y;
		P.Moved |= Math.Abs(DX) + Math.Abs(DY) > 4;
		
		if (!P.Moved)
		{
			return;
		}

		switch (P.Kind)
		{
			case tKind.Pan:
			mVoxelNavigation.Pan(aState);
			break;
			case tKind.RotateView:
			aState.Editor.RenderEnv.Dir = P.Direction + (tInt32)(DX / 12);
			aState.Editor.RenderEnv.Angle = P.Angle + (tInt32)(DY / 18);
			break;
			case tKind.RotateLight:
			aState.LightDirection = P.LightDirection + DX / 444;
			aState.LightHeight = Math.Clamp(P.LightHeight - DY / 324, -1, 1);
			SetLight(aState, aCommit: false);
			break;
			case tKind.Zoom:
			var Steps = (tInt32)(-DY / 24);
			if (Steps != P.ZoomSteps) { Update(aState, new tMouseScroll(Steps - P.ZoomSteps)); P.ZoomSteps = Steps; }
			break;
			case tKind.MoveObjects:
			mVoxelSceneEditor.BeginObjectDrag(aState, P.Hit, P.StartPixel);
			mVoxelSceneEditor.Drag(aState);
			break;
			case tKind.RotateObjects:
			mVoxelSceneEditor.BeginObjectDrag(aState, P.Hit, P.StartPixel);

			if (aState.ShiftDown && mVoxelSceneEditor.CanRotateView(aState))
			{
				P.FineMotion.X += aX - P.LastRotation.X;
				P.FineMotion.Y += aY - P.LastRotation.Y;
			}

			P.LastRotation = (aX, aY);
			mVoxelSceneEditor.RotateDrag(aState, (tInt32)((DX - P.FineMotion.X) / 40), (tInt32)((DY - P.FineMotion.Y) / 40), (tInt32)(P.FineMotion.X / 12));
			break;
		}
	}

	internal static tBool MoveWheel(tWindowState aState, tReal32 aAmount)
	{
		if (aState.Scene is not { } Scene || aState.MouseTools.Mode != mVoxelMouseTools.tMode.Move) { return false; }
		var P = aState.Pointer;
		if (P.Kind is not (tKind.None or tKind.MoveObjects) || P.Kind == tKind.None && Scene.Selected < 0) { return true; }
		ref var Remainder = ref aState.MouseTools.HeightWheelRemainder;
		Remainder += aAmount;
		var Steps = (tInt32)Remainder;
		Remainder -= Steps;
		if (Steps == 0) { return true; }
		if (P.Kind == tKind.MoveObjects) { mVoxelSceneEditor.BeginObjectDrag(aState, P.Hit, P.StartPixel); }
		mVoxelSceneEditor.MoveHeight(aState, Steps);
		return true;
	}

	internal static void Up(tWindowState aState, tNat8 aButton, tBool aInside, tNat8 aClicks)
	{
		var P = aState.Pointer;
		
		if (P.Kind == tKind.None || P.Button != aButton)
		{
			return;
		}
		
		var Kind = P.Kind;
		
		if (Kind == tKind.SurfacePaint)
		{
			mVoxelSurfacePaint.End(aState, aInside);
			Reset(aState);
			return;
		}

		if (Kind == tKind.ShapeTransform) { mVoxelShapeGizmo.End(aState, aInside); Reset(aState); return; }
		if (Kind == tKind.MeshTransform) { mVoxelMeshImport.End(aState, aInside); Reset(aState); return; }
		if (Kind == tKind.RotateLight && P.Moved) { CommitLightDirection(aState); }
		if (Kind == tKind.VoxelLayer) { mVoxelLayers.End(aState, aInside); Reset(aState); return; }
		if (Kind == tKind.VoxelSelection) { mVoxelSelection.End(aState, aInside); Reset(aState); return; }
		
		if (!aInside && Kind is tKind.VoxelAction or tKind.MoveObjects or tKind.RotateObjects or tKind.PlaceObjects)
		{
			Cancel(aState);
			return;
		}
		
		if (Kind == tKind.VoxelAction && P.EditKey != tKeys.None)
		{
			Update(aState, new tKeyUp(P.EditKey));
			aState.Editor.Keys = tKeys.None;
		}
		
		
		if (Kind == tKind.Pan)
		{
			mVoxelNavigation.EndPan(aState);
		}

		if (aState.Scene is { } Scene)
		{
			var Click = aInside && !P.Moved && !Scene.Dragging;
			mVoxelSceneEditor.EndObjectDrag(aState);
			
			if (aInside && Kind == tKind.PlaceObjects) { mVoxelSceneEditor.Drop(aState, Scene.AssetId, true); }
			else if (Click)
			{
				if (P.ToggleSelection) { mVoxelSceneEditor.ToggleSelection(aState, P.Hit); }
				else if (P.Hit >= 0 && mVoxelMissingAssets.Missing(Scene, Scene.Data.Instances[P.Hit])) { var Index = P.Hit; Reset(aState); mVoxelMissingAssets.Begin(aState, Index); return; }
				else if (aClicks >= 2 && aState.MouseTools.Mode == mVoxelMouseTools.tMode.Edit && P.Hit >= 0 && Scene.Data.Instances[P.Hit].Light == null)
				{
					var Id = Scene.Data.Assets[Scene.Data.Instances[P.Hit].AssetIndex];
					mVoxelSceneEditor.Select(aState, P.Hit);
					Reset(aState);
					mVoxelEditorFiles.OpenAsset(aState, Id);
					return;
				}
				else { mVoxelSceneEditor.Select(aState, P.Hit); }
			}
		}

		Reset(aState);
	}

	internal static void Cancel(tWindowState aState)
	{
		mVoxelSurfacePaint.End(aState, false);
		mVoxelMeshImport.End(aState, false);
		mVoxelShapeGizmo.End(aState, false);
		mVoxelLayers.End(aState, false);
		mVoxelSelection.End(aState, false);
		var P = aState.Pointer;
		if (P.Scaling is { } Scaling) { mVoxelZoomUI.Restore(aState, Scaling); }
		
		if (P.Kind == tKind.Pan)
		{
			mVoxelNavigation.EndPan(aState);
			mVoxelNavigation.Center(aState, P.PanCenter);
		}
		
		if (P.Kind == tKind.RotateView)
		{
			aState.Editor.RenderEnv.Dir = P.Direction;
			aState.Editor.RenderEnv.Angle = P.Angle;
		}
		
		if (P.Kind == tKind.RotateLight)
		{
			aState.LightDirection = P.LightDirection;
			aState.LightHeight = P.LightHeight;
			aState.Editor.RenderEnv._SetLightDirection(P.Light);
		}
		
		if (aState.Scene is { Dragging: true })
		{
			mVoxelSceneEditor.CancelDrag(aState);
		}
		
		if (P.Kind == tKind.VoxelAction)
		{
			aState.Editor.Keys = tKeys.None;
			aState.Editor.SelectedAxis = mVoxelRenderer.tAxis._;
		}
		
		
		Reset(aState);
	}

	internal static void Finish(tWindowState aState)
	{
		mVoxelSurfacePaint.End(aState, false);
		mVoxelMeshImport.End(aState, false);
		mVoxelShapeGizmo.End(aState, false);
		mVoxelLayers.End(aState, false);
		mVoxelSelection.End(aState, false);
		var P = aState.Pointer;
		if (P.Kind == tKind.RotateLight && P.Moved) { CommitLightDirection(aState); }
		
		if (aState.Scene is { Dragging: true })
		{
			mVoxelSceneEditor.EndObjectDrag(aState);
		}
		
		mVoxelNavigation.EndPan(aState);
		
		if (P.Kind == tKind.VoxelAction)
		{
			aState.Editor.Keys = tKeys.None;
			aState.Editor.SelectedAxis = mVoxelRenderer.tAxis._;
		}
		
		
		Reset(aState);
	}

	private static void Reset(tWindowState S)
	{
		mVoxelMouseBindings.End(S);
		var aPointer = S.Pointer;
		aPointer.Kind = tKind.None;
		aPointer.EditKey = tKeys.None;
		aPointer.Scaling = null;
	}
}