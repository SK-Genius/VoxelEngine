using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using static mV3;
using static mVoxelEditorWin;

internal static partial class mVoxelSceneEditor
{
	// The clipboard is an in-memory group with its own asset table and instances.
	// It belongs to the window, so closing or switching documents keeps it intact.
	private static mVoxelEnvironment.tEnvironment SelectionCopy(tSceneState aScene)
	{
		var Result = new mVoxelEnvironment.tEnvironment
		{
			VoxelsPerMeter = aScene.Data.VoxelsPerMeter,
			GridStep = aScene.Data.GridStep,
			RoomHeight = aScene.Data.RoomHeight,
			StoreyHeight = aScene.Data.StoreyHeight,
		};

		foreach (var I in SelectedIndices(aScene))
		{
			var Item = aScene.Data.Instances[I].Copy();

			if (Item.Light == null)
			{
				var Id = aScene.Data.Assets[Item.AssetIndex];
				var Index = Result.Assets.FindIndex(a => a.Equals(Id, StringComparison.OrdinalIgnoreCase));

				if (Index < 0)
				{
					Index = Result.Assets.Count;
					Result.Assets.Add(Id);
				}

				Item.AssetIndex = Index;
			}

			Result.Instances.Add(Item);
		}

		return Result;
	}

	internal static void CopySelection(tWindowState aState)
	{
		if (aState.Scene is not { } Scene) { return; }
		var Copy = SelectionCopy(Scene);
		if (Copy.Instances.Count > 0) { aState.SceneClipboard = Copy; }
	}

	internal static void Paste(tWindowState aState)
	{
		if (aState.Scene != null && aState.SceneClipboard is { } Clipboard)
		{
			InsertCopies(aState, Clipboard, V3());
		}
	}

	private static void InsertCopies(tWindowState aState, mVoxelEnvironment.tEnvironment aCopy, tV3 aOffset)
	{
		if (aCopy.Instances.Count == 0) { return; }
		var Scene = aState.Scene!;

		try
		{
			if (mVoxelGroups.IsGroup(aState.File.Path) && aCopy.Instances.Any(I => I.Yaw != 0)) { throw new InvalidDataException("Reset object perspective rotation before pasting into a voxel group."); }
			var Index = mVoxelAssets.Index(aState.File.AssetsDirectory);
			var Library = Scene.GroupLibrary ??= new(Index);
			Library.Refresh(Index);
			var RootId = mVoxelGroups.IsGroup(aState.File.Path) && mVoxelAssets.TryParse(aState.File.Path!, out var Asset) ? Asset.Id : null;
			Library.Validate(aCopy, RootId);
			var Assets = new List<tText>(Scene.Data.Assets);
			var Copies = new List<mVoxelEnvironment.tInstance>();

			foreach (var Source in aCopy.Instances)
			{
				var Item = Source.Copy();
				Item.Position = [Item.Position[0] + aOffset.X, Item.Position[1] + aOffset.Y, Item.Position[2] + aOffset.Z];

				if (Item.Light == null)
				{
					var Id = aCopy.Assets[Item.AssetIndex];
					var AssetIndex = Assets.FindIndex(a => a.Equals(Id, StringComparison.OrdinalIgnoreCase));

					if (AssetIndex < 0)
					{
						AssetIndex = Assets.Count;
						Assets.Add(Id);
					}

					Item.AssetIndex = AssetIndex;
				}

				Copies.Add(Item);
			}

			mVoxelEnvironment.Validate(new() { Assets = Assets, Instances = Copies });
			mVoxelEditorFiles.CancelInteraction(aState, false);
			var Record = mVoxelHistory.Begin(aState);
			var First = Scene.Data.Instances.Count;
			Scene.Data.Assets = Assets;
			Scene.Data.Instances.AddRange(Copies);
			Scene.PlaceMode = false;
			Reload(aState);
			Select(aState, First);
			foreach (var I in Enumerable.Range(First, Copies.Count)) { Scene.Selection.Add(I); }
			Scene.Error = Scene.SourceError;
			if (Record) { mVoxelHistory.Commit(aState); }
		}
		catch (Exception Error) when (Error is IOException or InvalidDataException or UnauthorizedAccessException)
		{
			Scene.Error = Error.Message;
		}
	}
}