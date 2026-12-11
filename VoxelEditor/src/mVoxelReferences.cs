using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using static mV3;

// In-memory editor aids. These objects are intentionally absent from .van,
// .vgrp, environment and editing-session serializers.
public static class mVoxelReferences
{
	public sealed record tPart(mVoxelGroups.tNode Node, mVoxelEnvironment.tInstance Item);
	public sealed class tReference
	{
		public required tInt32 Id { get; init; }
		public required tText Path { get; init; }
		public required mVoxelAssets.tAsset Asset { get; init; }
		public required mVoxelGroups.tLibrary Library { get; init; }
		public tV3 Anchor { get; init; }
		public tV3 Position { get; internal set; }
		public tInt32 Orientation { get; internal set; }
		public tInt32 Alpha { get; internal set; } = 50;
		public tV3 Tint { get; init; } = V3(255);
		public tPart[] Parts { get; internal set; } = [];
	}
	public static tReference FromVoxels(mVoxelRenderer.tColor[,,] aVoxels, tInt32 aFrame, tInt32 aAlpha, tV3 aTint, tInt64 aRevision)
	{
		var Size = aVoxels.GetSize();
		var Asset = new mVoxelAssets.tAsset("frame" + aFrame, "Frame " + (aFrame + 1), [], "", Size.X) { Dimensions = Size };
		return new() { Id = -aFrame - 1, Path = "", Asset = Asset, Library = new(new Dictionary<tText, mVoxelAssets.tAsset>()), Anchor = Size / 2, Alpha = aAlpha, Tint = aTint, Parts = [new(new(Asset, aRevision, aVoxels.Length, aVoxels, null), new())] };
	}

	public sealed class tSession
	{
		public readonly List<tReference> Items = new();
		public readonly HashSet<tInt32> Selection = new();
		private tInt32 NextId;

		public tReference Add(tText aPath, tInt32 aModelEdge)
		=> Add(aPath, V3(aModelEdge));
		public tReference Add(tText aPath, tV3 aModelSize)
		{
			mVoxelSprite.ValidateSize(aModelSize);
			var PathName = System.IO.Path.GetFullPath(aPath);
			if (!mVoxelAssets.TryParse(PathName, out var Asset)) { throw new ArgumentException("Select a voxel or group item."); }
			var Index = mVoxelAssets.Index(System.IO.Path.GetDirectoryName(PathName)!);
			Index[Asset.Id] = Asset;
			var Library = new mVoxelGroups.tLibrary(Index);
			var Node = Library.Load(Asset.Id);
			var Reference = new tReference { Id = ++NextId, Path = PathName, Asset = Asset, Library = Library, Anchor = (Asset.IsGroup ? aModelSize : Asset.Dimensions) / 2 };
			LoadParts(Reference, Node);
			Items.Add(Reference);
			Selection.Clear();
			Selection.Add(Reference.Id);
			return Reference;
		}

		public void Select(tInt32 aId, tBool aToggle = false, tBool aRange = false)
		{
			if (!Items.Any(R => R.Id == aId)) { return; }
			
			if (aRange && Selection.Count > 0)
			{
				var From = Items.FindIndex(R => R.Id == Selection.Min());
				var To = Items.FindIndex(R => R.Id == aId);
				foreach (var R in Items.Skip(Math.Min(From, To)).Take(Math.Abs(To - From) + 1)) { Selection.Add(R.Id); }
			}
			else if (aToggle) { if (!Selection.Add(aId)) { Selection.Remove(aId); } }
			else { Selection.Clear(); Selection.Add(aId); }
		}
		public void RemoveSelected() { Items.RemoveAll(R => Selection.Contains(R.Id)); Selection.Clear(); }
		public void Translate(tV3 aDelta)
		{
			var Targets = Selected().ToArray();
			if (Targets.Any(R => Math.Abs((tInt64)R.Position.X + aDelta.X) > 1000000 || Math.Abs((tInt64)R.Position.Y + aDelta.Y) > 1000000 || Math.Abs((tInt64)R.Position.Z + aDelta.Z) > 1000000)) { throw new ArgumentException("Reference position is outside the valid range."); }
			foreach (var R in Targets) { R.Position += aDelta; }
		}
		public void Rotate(tInt32 aAxis, tInt32 aTurns)
		{
			if (aAxis is < 0 or > 2) { throw new ArgumentException("Invalid rotation axis."); }
			foreach (var R in Selected()) { R.Orientation = mVoxelOrientation.Turn(R.Orientation, aAxis, aTurns); }
		}
		public void Mirror(tInt32 aAxis)
		{
			if (aAxis is < 0 or > 2) { throw new ArgumentException("Invalid mirror axis."); }
			
			foreach (var R in Selected())
			{
				tV3 Reflect(tV3 P) => aAxis == 0 ? V3(-P.X, P.Y, P.Z) : aAxis == 1 ? V3(P.X, -P.Y, P.Z) : V3(P.X, P.Y, -P.Z);
				var X = Reflect(mVoxelOrientation.Direction(V3(1, 0, 0), R.Orientation));
				var Y = Reflect(mVoxelOrientation.Direction(V3(0, 1, 0), R.Orientation));
				var Z = Reflect(mVoxelOrientation.Direction(V3(0, 0, 1), R.Orientation));
				R.Orientation = Enumerable.Range(0, 96).First(O => mVoxelOrientation.Direction(V3(1, 0, 0), O) == X && mVoxelOrientation.Direction(V3(0, 1, 0), O) == Y && mVoxelOrientation.Direction(V3(0, 0, 1), O) == Z);
			}
		}
		public void SetAlpha(tInt32 aAlpha)
		{
			if (aAlpha is not (0 or 25 or 50 or 100)) { throw new ArgumentException("Alpha must be 0, 25, 50, or 100 percent."); }
			foreach (var R in Selected()) { R.Alpha = aAlpha; }
		}
		public IEnumerable<tReference> Selected() => Items.Where(R => Selection.Contains(R.Id));
		public void Refresh()
		{
			foreach (var R in Items) { LoadParts(R, R.Library.Load(R.Asset.Id)); }
		}
		private static void LoadParts(tReference aReference, mVoxelGroups.tNode aRoot)
		{
			if (aRoot.Group == null) { aReference.Parts = [new(aRoot, new())]; return; }
			aReference.Parts = aReference.Library.Expand(aRoot.Group).Where(P => P.Id != null).Select(P => new tPart(aReference.Library.Nodes[P.Id!], P.Item)).ToArray();
		}
	}

	public static IEnumerable<tPart> Placed(tReference aReference)
	{
		var P = aReference.Position - mVoxelOrientation.Direction(aReference.Anchor, aReference.Orientation);
		var Parent = new mVoxelEnvironment.tInstance { Position = [P.X, P.Y, P.Z] };
		mVoxelGroups.SetOrientation(Parent, aReference.Orientation);
		foreach (var Part in aReference.Parts) { yield return new(Part.Node, mVoxelGroups.Place(Parent, Part.Item, Part.Node.Asset.Dimensions)); }
	}
}