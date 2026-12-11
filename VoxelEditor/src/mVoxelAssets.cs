using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

public static class mVoxelAssets
{
	public sealed class tPlacement
	{
		public tText Kind { get; set; } = "floor";
		public tInt32[] Footprint { get; set; } = [32, 32];
		public tInt32[] Anchor { get; set; } = [0, 0, 0];
		public tInt32 Step { get; set; } = 8;
	}

	public sealed record tAsset(tText Id, tText Name, tText[] Tags, tText Path, tInt32 Edge)
	{
		public tPlacement? Placement { get; init; }
		public tBool IsGroup => mVoxelGroups.IsGroup(Path);
		public mV3.tV3 Dimensions { get; init; } = mV3.V3(Edge);
	}

	private static readonly System.Collections.Concurrent.ConcurrentDictionary<
		tText,
		(tInt64 Stamp, tInt64 Length, Dictionary<tText, tPlacement> Items)
	> cPlacements = new(StringComparer.OrdinalIgnoreCase);
	
	private static readonly Regex cName = new(
		@"^(?<id>[A-Za-z0-9-]+)_(?<name>[^\[\]]+?)(?<tags>(?:\[[^\[\]]+\])*)$",
		RegexOptions.CultureInvariant
	);
	
	private static readonly Regex cTags = new(@"\[([^\[\]]+)\]", RegexOptions.CultureInvariant);

	public static tBool IsId(tText? aId) =>
	!tText.IsNullOrWhiteSpace(aId) && aId.All(a => tChar.IsAsciiLetterOrDigit(a) || a == '-');

	public static tText NewId() => "a" + Guid.NewGuid().ToString("N")[..12];

	public static tBool TryParse(tText aPath, out tAsset aAsset)
	{
		if (!TryParseName(aPath, out aAsset)) { return false; }
		
		if (mVoxelSprite.IsFile(aPath))
		{
			if (mVoxelSprite.TryGetDimensions(aPath, out var Size)) { aAsset = aAsset with { Edge = Size.Max(), Dimensions = Size }; }
			else if (System.IO.File.Exists(aPath)) { aAsset = null!; return false; }
		}
		
		return true;
	}

	public static tBool TryParseName(tText aPath, out tAsset aAsset)
	{
		aAsset = null!;
		if (!mVoxelGroups.IsItem(aPath)) { return false; }
		
		var Match = cName.Match(System.IO.Path.GetFileNameWithoutExtension(aPath));
		
		if (!Match.Success || Match.Groups["name"].Value.Trim().Length == 0)
		{
			return false;
		}

		aAsset = new(
			Match.Groups["id"].Value,
			Match.Groups["name"].Value.Trim(),
			cTags
			.Matches(Match.Groups["tags"].Value)
			.Select(a => a.Groups[1].Value.Trim().ToLowerInvariant())
			.Where(a => a.Length > 0)
			.Distinct(StringComparer.OrdinalIgnoreCase)
			.ToArray(),
			System.IO.Path.GetFullPath(aPath),
			0
		);

		return true;
	}

	public static tText FileName(tText aId, tText aName, IEnumerable<tText> aTags, tInt32 aEdge, tText? aExtension = null)
	{
		if (aEdge != 0 && !mVoxelSprite.IsEdge(aEdge))
		{
			throw new ArgumentOutOfRangeException(nameof(aEdge));
		}
		
		if (aExtension != null && !aExtension.Equals(aEdge == 0 ? ".vgrp" : mVoxelSprite.cExtension, StringComparison.OrdinalIgnoreCase)) { throw new ArgumentException("Expected .van or .vgrp.", nameof(aExtension)); }
		
		if (!IsId(aId)) { throw new ArgumentException("Invalid asset ID.", nameof(aId)); }
		return aId + "_" + TaggedName(aName, aTags) + (aEdge == 0 ? ".vgrp" : aExtension ?? mVoxelSprite.cExtension);
	}

	public static tText TaggedName(tText aName, IEnumerable<tText> aTags)
	{
		var Name = aName.Trim();

		if (
			Name.Length == 0
			|| Name.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0
			|| Name.Contains('[')
			|| Name.Contains(']')
			|| Name.EndsWith('.')
		)
		{
			throw new ArgumentException("Invalid asset name.");
		}

		var Tags = aTags
		.Select(a => a.Trim().ToLowerInvariant())
		.Where(a => a.Length > 0)
		.Distinct(StringComparer.OrdinalIgnoreCase)
		.ToArray();
		
		if (
			Tags.Any(
				a =>
				a.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0 || a.Contains('[') || a.Contains(']')
			)
		)
		{
			throw new ArgumentException("Tags must not contain file path characters or brackets.");
		}
		
		return Name + tText.Concat(Tags.Select(a => "[" + a + "]"));
	}

	public static tAsset[] Scan(tText aDirectory)
	{
		if (!Directory.Exists(aDirectory))
		{
			return [];
		}
		
		var Layout = Placements(aDirectory);
		
		return Directory
		.EnumerateFiles(aDirectory)
		.Select(
			aPath =>
			TryParse(aPath, out var Asset) ? Asset with { Placement = Layout.GetValueOrDefault(Asset.Id) } : null
		)
		.OfType<tAsset>()
		.OrderBy(a => a.Id, StringComparer.OrdinalIgnoreCase)
		.ToArray();
	}

