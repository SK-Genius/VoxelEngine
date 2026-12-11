using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using static mV3;
using static mVoxelEditorWin;

internal static partial class mVoxelSceneEditor
{
	internal static void BeginGroup(tWindowState aState)
	{
		if (aState.Scene is not { } Scene) { return; }
		var Selected = SelectedIndices(Scene);
		if (Selected.Length == 0) { return; }
		mVoxelEditorFiles.CancelInteraction(aState);
		
		if (Selected.Any(I => Scene.Data.Instances[I].Yaw != 0)) { Scene.Error = "Reset object perspective rotation before creating a voxel group."; return; }
		
		var Items = Selected.Select(
			a =>
			{
				var Item = Scene.Data.Instances[a];
				var Asset = FullAsset(Scene, Item)?.Asset;
				return (Name: Asset?.Name ?? Scene.Data.Assets[Item.AssetIndex], Tags: Asset?.Tags ?? []);
			}
		).ToArray();
		
		aState.File.Name = tText.Join("_", Items.Select(a => a.Name).Distinct(StringComparer.OrdinalIgnoreCase));
		
		aState.File.Tags = tText.Join(
			", ",
			Items.SelectMany(a => a.Tags).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)
		);
		
		aState.File.SaveId = mVoxelAssets.NewId();
		aState.File.Error = "";
		aState.File.Dialog = mVoxelEditorFiles.tDialog.Group;
		aState.RequestedFocus = new("file-name");
	}
	
	internal static void CreateGroup(tWindowState aState, tText aName, tText[] aTags, tText aId)
	{
		var Scene = aState.Scene!;
		var Selected = SelectedIndices(Scene).ToHashSet();
		if (Selected.Count == 0) { throw new InvalidDataException("Select items first."); }
		if (Selected.Any(I => Scene.Data.Instances[I].Yaw != 0)) { throw new InvalidDataException("Reset object perspective rotation before creating a voxel group."); }
		var Name = mVoxelAssets.FileName(aId, aName, aTags, 0);
		var PathName = Path.Combine(aState.File.AssetsDirectory, Name);
		
		if (File.Exists(PathName) || mVoxelAssets.Scan(aState.File.AssetsDirectory).Any(a => a.Id.Equals(aId, StringComparison.OrdinalIgnoreCase)))
		{
			throw new InvalidDataException("This group ID is already in use.");
		}
		
		var Origin = Selected.Select(a => Scene.Data.Instances[a].Position)
		.Aggregate(V3(tInt32.MaxValue), (a, p) => mV3.Min(a, V3(p[0], p[1], p[2])));
		
		var Group = new mVoxelEnvironment.tEnvironment
		{
			VoxelsPerMeter = Scene.Data.VoxelsPerMeter,
			GridStep = Scene.Data.GridStep,
			RoomHeight = Scene.Data.RoomHeight,
			StoreyHeight = Scene.Data.StoreyHeight,
		};
		
		foreach (var I in Selected.Order())
		{
			var Item = Scene.Data.Instances[I].Copy();
			var P = V3(Item.Position[0], Item.Position[1], Item.Position[2]) - Origin;
			Item.Position = [P.X, P.Y, P.Z];
			
			if (Item.Light == null)
			{
				var Id = Scene.Data.Assets[Item.AssetIndex];
				if (!Group.Assets.Contains(Id, StringComparer.OrdinalIgnoreCase)) { Group.Assets.Add(Id); }
				Item.AssetIndex = Group.Assets.FindIndex(a => a.Equals(Id, StringComparison.OrdinalIgnoreCase));
			}
			
			Group.Instances.Add(Item);
		}
		
		var Library = new mVoxelGroups.tLibrary(mVoxelAssets.Index(aState.File.AssetsDirectory));
		Library.Validate(Group, aId);
		mVoxelEnvironment.Save(PathName, Group);
		mVoxelHistory.Begin(aState);
		Scene.Data.Assets.Add(aId);
		var Result = new List<mVoxelEnvironment.tInstance>();
		var Index = -1;
		
		for (var I = 0; I < Scene.Data.Instances.Count; I++)
		{
			if (!Selected.Contains(I)) { Result.Add(Scene.Data.Instances[I]); continue; }
			if (Index >= 0) { continue; }
			Index = Result.Count;
			Result.Add(new() { AssetIndex = Scene.Data.Assets.Count - 1, Position = [Origin.X, Origin.Y, Origin.Z] });
		}
		
		Scene.Data.Instances = Result;
		Reload(aState);
		Select(aState, Index);
		mVoxelHistory.Commit(aState);
		RefreshGroups(aState, PathName);
		mVoxelEditorFiles.Cancel(aState);
	}
	
	internal static void Ungroup(tWindowState aState)
	{
		if (aState.Scene is not { } Scene) { return; }
		
		mVoxelEditorFiles.Try(
			aState,
			() =>
			{
				mVoxelEditorFiles.CancelInteraction(aState);
				Reload(aState);
				var Selected = SelectedIndices(Scene).ToHashSet();
				var Assets = Scene.Data.Assets.ToList();
				var Instances = new List<mVoxelEnvironment.tInstance>();
				var Selection = new List<tInt32>();
				var Changed = false;
				
				for (var I = 0; I < Scene.Data.Instances.Count; I++)
				{
					var Item = Scene.Data.Instances[I];
					
					if (Selected.Contains(I) && FullAsset(Scene, Item) is { Group: { } Group })
					{
						for (var ChildIndex = 0; ChildIndex < Group.Instances.Count; ChildIndex++)
						{
							var Child = Group.Instances[ChildIndex];
							var Id = Child.Light == null ? Group.Assets[Child.AssetIndex] : null;
							var Size = Id == null ? V3(1) : Scene.GroupLibrary!.Load(Id).Asset.Dimensions;
							var Copy = mVoxelGroups.Place(Item, Child, Size, mVoxelGroups.PartPath(Group, ChildIndex));
							Copy = RotateGroupPart(Scene, Item, FullAsset(Scene, Item)!, Copy, Id == null ? LightMarker : Scene.Linked[Id]);
							
							if (Id != null)
							{
								if (!Assets.Contains(Id, StringComparer.OrdinalIgnoreCase)) { Assets.Add(Id); }
								Copy.AssetIndex = Assets.FindIndex(a => a.Equals(Id, StringComparison.OrdinalIgnoreCase));
							}
							
							Selection.Add(Instances.Count);
							Instances.Add(Copy);
						}
						
						Changed = true;
					}
					else
					{
						if (Selected.Contains(I)) { Selection.Add(Instances.Count); }
						Instances.Add(Item);
					}
				}
				
				if (!Changed) { return; }
				mVoxelHistory.Begin(aState);
				Scene.Data.Assets = Assets;
				Scene.Data.Instances = Instances;
				Reload(aState);
				Select(aState, Selection.FirstOrDefault(-1));
				foreach (var I in Selection) { Scene.Selection.Add(I); }
				mVoxelHistory.Commit(aState);
			}
		);
	}
	
	private static void RefreshGroups(tWindowState aState, tText aPath)
	{
		aState.Thumbnails.Invalidate(aPath);
		aState.Previews.Invalidate(aPath);
		aState.Dock.LastScan = -1000;
		foreach (var Folder in aState.Library.Folders.Values) { Folder.LastScan = -1000; }
		foreach (var Doc in aState.Documents) { if (Doc.Scene != null) { Doc.Scene.LastScan = -1000; } }
	}
	
	internal static IReadOnlyList<mVoxelEnvironment.tInstance> RenderInstances(tSceneState aScene)
	{
		if (!aScene.Data.Instances.Any(a => a.Light == null && aScene.Linked.TryGetValue(aScene.Data.Assets[a.AssetIndex], out var L) && L.Group != null))
		{
			aScene.ExpandedData = null;
			aScene.ExpandedOwners = null;
			aScene.ExpandedLinks.Clear();
			aScene.ExpandedStamp = null;
			return aScene.Data.Instances;
		}
		
		var Hash = new HashCode();
		Hash.Add(aScene.ViewEnvironment.Matrixes?.GetLength(0) ?? 0);
		foreach (var Id in aScene.Data.Assets) { Hash.Add(Id); }
		
		foreach (var Item in aScene.Data.Instances)
		{
			Hash.Add(Item.AssetIndex);
			Hash.Add(mVoxelEnvironment.Orientation(Item));
			Hash.Add(Item.Yaw);
			Hash.Add(Item.Frame);
			foreach (var C in Item.Position) { Hash.Add(C); }
			Hash.Add(Item.CustomColor1);
			Hash.Add(Item.CustomColor2);
			if (Item.PartColors != null) { foreach (var Color in Item.PartColors.OrderBy(C => C.Key, StringComparer.Ordinal)) { Hash.Add(Color.Key); Hash.Add(Color.Value); } }
			Hash.Add(Item.Light);
		}
		
		foreach (var Linked in aScene.Linked.Values) { Hash.Add(Linked); }
		var Stamp = Hash.ToHashCode();
		
		if (aScene.ExpandedStamp != Stamp)
		{
			var Expanded = new List<mVoxelEnvironment.tInstance>();
			var Owners = new List<tInt32>();
			aScene.ExpandedLinks.Clear();
			
			for (var I = 0; I < aScene.Data.Instances.Count; I++)
			{
				var Item = aScene.Data.Instances[I];
				var Linked = Item.Light != null ? LightMarker : aScene.Linked.GetValueOrDefault(aScene.Data.Assets[Item.AssetIndex]);
				if (Linked == null) { continue; }
				
				if (Linked.GroupParts is { } Parts)
				{
					(mVoxelEnvironment.tInstance Item, tLinked Linked)[] PlacedParts;
					
					try
					{
						PlacedParts = Parts.Select(a => (RotateGroupPart(aScene, Item, Linked, mVoxelGroups.Place(Item, a.Item, a.Linked.Asset.Dimensions, a.Path), a.Linked), a.Linked)).ToArray();
					}
					catch (InvalidDataException Error) { aScene.Error = Error.Message; continue; }
					
					foreach (var Part in PlacedParts)
					{
						Expanded.Add(Part.Item);
						Owners.Add(I);
						aScene.ExpandedLinks[Part.Item] = Part.Linked;
					}
				}
				else { Expanded.Add(Item); Owners.Add(I); aScene.ExpandedLinks[Item] = Linked; }
			}
			
			aScene.ExpandedData = new() { Instances = Expanded };
			aScene.ExpandedOwners = Owners.ToArray();
			aScene.ExpandedStamp = Stamp;
		}
		
		return aScene.ExpandedData!.Instances;
	}
}