using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using static mV3;
using static mVoxelEnvironment;
using static mVoxelRenderer;

public static partial class mVoxelGroups
{
	public static tBool IsGroup(tText? aPath) =>
	Path.GetExtension(aPath ?? "").Equals(".vgrp", StringComparison.OrdinalIgnoreCase);
	
	public static tBool IsItem(tText aPath) => IsGroup(aPath) || mVoxelSprite.IsFile(aPath);
	
	public sealed record tNode(mVoxelAssets.tAsset Asset, tInt64 Modified, tInt64 Length, tColor[,,]? Voxels, tEnvironment? Group)
	{
		public mVoxelAnimation.tClip? Animation { get; init; }
	}
	public sealed record tLeaf(tText? Id, tInstance Item, tInt32 Owner)
	{
		public tText Path { get; init; } = "";
		public tText Label { get; init; } = "";
	}
	
	private static readonly ConcurrentDictionary<(tInt32 Parent, tInt32 Child), tInt32> cOrientations = new();
	
	public static tInt32 Compose(tInt32 aParent, tInt32 aChild) =>
	aParent == 0 ? aChild : aChild == 0 ? aParent : cOrientations.GetOrAdd(
		(aParent, aChild),
		a =>
		{
			var X = mVoxelOrientation.Direction(mVoxelOrientation.Direction(V3(1, 0, 0), a.Child), a.Parent);
			var Y = mVoxelOrientation.Direction(mVoxelOrientation.Direction(V3(0, 1, 0), a.Child), a.Parent);
			var Z = mVoxelOrientation.Direction(mVoxelOrientation.Direction(V3(0, 0, 1), a.Child), a.Parent);
			
			return Enumerable.Range(0, 96).First(
				O => mVoxelOrientation.Direction(V3(1, 0, 0), O) == X
				&& mVoxelOrientation.Direction(V3(0, 1, 0), O) == Y
				&& mVoxelOrientation.Direction(V3(0, 0, 1), O) == Z
			);
		}
	);
	
	public static void SetOrientation(tInstance aItem, tInt32 aOrientation)
	{
		aItem.Rotation = aOrientation & 3;
		aItem.MirrorX = (aOrientation & 4) != 0;
		aItem.MirrorY = (aOrientation & 8) != 0;
		aItem.Tilt = aOrientation >> 4;
	}
	
	// Groups rotate around their local origin. Cubes retain the positive-cube
	// offset used by the voxel renderer; composition accounts for that offset.
	public static tInstance Place(tInstance aParent, tInstance aChild, tInt32 aChildEdge, tText? aPath = null)
	=> Place(aParent, aChild, V3(aChildEdge), aPath);
	public static tInstance Place(tInstance aParent, tInstance aChild, tV3 aChildSize, tText? aPath = null)
	{
		var Parent = Orientation(aParent);
		var Child = Orientation(aChild);
		var Next = Compose(Parent, Child);
		tV3 Shift(tInt32 O) => aChildSize == V3() ? V3() : -mV3.Min(V3(), mVoxelOrientation.Direction(aChildSize - V3(1), O));
		var P = V3(aChild.Position[0], aChild.Position[1], aChild.Position[2]);
		
		P = V3(aParent.Position[0], aParent.Position[1], aParent.Position[2])
		+ mVoxelOrientation.Direction(P + Shift(Child), Parent) - Shift(Next);
		
		if (P.Abs().Max() > 1000000)
		{
			throw new InvalidDataException("Voxel group: transformed position is outside the valid range.");
		}
		
		var Result = aChild.Copy();
		Result.Position = [P.X, P.Y, P.Z];
		SetOrientation(Result, Next);
		Result.CustomColor1 = aParent.CustomColor1 ?? aChild.CustomColor1;
		Result.CustomColor2 = aParent.CustomColor2 ?? aChild.CustomColor2;
		InheritPartColors(aParent, Result, aPath);
		return Result;
	}
	
	public sealed class tLibrary
	{
		public readonly Dictionary<tText, tNode> Nodes = new(StringComparer.OrdinalIgnoreCase);
		private IReadOnlyDictionary<tText, mVoxelAssets.tAsset> Index;
		
		public tLibrary(IReadOnlyDictionary<tText, mVoxelAssets.tAsset> aIndex) => this.Index = aIndex;
		public void Refresh(IReadOnlyDictionary<tText, mVoxelAssets.tAsset> aIndex) => this.Index = aIndex;
		
		public tNode Load(tText aId) => this.Load(aId, new(StringComparer.OrdinalIgnoreCase), new(StringComparer.OrdinalIgnoreCase));
		
