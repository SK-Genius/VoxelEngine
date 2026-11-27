using System;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using static mV3;
using static mVoxelEditorWin;

internal static partial class mVoxelSceneEditor
{
	internal static tLinked? VisibleAsset(tSceneState aScene, mVoxelEnvironment.tInstance aInstance)
	{
		if (FullAsset(aScene, aInstance) is not { } Linked)
		{
			return null;
		}
		
		if (aScene.ShowAll)
		{
			return Linked;
		}
		
		var Limit = aScene.BaseHeight + aScene.Metrics.RoomHeight - aInstance.Position[2];
		var Box = AssetBounds(Linked, mVoxelEnvironment.Orientation(aInstance));
		
		if (Box.Min.Z >= Limit)
		{
			return null;
		}
		
		if (Linked.Group != null) { return Linked; }
		
		if (Box.Max.Z <= Limit)
		{
			return Linked;
		}
		
		if (Linked.HeightCuts.TryGetValue((Limit, mVoxelEnvironment.Orientation(aInstance)), out var Cached))
		{
			return Cached;
		}
		
		var Voxels = mVoxelRenderer.CloneVoxels(Linked.Voxels);
		var N = Voxels.GetLength(0);
		var Orientation = mVoxelEnvironment.Orientation(aInstance);

		for (var X = 0; X < N; X++)
		{
			for (var Y = 0; Y < N; Y++)
			{
				for (var Z = 0; Z < N; Z++)
				{
					if (mVoxelOrientation.Point(V3(X, Y, Z), Orientation, V3(N)).Z >= Limit)
					{
						Voxels[X, Y, Z] = default;
					}
				}
			}
		}

		// Keep recent floor cuts reusable without retaining every typed height.
		if (Linked.HeightCuts.Count >= 2)
		{
			Linked.HeightCuts.Remove(Linked.HeightCuts.Keys.First());
		}
		
		var Result = new tLinked
		{
			Asset = Linked.Asset,
			Modified = Linked.Modified,
			Voxels = Voxels,
		};
		
		Result.RenderSource = Linked;
		Linked.HeightCuts.Add((Limit, mVoxelEnvironment.Orientation(aInstance)), Result);
		return Result;
	}

	internal static void SetBaseHeight(tWindowState aState, tInt32 aHeight)
	{
		if (aHeight is < -999000 or > 999000)
		{
			aState.Scene!.Error = "Base height: -999000 to 999000 voxels.";
			return;
		}
		
		mVoxelEditorFiles.CancelInteraction(aState, false);
		mVoxelNavigation.EndPan(aState);
		var Scene = aState.Scene!;
		Scene.Center += V3(0, 0, aHeight - Scene.BaseHeight);
		Scene.BaseHeight = aHeight;
		Scene.BaseHeightText = aHeight.ToString();
		Scene.Z = aHeight.ToString();
		Scene.FloorNumberText = FloorNumber(Scene).ToString();
		Scene.ViewFloor = FloorNumber(Scene);
		Scene.Selected = -1;
		Scene.Error = "";
	}

	internal static void ApplyBaseHeight(tWindowState aState)
	{
		if (tInt32.TryParse(aState.Scene!.BaseHeightText, out var Height))
		{
			SetBaseHeight(aState, Height);
		}
		else
		{
			aState.Scene.Error = "Base height must be a whole number of voxels.";
		}
	}

	internal static void StepFloor(tWindowState aState, tInt32 aDirection)
	{
		var Scene = aState.Scene!;
		var Number = FloorNumber(Scene);

		if (aDirection < 0 && Scene.BaseHeight > FloorHeight(Scene, Number))
		{
			SetFloorNumber(aState, Number);
		}
		else
		{
			SetFloorNumber(aState, Number + Math.Sign(aDirection));
		}
	}

	private static tInt32[] FloorLevels(tSceneState aScene) =>
	aScene.Data.FloorHeights is { } Floors ? Floors.Append(0).Distinct().Order().ToArray() : [0];

	internal static tInt32 FloorNumber(tSceneState aScene)
	{
		var Levels = FloorLevels(aScene);
		var Zero = Array.IndexOf(Levels, 0);
		var Index = Array.FindLastIndex(Levels, a => a <= aScene.BaseHeight);

		if (Index < 0)
		{
			var Step = Levels.Length > 1 ? Levels[1] - Levels[0] : aScene.Metrics.StoreyHeight;
			return (tInt32)Math.Floor((aScene.BaseHeight - Levels[0]) / (tReal64)Step) - Zero;
		}

		if (Index == Levels.Length - 1)
		{
			var Step = Levels.Length > 1 ? Levels[^1] - Levels[^2] : aScene.Metrics.StoreyHeight;
			return Index - Zero + (aScene.BaseHeight - Levels[Index]) / Step;
		}

		return Index - Zero;
	}

