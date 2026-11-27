using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using ImGUI.SDL3;
using static mV2;
using static mV3;
using static mVoxelEditorWin;
using static mVoxelSceneEditor;

internal static class mVoxelMissingAssets
{
	internal readonly record struct tMarker(tInt32 Instance, tText Id, tV3 Min, tV3 Max)
	{
		internal tV3 Center => (Min + Max) / 2;
	}

	internal static tBool Missing(tSceneState aScene, mVoxelEnvironment.tInstance aItem) =>
	aItem.Light == null && !aScene.Linked.ContainsKey(aScene.Data.Assets[aItem.AssetIndex]);

	internal static void Remember(tSceneState aScene)
	{
		foreach (var Item in aScene.Data.Instances)
		{
			if (Item.Light != null) { continue; }
			var Id = aScene.Data.Assets[Item.AssetIndex];
			if (aScene.Linked.TryGetValue(Id, out var Linked) && Linked.Bounds.TryGetValue(mVoxelEnvironment.Orientation(Item), out var Box)) { aScene.KnownBounds[(Id, mVoxelEnvironment.Orientation(Item))] = Box; }
		}
	}

	internal static IEnumerable<tMarker> Markers(tSceneState aScene)
	{
		for (var I = 0; I < aScene.Data.Instances.Count; I++)
		{
			var Item = aScene.Data.Instances[I];
			if (!Missing(aScene, Item)) { continue; }
			var Id = aScene.Data.Assets[Item.AssetIndex];
			var Box = aScene.KnownBounds.GetValueOrDefault((Id, mVoxelEnvironment.Orientation(Item)));
			var Position = V3(Item.Position[0], Item.Position[1], Item.Position[2]);
			var Min = Position + Box.Min;
			var Max = Position + Box.Max;
			if (!aScene.ShowAll && Min.Z >= aScene.BaseHeight + aScene.Metrics.RoomHeight) { continue; }
			if (!aScene.ShowAll) { Max = V3(Max.X, Max.Y, Math.Min(Max.Z, aScene.BaseHeight + aScene.Metrics.RoomHeight - 1)); }
			yield return new(I, Id, Min, Max);
		}
	}

	internal static (tReal32 X, tReal32 Y) Project(tWindowState aState, tV3 aPosition)
	{
		var Camera = aState.Editor.RenderEnv.Camera;
		var Canvas = aState.Editor.Canvas.Size;
		var Zoom = aState.DisplayZoom;
		var Point = aPosition - aState.Scene!.Center;
		var X = (tReal64)Point.X * Camera.M.X.X + (tReal64)Point.Y * Camera.M.X.Y + (tReal64)Point.Z * Camera.M.X.Z;
		var Y = (tReal64)Point.X * Camera.M.Y.X + (tReal64)Point.Y * Camera.M.Y.Y + (tReal64)Point.Z * Camera.M.Y.Z;
		
		return (
			(tReal32)((aState.ViewportSize.X - Canvas.X * Zoom) / 2 + (Canvas.X / 2 + X / Camera.SampleSpacing) * Zoom),
			(tReal32)((aState.ViewportSize.Y - Canvas.Y * Zoom) / 2 + (Canvas.Y - 1 - (Canvas.Y / 2 + Y / Camera.SampleSpacing)) * Zoom)
		);
	}

	// These are SDL UI drawing commands, shared by both renderer modes. No voxel
	// substitute, CPU image, atlas entry, or renderer readback is needed.
	internal static ImmutableArray<mUICommands.tDraw> Overlay(tWindowState aState)
	{
		if (aState.Scene is not { } Scene) { return []; }
		var Draws = ImmutableArray.CreateBuilder<mUICommands.tDraw>();
		
		foreach (var Marker in Markers(Scene))
		{
			var P = Project(aState, Marker.Center);
			if (P.X < -16 || P.Y < -16 || P.X > aState.ViewportSize.X + 16 || P.Y > aState.ViewportSize.Y + 16) { continue; }
			var Triangle = ImmutableArray.CreateBuilder<mUICommands.tDraw>();
			
			for (var Y = 0; Y < 28; Y++)
			{
				var Width = 1 + Y;
				Triangle.Add(new mUICommands.tFillRect((14 - Width / 2f, Y), (Width, 1), new(70, 52, 0)));
				if (Y >= 4 && Y < 26) { Triangle.Add(new mUICommands.tFillRect((17 - Width / 2f, Y), (Math.Max(1, Width - 6), 1), new(255, 210, 40))); }
			}
			
			Triangle.Add(new mUICommands.tFillRect((12, 10), (4, 8), new(48, 40, 0)));
			Triangle.Add(new mUICommands.tFillRect((12, 21), (4, 3), new(48, 40, 0)));
			Draws.Add(new mUICommands.tDrawGroup((P.X - 14, P.Y - 14), (28, 28), new("missing-object-" + Marker.Instance), Triangle.ToImmutable()));
		}
		
		return Draws.ToImmutable();
	}