		private tNode Load(tText aId, HashSet<tText> aStack, HashSet<tText> aValidated)
		{
			if (aStack.Count >= 64 || !aStack.Add(aId))
			{
				throw new InvalidDataException("Cyclic or excessively nested voxel group: " + aId);
			}
			
			try
			{
				if (aValidated.Contains(aId)) { return this.Nodes[aId]; }
				
				if (!this.Index.TryGetValue(aId, out var Asset))
				{
					throw new InvalidDataException("Missing asset: " + aId);
				}
				
				var File = new FileInfo(Asset.Path);
				
				if (
					!this.Nodes.TryGetValue(aId, out var Node) || Node.Asset.Path != Asset.Path
					|| Node.Modified != File.LastWriteTimeUtc.Ticks || Node.Length != File.Length
				)
				{
					var Animation = Asset.IsGroup ? null : mVoxelAnimation.Load(Asset.Path);
					
					Node = new(
						Asset,
						File.LastWriteTimeUtc.Ticks,
						File.Length,
						Animation?.Frames[0].Voxels,
						Asset.IsGroup ? mVoxelEnvironment.Load(Asset.Path) : null
					) { Animation = Animation };
					
					this.Nodes[aId] = Node;
				}
				
				if (Node.Group is { } Group)
				{
					foreach (var Id in Group.Assets)
					{
						this.Load(Id, aStack, aValidated);
					}
				}
				
				aValidated.Add(aId);
				return Node;
			}
			finally
			{
				aStack.Remove(aId);
			}
		}
		
		public void Validate(tEnvironment aData, tText? aRootId = null)
		{
			mVoxelEnvironment.Validate(aData);
			var Validated = new HashSet<tText>(StringComparer.OrdinalIgnoreCase);
			
			foreach (var Id in aData.Assets)
			{
				var Stack = new HashSet<tText>(StringComparer.OrdinalIgnoreCase);
				
				if (aRootId != null)
				{
					Stack.Add(aRootId);
				}
				
				this.Load(Id, Stack, Validated);
			}
		}
		
		public tLeaf[] Expand(tEnvironment aData)
		{
			this.Validate(aData);
			var Result = new List<tLeaf>();
			var Paths = new Dictionary<tEnvironment, tText[]>();
			var Counts = new Dictionary<tEnvironment, Dictionary<tInt32, tInt32>>();
			
			tText[] GetPaths(tEnvironment Data)
			{
				if (!Paths.TryGetValue(Data, out var Values))
				{
					Paths[Data] = Values = PartPaths(Data);
					Counts[Data] = Data.Instances.Where(I => I.Light == null).GroupBy(I => I.AssetIndex).ToDictionary(G => G.Key, G => G.Count());
				}
				
				return Values;
			}
			
			for (var I = 0; I < aData.Instances.Count; I++)
			{
				Visit(aData, aData.Instances[I], I, 0, GetPaths(aData)[I], "");
			}
			
			return Result.ToArray();
			
			void Visit(tEnvironment Data, tInstance Item, tInt32 Owner, tInt32 Depth, tText Path, tText Label)
			{
				if (Depth > 64 || Result.Count >= 100000)
				{
					throw new InvalidDataException("Voxel group is too large or nested too deeply.");
				}
				
				if (Item.Light != null)
				{
					Result.Add(new(null, Item, Owner));
					return;
				}
				
				var Id = Data.Assets[Item.AssetIndex];
				var Node = this.Nodes[Id];
				Label += (Label.Length == 0 ? "" : " > ") + Node.Asset.Name;
				if (Counts[Data][Item.AssetIndex] > 1) { Label += " [" + (tInt32.Parse(Path.Split('/')[^1].Split('@')[^1], System.Globalization.CultureInfo.InvariantCulture) + 1) + "]"; }
				
				if (Node.Group is not { } Group)
				{
					Result.Add(new(Id, Item, Owner) { Path = Path, Label = Label });
					return;
				}
				
				for (var ChildIndex = 0; ChildIndex < Group.Instances.Count; ChildIndex++)
				{
					var Child = Group.Instances[ChildIndex];
					var ChildPath = GetPaths(Group)[ChildIndex];
					var Size = Child.Light == null ? this.Nodes[Group.Assets[Child.AssetIndex]].Asset.Dimensions : V3(1);
					Visit(Group, Place(Item, Child, Size, ChildPath), Owner, Depth + 1, Path + "/" + ChildPath, Label);
				}
			}
		}
		
		public (tEnvironment Data, tInt32[] Owners) Flatten(tEnvironment aData)
		{
			var Leaves = this.Expand(aData);
			
			var Result = new tEnvironment
			{
				VoxelsPerMeter = aData.VoxelsPerMeter,
				GridStep = aData.GridStep,
				RoomHeight = aData.RoomHeight,
				StoreyHeight = aData.StoreyHeight,
				FloorHeights = aData.FloorHeights,
				Lighting = aData.Lighting,
			};
			
			foreach (var Leaf in Leaves)
			{
				var Item = Leaf.Item.Copy();
				
				if (Leaf.Id != null)
				{
					if (!Result.Assets.Contains(Leaf.Id, StringComparer.OrdinalIgnoreCase))
					{
						Result.Assets.Add(Leaf.Id);
					}
					
					Item.AssetIndex = Result.Assets.FindIndex(a => a.Equals(Leaf.Id, StringComparison.OrdinalIgnoreCase));
				}
				
				Result.Instances.Add(Item);
			}
			
			return (Result, Leaves.Select(a => a.Owner).ToArray());
		}
	}
}