	private static Dictionary<tText, tPlacement> Placements(tText aDirectory)
	{
		var File = new FileInfo(System.IO.Path.Combine(aDirectory, "Haus_Set.json"));
		
		if (!File.Exists)
		{
			return new(StringComparer.OrdinalIgnoreCase);
		}
		
		if (
			cPlacements.TryGetValue(File.FullName, out var Cached)
			&& Cached.Stamp == File.LastWriteTimeUtc.Ticks
			&& Cached.Length == File.Length
		)
		{
			return Cached.Items;
		}
		
		var Items = new Dictionary<tText, tPlacement>(StringComparer.OrdinalIgnoreCase);

		try
		{
			using var Json = JsonDocument.Parse(System.IO.File.ReadAllText(File.FullName));
			var Metrics = mVoxelMetrics.Read(aDirectory);

			foreach (var Entry in Json.RootElement.GetProperty("assets").EnumerateArray())
			{
				if (!Entry.TryGetProperty("placement", out var Value))
				{
					continue;
				}
				
				var Placement = Value.Deserialize<tPlacement>(
					new JsonSerializerOptions { PropertyNameCaseInsensitive = true }
				);
				
				if (
					Placement is { Footprint.Length: 2, Anchor.Length: 3 }
					&& (Placement.Step == Metrics.Substep || Placement.Step == Metrics.Meter)
					&& Placement.Footprint.All(a => a > 0 && a <= mVoxelSprite.cMaxEdge && a % Metrics.Substep == 0)
				)
				{
					Items[Entry.GetProperty("id").GetString()!] = Placement;
				}
			}
		}
		catch (Exception Error)
		when (Error is IOException or JsonException or InvalidOperationException or KeyNotFoundException)
		{
			Items.Clear();
		}

		cPlacements[File.FullName] = (File.LastWriteTimeUtc.Ticks, File.Length, Items);
		return Items;
	}

	public static Dictionary<tText, tAsset> Index(tText aDirectory)
	{
		var Result = new Dictionary<tText, tAsset>(StringComparer.OrdinalIgnoreCase);

		foreach (var Asset in Scan(aDirectory))
		{
			if (!Result.TryAdd(Asset.Id, Asset))
			{
				throw new InvalidDataException(
					$"Asset-ID '{Asset.Id}' is duplicated. Rename one of the files."
				);
			}
		}

		return Result;
	}

	public static tBool Matches(tAsset aAsset, tText aQuery)
	{
		foreach (Match Token in Regex.Matches(aQuery, @"\[([^\]]*)\]?|([^\s]+)"))
		{
			if (Token.Groups[1].Success)
			{
				var Tag = Token.Groups[1].Value.Trim();
				var Complete = Token.Value.EndsWith(']');
				
				if (
					!aAsset.Tags.Any(
						a =>
						Complete
						? a.Equals(Tag, StringComparison.OrdinalIgnoreCase)
						: a.StartsWith(Tag, StringComparison.OrdinalIgnoreCase)
					)
				)
				{
					return false;
				}
			}
			else
			{
				var Term = Token.Groups[2].Value;

				if (Term.StartsWith('#'))
				{
					if (!aAsset.Tags.Contains(Term[1..], StringComparer.OrdinalIgnoreCase))
					{
						return false;
					}
				}
				else if (
					!aAsset.Id.Contains(Term, StringComparison.OrdinalIgnoreCase)
					&& !aAsset.Name.Contains(Term, StringComparison.OrdinalIgnoreCase)
					&& !aAsset.Tags.Any(a => a.Contains(Term, StringComparison.OrdinalIgnoreCase))
				)
				{
					return false;
				}
			}
		}

		return true;
	}

	public static tText[] SuggestTags(IEnumerable<tAsset> aAssets, tText aQuery)
	{
		var Start = aQuery.LastIndexOf('[');
		var Prefix = Start > aQuery.LastIndexOf(']') ? aQuery[(Start + 1)..] : aQuery.Split(' ').LastOrDefault() ?? "";
		
		if (Prefix.StartsWith('#'))
		{
			Prefix = Prefix[1..];
		}
		
		var Chosen = cTags.Matches(aQuery).Select(a => a.Groups[1].Value).ToHashSet(StringComparer.OrdinalIgnoreCase);

		return aAssets
		.SelectMany(a => a.Tags)
		.Distinct(StringComparer.OrdinalIgnoreCase)
		.Where(a => a.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) && !Chosen.Contains(a))
		.Order(StringComparer.OrdinalIgnoreCase)
		.ToArray();
	}

	public static tText CompleteTag(tText aQuery, tText aTag)
	{
		var Start = aQuery.LastIndexOf('[');
		
		if (Start <= aQuery.LastIndexOf(']'))
		{
			Start = aQuery.LastIndexOf(' ') + 1;
		}
		
		return aQuery[..Start] + "[" + aTag + "] ";
	}
}