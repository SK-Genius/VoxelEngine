using System;
using System.IO;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using static mV3;
using static mV2;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static partial class mVoxelSceneEditor
{
	internal static tObjectView? View(tSceneState aScene, mVoxelEnvironment.tInstance aItem) =>
	aItem.Yaw == 0 || (aScene.ViewEnvironment.Matrixes?.Length ?? 0) == 0 ? null : ObjectView(aScene.ViewEnvironment, aItem.Yaw);

	private static tBlock WithView(tSceneState aScene, mVoxelEnvironment.tInstance aItem, tBlock aBlock)
	{
		aBlock.View = View(aScene, aItem);
		aBlock.Smoothing &= aScene.ViewEnvironment.SmoothingEnabled;
		return aBlock;
	}

	internal static tV3 RenderCenter(tLinked aLinked, tInt32 aOrientation)
	{
		var Box = AssetBounds(aLinked.RenderSource ?? aLinked, aOrientation);
		var Span = Box.Max - Box.Min;
		return Box.Min + (Span + V3(1 - Span.X % 2, 1 - Span.Y % 2, 1 - Span.Z % 2)) / 2;
	}

	internal static (tV3 Min, tV3 Max) InstanceBounds(tSceneState aScene, mVoxelEnvironment.tInstance aItem, tLinked aLinked)
	{
		var Box = AssetBounds(aLinked, mVoxelEnvironment.Orientation(aItem));
		return View(aScene, aItem) is { } V ? V.Bounds(Box.Min, Box.Max, RenderCenter(aLinked, mVoxelEnvironment.Orientation(aItem))) : Box;
	}

	internal static tBool CanRotateView(tWindowState aState) =>
	aState.Scene is { PlaceMode: false } Scene && !mVoxelGroups.IsGroup(aState.File.Path)
	&& SelectedIndices(Scene).Length == 1 && Scene.Data.Instances[Scene.Selected].Light == null
	&& FullAsset(Scene, Scene.Data.Instances[Scene.Selected]) != null;

	private static mVoxelEnvironment.tInstance RotateGroupPart(tSceneState aScene, mVoxelEnvironment.tInstance aParent, tLinked aGroup, mVoxelEnvironment.tInstance aPart, tLinked aLinked)
	{
		if (View(aScene, aParent) is not { } Rotation) { return aPart; }
		var Pivot = V3(aParent.Position[0], aParent.Position[1], aParent.Position[2]) + RenderCenter(aGroup, mVoxelEnvironment.Orientation(aParent));
		var Center = aPart.Light == null ? RenderCenter(aLinked, mVoxelEnvironment.Orientation(aPart)) : V3();
		var Position = V3(aPart.Position[0], aPart.Position[1], aPart.Position[2]);
		Position = Pivot + Rotation.ToWorld(Position + Center - Pivot) - Center;
		if (Position.Abs().Max() > 1000000) { throw new InvalidDataException("Rotated group position is outside the valid range."); }
		aPart.Position = [Position.X, Position.Y, Position.Z];
		aPart.Yaw = aPart.Light == null ? aParent.Yaw : 0;
		return aPart;
	}

	internal static mVoxelEnvironment.tEnvironment FlattenForView(mVoxelEnvironment.tEnvironment aData, mVoxelGroups.tLibrary aLibrary, tRenderEnv aEnv, mGpuResidentRenderer.tRenderer? aNative)
	{
		aLibrary.Validate(aData);
		if (!aData.Instances.Any(I => I.Yaw != 0 && I.Light == null && aLibrary.Nodes[aData.Assets[I.AssetIndex]].Group != null)) { return aLibrary.Flatten(aData).Data; }
		var Scene = new tSceneState { Data = aData, ViewEnvironment = aEnv };
		
		foreach (var (Id, Node) in aLibrary.Nodes)
		{
			var Linked = new tLinked { Asset = Node.Asset, Modified = Node.Modified, Voxels = Node.Voxels ?? new tColor[0, 0, 0], Group = Node.Group };
			Scene.Linked.Add(Id, Linked);
			if (Node.Group != null) { continue; }
			var Raw = aNative?.GetAsset(Linked.Voxels, Linked.Modified).Bounds(0) ?? AssetBounds(Linked, 0);
			for (var O = 0; O < 96; O++) { Linked.Bounds[O] = mVoxelOrientation.Bounds(Raw.Min, Raw.Max, Linked.Voxels.GetSize(), O); }
		}
		
		foreach (var Linked in Scene.Linked.Values.Where(L => L.Group != null))
		{
			Linked.GroupParts = aLibrary.Expand(Linked.Group!).Select(P => (P.Item, P.Id == null ? LightMarker : Scene.Linked[P.Id], P.Path)).ToArray();
		}
		
		var Result = new mVoxelEnvironment.tEnvironment
		{
			FloorHeights = aData.FloorHeights,
			VoxelsPerMeter = aData.VoxelsPerMeter,
			GridStep = aData.GridStep,
			RoomHeight = aData.RoomHeight,
			StoreyHeight = aData.StoreyHeight,
			Lighting = aData.Lighting,
		};
		
		foreach (var Part in RenderInstances(Scene))
		{
			var Copy = Part.Copy();
			
			if (Part.Light == null)
			{
				var Id = FullAsset(Scene, Part)!.Asset.Id;
				if (!Result.Assets.Contains(Id, StringComparer.OrdinalIgnoreCase)) { Result.Assets.Add(Id); }
				Copy.AssetIndex = Result.Assets.FindIndex(Id.Equals);
			}
			
			Result.Instances.Add(Copy);
		}
		
		return Result;
	}

	internal static void RotateView(tWindowState aState, tInt32 aSteps)
	{
		if (!CanRotateView(aState)) { return; }
		var Scene = aState.Scene!;
		var Item = Scene.Data.Instances[Scene.Selected];
		var Count = 4 * aState.Editor.RenderEnv.Matrixes.GetLength(0);
		var Index = aSteps == 0 ? 0 : ((tInt32)Math.Round(Item.Yaw * Count / 360f) + aSteps) % Count;
		var Yaw = ((Index + Count) % Count) * 360f / Count;
		if (Yaw == Item.Yaw) { return; }
		var Own = mVoxelHistory.Begin(aState);
		Item.Yaw = Yaw;
		Scene.ViewEnvironment = aState.Editor.RenderEnv;
		Scene.ExpandedStamp = null;
		Scene.Lighting = null;
		if (Own) { mVoxelHistory.Commit(aState); }
	}

	private static void DrawRotation(mRef.tRef<tUIPanel> aPanel, tWindowState aState)
	{
		if (mVoxelGroups.IsGroup(aState.File.Path)) { return; }
		if (!CanRotateView(aState)) { aPanel.AddText("Select one scene object for Z rotation."); return; }
		var Yaw = aState.Scene!.Data.Instances[aState.Scene.Selected].Yaw;
		var Step = 90f / aState.Editor.RenderEnv.Matrixes.GetLength(0);
		aPanel.AddText($"ROTATION Z: {Yaw:0.##} deg", a => a with { Color = new(160, 190, 211) });
		
		aPanel.AddListH(
			a => a with { MinSpacing = 4 },
			Row =>
			{
				if (mVoxelChrome.Button(Row, aState, "scene-yaw-left", mVoxelIcons.tIcon.RotateLeft, "Rotate Z left", "Rotate Z left | Ctrl+Shift+Left | Rotate tool: Shift+drag", aCaption: $"-{Step:0.##}")) { RotateView(aState, -1); }
				if (mVoxelChrome.Button(Row, aState, "scene-yaw-right", mVoxelIcons.tIcon.RotateRight, "Rotate Z right", "Rotate Z right | Ctrl+Shift+Right | Rotate tool: Shift+drag", aCaption: $"+{Step:0.##}")) { RotateView(aState, 1); }
				if (mVoxelChrome.Button(Row, aState, "scene-yaw-reset", mVoxelIcons.tIcon.Reset, "Reset Z rotation", "Reset Z rotation to 0 degrees")) { RotateView(aState, 0); }
			}
		);
		
	}

	// Rotated sprites have quantized depth and positions. Pick their actual
	// composited sample rather than guessing an original voxel from that depth.
	private static tInt32 PickRotatedScene(tWindowState aState, mV2.tV2 aPixel)
	{
		var Scene = aState.Scene!;
		var Env = aState.Editor.RenderEnv;
		var Items = RenderInstances(Scene);
		var Canvas = aState.Editor.Canvas;
		
		for (var I = Items.Count - 1; I >= 0; I--)
		{
			var Item = Items[I];
			if (VisibleAsset(Scene, Item) is not { } Linked) { continue; }
			var Render = RenderBlock(Linked, mVoxelEnvironment.Orientation(Item));
			var Block = WithView(Scene, Item, Render.Block);
			var Position = V3(Item.Position[0], Item.Position[1], Item.Position[2]) + Render.Center - Scene.Center;
			var Screen = Position * Env.Camera.M;
			var FullSize = GetSpriteSize(Block.GetSize(), (Block.View?.Local ?? Env.Camera).M);
			var Projection = SpritePlacement(Canvas.Size, FullSize, Screen, Env.Camera);
			var Pixel = Projection.Sample(aPixel, Env.Camera);
			if (!Projection.Visible || !aPixel.IsInRange(Projection.TargetMin, Projection.TargetMax - V2(1))) { continue; }
			tSprite Sprite;
			
			if (Projection.Clip == V2() && Projection.Size == FullSize)
			{
				if (!Env.SpriteBuffer.TryGetValue((Env.Camera.M, Block), out Sprite)) { continue; }
			}
			else if (!Env.SpriteClips.TryGetValue((Env.Camera.M, Block, Projection.Clip, Projection.Size), out Sprite)) { continue; }
			
			foreach (var Transparent in new[] { true, false })
			{
				if (Transparent && ((aPixel.X + aPixel.Y) & 1) != 0) { continue; }
				var Layer = SpriteLayer(Sprite, Transparent);
				if (Layer.Size == V2() || Layer.Color[Pixel.X, Pixel.Y].IsEmpty()) { continue; }
				if (Layer.Deep[Pixel.X, Pixel.Y] + Screen.Z == Canvas.Deep[aPixel.X, aPixel.Y] && Transparent == Canvas.Color[aPixel.X, aPixel.Y].IsTransparent()) { return Scene.ExpandedOwners?[I] ?? I; }
			}
		}
		
		return -1;
	}
}