	internal static tInt64 FloorHeight(tSceneState aScene, tInt32 aNumber)
	{
		var Levels = FloorLevels(aScene);
		var Index = (tInt64)aNumber + Array.IndexOf(Levels, 0);
		
		if (Index < 0)
		{
			return Levels[0] + Index * (Levels.Length > 1 ? Levels[1] - Levels[0] : aScene.Metrics.StoreyHeight);
		}
		
		if (Index >= Levels.Length)
		{
			return Levels[^1]
			+ (Index - Levels.Length + 1)
			* (Levels.Length > 1 ? Levels[^1] - Levels[^2] : aScene.Metrics.StoreyHeight);
		}
		
		return Levels[(tInt32)Index];
	}

	internal static void SetFloorNumber(tWindowState aState, tInt32 aNumber)
	{
		var Height = FloorHeight(aState.Scene!, aNumber);
		
		if (Height is < -999000 or > 999000)
		{
			aState.Scene!.Error = "Floor is outside the scene coordinate range.";
			return;
		}
		
		SetBaseHeight(aState, (tInt32)Height);
	}

	internal static void ApplyFloorNumber(tWindowState aState)
	{
		if (tInt32.TryParse(aState.Scene!.FloorNumberText, out var Number))
		{
			SetFloorNumber(aState, Number);
		}
		else
		{
			aState.Scene.Error = "Floor must be an integer.";
		}
	}

	internal static void ToggleFloorCut(tWindowState aState)
	{
		mVoxelEditorFiles.CancelInteraction(aState, false);
		mVoxelNavigation.EndPan(aState);
		var Scene = aState.Scene!;
		Scene.ShowAll = !Scene.ShowAll;
		Scene.Selected = -1;
		
		if (!Scene.ShowAll)
		{
			Scene.Center = V3(Scene.Center.X, Scene.Center.Y, Scene.BaseHeight + Scene.Metrics.RoomHeight / 2);
		}
	}

	private static void DrawFloors(mRef.tRef<tUIPanel> aP, tWindowState aState)
	{
		var Scene = aState.Scene!;
		aP.AddText("FLOOR / BASE HEIGHT", a => a with { Color = new(160, 190, 211) });

		aP.AddListH(
			a => a with { MinSpacing = 4 },
			aRow =>
			{
				if (mVoxelChrome.Button(aRow, aState, "scene-floor-down", mVoxelIcons.tIcon.Left, "Previous floor", "Previous floor | Ctrl+PageDown", aWidth: 28, aHeight: 28))
				{
					StepFloor(aState, -1);
				}
				
				aRow.AddTextInput(
					new("scene-floor-number"),
					ref Scene.FloorNumberText,
					"Floor",
					a =>
					a with
					{
						Length = 108,
						LabelHeight = 0,
						FieldHeight = 25,
					}
				);
				
				if (mVoxelChrome.Button(aRow, aState, "scene-floor-up", mVoxelIcons.tIcon.Right, "Next floor", "Next floor | Ctrl+PageUp", aWidth: 28, aHeight: 28))
				{
					StepFloor(aState, 1);
				}
				
				if (mVoxelChrome.Button(aRow, aState, "scene-floor-apply", mVoxelIcons.tIcon.Check, "Apply floor number", "Apply floor number | Enter", aWidth: 28, aHeight: 28))
				{
					ApplyFloorNumber(aState);
				}
			}
		);

		aP.AddListH(
			a => a with { MinSpacing = 4 },
			aRow =>
			{
				aRow.AddTextInput(
					new("scene-base-height"),
					ref Scene.BaseHeightText,
					"Base height (voxels)",
					a =>
					a with
					{
						Length = 176,
						FieldHeight = 25,
					}
				);
				
				if (mVoxelChrome.Button(aRow, aState, "scene-base-apply", mVoxelIcons.tIcon.Check, "Apply base height", "Apply base height in voxels | Enter", aHeight: 28))
				{
					ApplyBaseHeight(aState);
				}
			}
		);

		if (mVoxelChrome.Button(aP, aState, "scene-floor-cut", mVoxelIcons.tIcon.Layers, "Toggle floor cut", "Show all floors / Cut at the current floor", !Scene.ShowAll, aCaption: Scene.ShowAll ? "All floors" : "Floor cut"))
		{
			ToggleFloorCut(aState);
		}
		
		if (!Scene.ShowAll) { aP.AddText($"Cut from Z={Scene.BaseHeight + Scene.Metrics.RoomHeight} (+{Scene.Metrics.RoomHeight / (tReal64)Scene.Metrics.Meter:g} m)"); }
	}
}