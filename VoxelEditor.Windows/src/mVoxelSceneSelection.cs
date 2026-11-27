using System;
using System.Collections.Generic;
using System.Linq;
using static mV3;
using static mVoxelEditorWin;

internal static partial class mVoxelSceneEditor
{
	internal static tInt32[] SelectedIndices(tSceneState aScene)
	{
		if (aScene.Selected < 0 || aScene.Selected >= aScene.Data.Instances.Count)
		{
			aScene.Selection.Clear();
			return [];
		}
		
		aScene.Selection.RemoveWhere(a => a < 0 || a >= aScene.Data.Instances.Count);
		
		if (!aScene.Selection.Contains(aScene.Selected))
		{
			aScene.Selection.Clear();
			aScene.Selection.Add(aScene.Selected);
		}
		
		return aScene.Selection.Order().ToArray();
	}

	internal static void ToggleSelection(tWindowState aState, tInt32 aIndex)
	{
		var Scene = aState.Scene!;
		SelectedIndices(Scene);
		
		if (aIndex < 0)
		{
			return;
		}
		
		if (!Scene.Selection.Remove(aIndex))
		{
			Scene.Selection.Add(aIndex);
		}
		
		Select(
			aState,
			Scene.Selection.Contains(aIndex) ? aIndex : Scene.Selection.DefaultIfEmpty(-1).Max(),
			aKeepSelection: true,
			aKeepPlacement: aState.MouseTools.Mode == mVoxelMouseTools.tMode.Place
		);
	}

	internal static void BeginObjectDrag(tWindowState aState, tInt32 aIndex, mV2.tV2 aStartPixel)
	{
		var Scene = aState.Scene!;
		
		if (Scene.Dragging || aIndex < 0 || aIndex >= Scene.Data.Instances.Count)
		{
			return;
		}

		Scene.PlaceMode = false;
		
		if (!SelectedIndices(Scene).Contains(aIndex))
		{
			Select(aState, aIndex);
		}
		else
		{
			Select(aState, aIndex, aKeepSelection: true);
		}

		var P = Scene.Data.Instances[aIndex].Position;
		Scene.DragOrigin = V3(P[0], P[1], P[2]);
		Scene.DragHeight = 0;
		Scene.DragRotation = default;
		Scene.DragStart = Plane(aState, aStartPixel, P[2], out var Start) ? Start : null;
		Scene.Dragging = true;
		Scene.DragSource = aIndex;
		Scene.DragRevision = aState.Editor.Revision;
		Scene.DragItems.Clear();
		
		foreach (var I in SelectedIndices(Scene))
		{
			Scene.DragItems.Add(I, Scene.Data.Instances[I].Copy());
		}
		
		mVoxelHistory.Begin(aState);
	}

	internal static void TurnSelection(tWindowState aState, tInt32 aAxis, tInt32 aTurns)
	{
		if (aTurns % 4 != 0)
		{
			TransformSelection(aState, a => mVoxelOrientation.Turn(a, aAxis, aTurns));
		}
	}

	internal static void ReflectSelection(tWindowState aState, tBool aWorldX) => ReflectSelection(aState, aWorldX ? 0 : 1);

	internal static void ReflectSelection(tWindowState aState, tInt32 aAxis) =>
	TransformSelection(aState, a => mVoxelOrientation.Mirror(a, aAxis));

	internal static void TurnAxis(tWindowState aState, tInt32 aAxis, tInt32 aTurns)
	{
		var Scene = aState.Scene!;
		
		if (!Scene.PlaceMode && SelectedIndices(Scene).Length > 0)
		{
			if (aAxis == 2) { RotateSelected(aState, aTurns); }
			else { TurnSelection(aState, aAxis, aTurns); }
			
			return;
		}
		
		SetPlacementOrientation(Scene, mVoxelOrientation.Turn(PlacementOrientation(Scene), aAxis, aTurns));
	}

	internal static void MirrorAxis(tWindowState aState, tInt32 aAxis)
	{
		var Scene = aState.Scene!;
		if (aAxis < 2) { Mirror(aState, aAxis == 0); return; }
		
		if (!Scene.PlaceMode && SelectedIndices(Scene).Length > 0)
		{
			ReflectSelection(aState, aAxis);
			
			return;
		}
		
		SetPlacementOrientation(Scene, mVoxelOrientation.Mirror(PlacementOrientation(Scene), aAxis));
	}

	private static tInt32 PlacementOrientation(tSceneState aScene) => aScene.Rotation | (aScene.MirrorX ? 4 : 0) | (aScene.MirrorY ? 8 : 0) | (aScene.Tilt << 4);

	private static void SetPlacementOrientation(tSceneState aScene, tInt32 aOrientation)
	{
		aScene.Rotation = aOrientation & 3;
		aScene.Tilt = aOrientation >> 4;
		aScene.MirrorX = (aOrientation & 4) != 0;
		aScene.MirrorY = (aOrientation & 8) != 0;
	}

