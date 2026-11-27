using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using static mVoxelEnvironment;
using static mVoxelRenderer;

public static partial class mVoxelGroups
{
	private sealed record tColorUsage(tInt32 Mask);
	private static readonly ConditionalWeakTable<tNode, tColorUsage> cColorUsage = new();
	private static tInt32 ColorUsage(tNode aNode) => cColorUsage.GetValue(
		aNode,
		Node =>
		{
			var Mask = 0;
			
			if (Node.Voxels is { Length: > 0 } Voxels)
			{
				foreach (var C in MemoryMarshal.CreateReadOnlySpan(ref Voxels[0, 0, 0], Voxels.Length)) { if ((C.Value & 127) == cCustomColor1) { Mask |= 1; } if ((C.Value & 127) == cCustomColor2) { Mask |= 2; } if (Mask == 3) { break; } }
			}
			
			return new(Mask);
		}
	).Mask;
	// Asset IDs and their occurrence distinguish repeated parts while unrelated
	// insertions, renames and reordering of different parts retain the binding.
	public static tText PartPath(tEnvironment aData, tInt32 aIndex) => PartPaths(aData)[aIndex];
	public static tText[] PartPaths(tEnvironment aData)
	{
		var Seen = new Dictionary<tText, tInt32>(StringComparer.Ordinal);
		
		return aData.Instances.Select(
			Item =>
			{
				var Id = Item.Light == null ? aData.Assets[Item.AssetIndex] : "light";
				var Occurrence = Seen.GetValueOrDefault(Id);
				Seen[Id] = Occurrence + 1;
				return Id + "@" + Occurrence.ToString(CultureInfo.InvariantCulture);
			}
		).ToArray();
	}
	public static tBool IsColorPath(tText aKey)
	{
		var Parts = aKey.Split('/');
		
		return Parts.Length is >= 2 and <= 65 && Parts[^1] is "1" or "2" && Parts.SkipLast(1).All(
			P =>
			{
				var Split = P.Split('@');
				return Split.Length == 2 && mVoxelAssets.IsId(Split[0]) && tInt32.TryParse(Split[1], NumberStyles.None, CultureInfo.InvariantCulture, out var N) && N >= 0 && N.ToString(CultureInfo.InvariantCulture) == Split[1];
			}
		);
	}
	private static void InheritPartColors(tInstance aParent, tInstance aResult, tText? aPath)
	{
		var Colors = aResult.PartColors;
		
		if (Colors != null)
		{
			foreach (var Key in Colors.Keys.Where(K => K.EndsWith("/1", StringComparison.Ordinal) ? aParent.CustomColor1 != null : aParent.CustomColor2 != null).ToArray()) { Colors.Remove(Key); }
		}
		
		if (aPath != null && aParent.PartColors != null)
		{
			var Prefix = aPath + "/";
			
			foreach (var Pair in aParent.PartColors.Where(P => P.Key.StartsWith(Prefix, StringComparison.Ordinal)))
			{
				var Key = Pair.Key[Prefix.Length..];
				
				if (Key == "1") { aResult.CustomColor1 = Pair.Value; }
				else if (Key == "2") { aResult.CustomColor2 = Pair.Value; }
				else { (Colors ??= new(StringComparer.Ordinal))[Key] = Pair.Value; }
			}
		}
		
		aResult.PartColors = Colors is { Count: > 0 } ? Colors : null;
	}
	public sealed record tColorSlot(tText Key, tText Label, tInt32 Slot, tColor Default, tColor Value, tBool Overridden);

	public static tColorSlot[] ColorSlots(tLibrary aLibrary, tNode aNode, tInstance aInstance)
	{
		var Leaves = aNode.Group == null ? new[] { new tLeaf(aNode.Asset.Id, new(), 0) } : aLibrary.Expand(aNode.Group);
		var Result = new List<tColorSlot>();
		
		foreach (var Leaf in Leaves)
		{
			if (Leaf.Id == null) { continue; }
			var Node = aNode.Group == null ? aNode : aLibrary.Nodes[Leaf.Id];
			var Usage = ColorUsage(Node);
			var Defaults = Colors(Leaf.Item, Node.Voxels!);
			var Effective = Colors(Place(aInstance, Leaf.Item, Node.Asset.Dimensions, Leaf.Path), Node.Voxels!);
			
			for (var Slot = 1; Slot <= 2; Slot++)
			{
				if ((Usage & (1 << (Slot - 1))) == 0) { continue; }
				var Key = (Leaf.Path.Length == 0 ? "" : Leaf.Path + "/") + Slot;
				var Own = Slot == 1 ? aInstance.CustomColor1 : aInstance.CustomColor2;
				Result.Add(new(Key, Leaf.Label.Length == 0 ? "Custom " + Slot : Leaf.Label + " > Custom " + Slot, Slot, Slot == 1 ? Defaults.First : Defaults.Second, Slot == 1 ? Effective.First : Effective.Second, Own != null || aInstance.PartColors?.ContainsKey(Key) == true));
			}
		}
		
		return Result.ToArray();
	}

	public static void SetColor(tLibrary aLibrary, tNode aNode, tInstance aInstance, tText aKey, tNat8? aValue)
	{
		if (aValue is < 1 or > 125) { throw new ArgumentOutOfRangeException(nameof(aValue)); }
		var Slots = ColorSlots(aLibrary, aNode, aInstance);
		var Slot = Slots.FirstOrDefault(S => S.Key == aKey) ?? throw new ArgumentException("Unknown custom color.", nameof(aKey));
		
		if (aNode.Group == null)
		{
			if (Slot.Slot == 1) { aInstance.CustomColor1 = aValue; } else { aInstance.CustomColor2 = aValue; }
			return;
		}
		
		// Convert legacy blanket group colors before editing an individual entry.
		foreach (var S in Slots.Where(S => (S.Slot == 1 ? aInstance.CustomColor1 : aInstance.CustomColor2) != null)) { (aInstance.PartColors ??= new(StringComparer.Ordinal)).TryAdd(S.Key, S.Value.Value); }
		aInstance.CustomColor1 = aInstance.CustomColor2 = null;
		
		if (aValue is { } Value) { (aInstance.PartColors ??= new(StringComparer.Ordinal))[aKey] = Value; }
		else { aInstance.PartColors?.Remove(aKey); }
		
		if (aInstance.PartColors?.Count == 0) { aInstance.PartColors = null; }
	}
	public static tBool SamePartColors(tInstance aFirst, tInstance aSecond) =>
	(aFirst.PartColors?.Count ?? 0) == (aSecond.PartColors?.Count ?? 0) && (aFirst.PartColors == null || aFirst.PartColors.All(P => aSecond.PartColors?.TryGetValue(P.Key, out var Value) == true && Value == P.Value));
}