	internal static tInt32 Hit(tWindowState aState, tReal32 aX, tReal32 aY)
	{
		if (aState.Scene is not { } Scene) { return -1; }
		
		foreach (var Marker in Markers(Scene).Reverse())
		{
			var P = Project(aState, Marker.Center);
			var Y = aY - P.Y + 14;
			if (Y >= 0 && Y < 28 && Math.Abs(aX - P.X) <= (Y + 1) / 2) { return Marker.Instance; }
		}
		
		return -1;
	}

	internal static tInt32 HitPixel(tWindowState aState, tV2 aPixel)
	{
		var Size = aState.Editor.Canvas.Size;
		if (!aPixel.IsInRange(V2(), Size - V2(1))) { return -1; }
		var Zoom = aState.DisplayZoom;
		return Hit(aState, (aState.ViewportSize.X - Size.X * Zoom) / 2 + (aPixel.X + .5f) * Zoom, (aState.ViewportSize.Y - Size.Y * Zoom) / 2 + (Size.Y - 1 - aPixel.Y + .5f) * Zoom);
	}

	internal static void Begin(tWindowState aState, tInt32 aInstance)
	{
		if (aState.Scene is not { } Scene || aInstance < 0 || aInstance >= Scene.Data.Instances.Count || !Missing(Scene, Scene.Data.Instances[aInstance])) { return; }
		mVoxelEditorFiles.Cancel(aState);
		Select(aState, aInstance);
		aState.File.MissingInstance = aInstance;
		aState.File.MissingId = Scene.Data.Assets[Scene.Data.Instances[aInstance].AssetIndex];
		aState.File.MissingAll = false;
		mVoxelEditorFiles.SelectAsset(aState);
	}

	internal static tInt32[] Targets(tWindowState aState)
	{
		if (aState.Scene is not { } Scene || aState.File.MissingInstance < 0) { return []; }
		return Enumerable.Range(0, Scene.Data.Instances.Count).Where(I => (aState.File.MissingAll || I == aState.File.MissingInstance) && Scene.Data.Instances[I].Light == null && Scene.Data.Assets[Scene.Data.Instances[I].AssetIndex].Equals(aState.File.MissingId, StringComparison.OrdinalIgnoreCase)).ToArray();
	}

	internal static void Replace(tWindowState aState, tText aId)
	{
		var Scene = aState.Scene!;
		var Indices = Targets(aState);
		if (Indices.Length == 0) { throw new InvalidDataException("The missing object is no longer in this document."); }
		var Library = new mVoxelGroups.tLibrary(mVoxelAssets.Index(aState.File.AssetsDirectory));
		var RootId = mVoxelGroups.IsGroup(aState.File.Path) && mVoxelAssets.TryParse(aState.File.Path!, out var Root) ? Root.Id : null;
		Library.Validate(new() { Assets = [aId], Instances = [new()] }, RootId);
		var Own = mVoxelHistory.Begin(aState);
		
		try
		{
			var Index = Scene.Data.Assets.FindIndex(Id => Id.Equals(aId, StringComparison.OrdinalIgnoreCase));
			if (Index < 0) { Index = Scene.Data.Assets.Count; Scene.Data.Assets.Add(aId); }
			foreach (var I in Indices) { Scene.Data.Instances[I].AssetIndex = Index; }
			Prune(Scene, aState.File.MissingId);
			Scene.AssetId = aId;
			Reload(aState);
			Select(aState, Indices[0]);
		}
		finally { if (Own) { mVoxelHistory.Commit(aState); } }
	}

	internal static void Remove(tWindowState aState)
	{
		var Scene = aState.Scene!;
		var Indices = Targets(aState);
		if (Indices.Length == 0) { return; }
		var Own = mVoxelHistory.Begin(aState);
		
		try
		{
			foreach (var I in Indices.Reverse()) { Scene.Data.Instances.RemoveAt(I); }
			Prune(Scene, aState.File.MissingId);
			Scene.AssetId = "";
			Select(aState, -1);
			Reload(aState);
		}
		finally { if (Own) { mVoxelHistory.Commit(aState); } }
	}

	private static void Prune(tSceneState aScene, tText aId)
	{
		var Index = aScene.Data.Assets.FindIndex(Id => Id.Equals(aId, StringComparison.OrdinalIgnoreCase));
		if (Index < 0 || aScene.Data.Instances.Any(I => I.Light == null && I.AssetIndex == Index)) { return; }
		aScene.Data.Assets.RemoveAt(Index);
		foreach (var Item in aScene.Data.Instances) { if (Item.AssetIndex > Index) { Item.AssetIndex--; } }
	}
}