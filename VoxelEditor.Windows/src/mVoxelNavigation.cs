using System;
using static mV2;
using static mV3;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class mVoxelNavigation
{
	internal static tV3 Center(tWindowState aState) => aState.Scene?.Center ?? aState.Editor.ViewCenter;

	internal static void Center(tWindowState aState, tV3 aValue)
	{
		if (aState.Scene is { } S)
		{
			S.Center = aValue;
			S.NeedsFit = false;
		}
		else
		{
			aState.Editor.ViewCenter = aValue;
		}
	}

	internal static tBool Plane(tWindowState aState, tV2 aPixel, tV3 aAnchor, tV3 aCenter, out tV3 aPoint) =>
	Plane(aState.Editor.RenderEnv.Camera, aState.Editor.Canvas.Size, aPixel, aAnchor, aCenter, out aPoint);

	internal static tBool Plane(tCamera Camera, tV2 aSize, tV2 aPixel, tV3 aAnchor, tV3 aCenter, out tV3 aPoint)
	{
		
		var Axis = Camera.BackgroundAxis() switch
		{
			tAxis.X => 0,
			tAxis.Y => 1,
			_ => 2,
		};
		
		var First = (Axis + 1) % 3;
		var Second = (Axis + 2) % 3;
		
		static tReal64 C(tV3 aValue, tInt32 aAxis) =>
		aAxis == 0 ? aValue.X
		: aAxis == 1 ? aValue.Y
		: aValue.Z;
		
		var Local = aAnchor - aCenter;
		var Pixel = ScreenToProjection(Camera, aSize, aPixel);
		var M = Camera.M;
		var U = Pixel.X - C(M.X, Axis) * C(Local, Axis);
		var V = Pixel.Y - C(M.Y, Axis) * C(Local, Axis);
		var Det = C(M.X, First) * C(M.Y, Second) - C(M.X, Second) * C(M.Y, First);
		
		if (Det == 0)
		{
			aPoint = default;
			return false;
		}
		
		// Solve the plane before rounding. Rounding an integer ray origin and
		// then its plane intersection accumulated errors at overview transitions.
		var A = (tInt32)Math.Floor((U * C(M.Y, Second) - V * C(M.X, Second)) / Det + .5);
		var B = (tInt32)Math.Floor((V * C(M.X, First) - U * C(M.Y, First)) / Det + .5);
		
		aPoint =
		aCenter
		+ (
			Axis == 0 ? V3(Local.X, A, B)
			: Axis == 1 ? V3(B, Local.Y, A)
			: V3(A, B, Local.Z)
		);
		
		return true;
	}

	internal static void BeginPan(tWindowState aState)
	{
		aState.PanOrigin = Center(aState);
		
		aState.ViewPanning = Plane(
			aState,
			aState.Editor.MousePos,
			aState.PanOrigin,
			aState.PanOrigin,
			out aState.PanStart
		);
		
		if (aState.Scene != null)
		{
			aState.Scene.Panning = aState.ViewPanning;
		}
	}

	internal static void Pan(tWindowState aState)
	{
		if (aState.ViewPanning && Plane(aState, aState.Editor.MousePos, aState.PanOrigin, aState.PanOrigin, out var P))
		{
			Center(aState, aState.PanOrigin + aState.PanStart - P);
		}
	}

	internal static void EndPan(tWindowState aState, tBool aCancel = false)
	{
		if (aCancel && aState.ViewPanning)
		{
			Center(aState, aState.PanOrigin);
		}
		
		aState.ViewPanning = false;
		
		if (aState.Scene != null)
		{
			aState.Scene.Panning = false;
		}
	}

	internal static void ResetPosition(tWindowState aState)
	{
		Center(aState, V3(0, 0, aState.Scene?.BaseHeight ?? 0));
		
		if (aState.Scene is { } Scene)
		{
			Scene.ViewFloor = mVoxelSceneEditor.FloorNumber(Scene);
		}
	}

	internal static void ResetAngle(tWindowState aState)
	{
		aState.Editor.RenderEnv.Dir = aState.Editor.RenderEnv.Matrixes.GetLength(0) / 2;
		aState.Editor.RenderEnv.Angle = (aState.Editor.RenderEnv.Matrixes.GetLength(1) - 1) / 3;
	}

	internal static (tInt32 Axis, tInt32 Sign) PitchAxis(tWindowState aState)
	{
		var X = aState.Editor.RenderEnv.Camera.M.X;
		return Math.Abs(X.X) >= Math.Abs(X.Y) ? (0, Math.Sign(X.X)) : (1, Math.Sign(X.Y));
	}

	internal static void StepGround(tWindowState aState, tInt32 aRight, tInt32 aForward)
	{
		var M = aState.Editor.RenderEnv.Camera.M;
		var Step = mVoxelSceneEditor.Grid(aState);
		var Right = V3(M.X.X, M.X.Y, 0);
		var Forward = V3(-M.X.Y, M.X.X, 0);
		
		if (Forward.X * M.Y.X + Forward.Y * M.Y.Y < 0)
		{
			Forward = -Forward;
		}
		
		var D = Right * aRight + Forward * aForward;
		var Length = Math.Max(1, D.Abs().Max());
		
		Center(
			aState,
			Center(aState)
			+ V3((tInt32)Math.Round(D.X * Step / (tReal64)Length), (tInt32)Math.Round(D.Y * Step / (tReal64)Length), 0)
		);
	}

	internal static void StepViewFloor(tWindowState aState, tInt32 aDirection)
	{
		var Scene = aState.Scene!;
		var Floor = Scene.ViewFloor ?? mVoxelSceneEditor.FloorNumber(Scene);
		
		var Difference =
		mVoxelSceneEditor.FloorHeight(Scene, Floor + aDirection) - mVoxelSceneEditor.FloorHeight(Scene, Floor);
		
		if (Math.Abs((tInt64)Scene.Center.Z + Difference) > 1000000)
		{
			return;
		}
		
		Center(aState, Scene.Center + V3(0, 0, (tInt32)Difference));
		Scene.ViewFloor = Floor + aDirection;
	}

	internal static void Frame(tWindowState aState, tBool aAll = false)
	{
		if (aState.Scene is { } S)
		{
			if (aAll)
			{
				S.NeedsFit = true;
			}
			else
			{
				mVoxelSceneEditor.Focus(aState);
			}
			
			return;
		}
		
		var Voxels = aState.Procedural.Draft?.Preview ?? aState.Editor.TargetBlock;
		var Selected = mVoxelSelection.HasSelection(aState) ? mVoxelSelection.Model(aState).Selected : null;
		var Dimensions = Voxels.GetSize();
		var Min = Dimensions;
		var Max = V3(-1);

		for (var Z = 0; Z < Dimensions.Z; Z++)
		{
			for (var Y = 0; Y < Dimensions.Y; Y++)
			{
				for (var X = 0; X < Dimensions.X; X++)
				{
					if (Voxels[X, Y, Z].IsEmpty() && (Selected == null || Selected[X, Y, Z].IsEmpty()))
					{
						continue;
					}
					
					Min = mV3.Min(Min, V3(X, Y, Z));
					Max = mV3.Max(Max, V3(X, Y, Z));
				}
			}
		}

		if (Max.X < 0)
		{
			Min = V3();
			Max = Dimensions - V3(1);
		}
		
		aState.Editor.ViewCenter = (Min + Max) / 2 - Dimensions / 2;
		aState.Editor.Zoom = 1;
		aState.Editor.RenderEnv._SetScale(1)._Update();
		var Size = GetSpriteSize(Max - Min + V3(1), aState.Editor.RenderEnv.Camera.M);
		
		var Margin = aState.MeshImport != null || aState.Procedural.Draft != null ? 72f : 24f;
		
		aState.VoxelViewScale = MathF.Min(
			mVoxelQuadView.Enabled(aState) ? 36 : 1,
			MathF.Min((aState.ViewportSize.X - Margin) / Size.X, (aState.ViewportSize.Y - Margin) / Size.Y)
		);
		
		if (aState.Editor.ZoomMode == mVoxelZoom.tZoomMode.Voxel)
		{
			mVoxelZoomUI.SetSceneScale(aState, aState.VoxelViewScale, true);
		}
	}
}