	private static void TransformSelection(tWindowState aState, Func<tInt32, tInt32> aTransform)
	{
		var Scene = aState.Scene!;
		var Indices = SelectedIndices(Scene);
		
		if (Indices.Length == 0)
		{
			return;
		}
		
		var Record = mVoxelHistory.Begin(aState);

		foreach (var I in Indices)
		{
			var Item = Scene.Data.Instances[I];
			
			if (Item.Light != null)
			{
				continue;
			}
			
			var Linked = FullAsset(Scene, Item);
			var Old = mVoxelEnvironment.Orientation(Item);
			var Next = aTransform(Old);
			
			var OldShift =
			Linked == null ? V3() : ModuleShift(Linked, Item.Rotation, Item.MirrorX, Item.MirrorY, Item.Tilt);
			
			Item.Rotation = Next & 3;
			Item.Tilt = Next >> 4;
			Item.MirrorX = (Next & 4) != 0;
			Item.MirrorY = (Next & 8) != 0;
			
			var Shift =
			Linked == null ? V3() : ModuleShift(Linked, Item.Rotation, Item.MirrorX, Item.MirrorY, Item.Tilt);
			
			Item.Position =
			[
				Item.Position[0] + OldShift.X - Shift.X,
				Item.Position[1] + OldShift.Y - Shift.Y,
				Item.Position[2] + OldShift.Z - Shift.Z,
			];
		}

		Select(aState, Scene.Selected, aReveal: false, aKeepSelection: true);
		
		if (Record)
		{
			mVoxelHistory.Commit(aState);
		}
	}

	internal static void RotateDrag(tWindowState aState, tInt32 aYaw, tInt32 aPitch, tInt32 aFineSteps)
	{
		var Scene = aState.Scene!;
		
		if (!Scene.Dragging || Scene.DragRotation == (aYaw, aPitch, aFineSteps))
		{
			return;
		}
		
		foreach (var (I, Item) in Scene.DragItems)
		{
			Scene.Data.Instances[I] = Item.Copy();
		}
		
		Scene.DragRotation = (aYaw, aPitch, aFineSteps);
		TurnSelection(aState, 2, aYaw);
		var (Axis, Sign) = mVoxelNavigation.PitchAxis(aState);
		TurnSelection(aState, Axis, aPitch * Sign);
		// Turning the local camera rotates the rendered object in the opposite direction.
		if (aFineSteps != 0) { RotateView(aState, -aFineSteps); }
		Select(aState, Scene.Selected, aReveal: false, aKeepSelection: true);
	}

	internal static void EndObjectDrag(tWindowState aState)
	{
		if (aState.Scene is not { Dragging: true } Scene)
		{
			return;
		}
		
		Scene.Dragging = false;
		mVoxelHistory.Commit(aState);
		Scene.DragItems.Clear();
	}

	internal static void FocusPoint(tWindowState aState)
	{
		var Scene = aState.Scene!;
		var Editor = aState.Editor;
		var Pixel = Editor.RenderEnv.GetPixel(Editor.Canvas, Editor.MousePos);

		if (Pixel.Depth != tInt16.MaxValue && !Pixel.Color.IsEmpty())
		{
			Scene.Center += Editor.RenderEnv.To3D(Editor.Canvas, Editor.MousePos);
			Scene.NeedsFit = false;
		}
		else if (Plane(aState, Editor.MousePos, Scene.BaseHeight, out var Point))
		{
			Scene.Center = Point;
			Scene.NeedsFit = false;
		}
	}

	internal static (tV3 Min, tV3 Max)[] SelectionBoxes(tSceneState aScene)
	{
		var Boxes = new List<(tV3 Min, tV3 Max)>();

		foreach (var I in SelectedIndices(aScene))
		{
			var Item = aScene.Data.Instances[I];
			
			if (VisibleAsset(aScene, Item) is not { } Linked)
			{
				continue;
			}
			
			if (Linked.Group != null)
			{
				var Min = V3(tInt32.MaxValue);
				var Max = V3(tInt32.MinValue);
				var Instances = RenderInstances(aScene);
				
				for (var J = 0; J < Instances.Count; J++)
				{
					if (aScene.ExpandedOwners?[J] != I || VisibleAsset(aScene, Instances[J]) is not { } Part) { continue; }
					var Child = Instances[J];
					var Bounds = InstanceBounds(aScene, Child, Part);
					var Pos = V3(Child.Position[0], Child.Position[1], Child.Position[2]);
					Min = mV3.Min(Min, Pos + Bounds.Min);
					Max = mV3.Max(Max, Pos + Bounds.Max);
				}
				
				if (Min.X != tInt32.MaxValue) { Boxes.Add((Min, Max)); }
				continue;
			}
			
			var B = InstanceBounds(aScene, Item, Linked);
			var P = V3(Item.Position[0], Item.Position[1], Item.Position[2]);
			Boxes.Add((P + B.Min, P + B.Max));
		}

		return Boxes.ToArray();
	}
}