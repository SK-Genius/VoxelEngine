using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ImGUI;
using ImGUI.SDL3;

internal static partial class mVoxelLibrary
{
	private static readonly Regex cFileTags = new(@"\[([^\[\]]+)\]", RegexOptions.CultureInvariant);
	private static readonly Regex cSelectedTags = new(@"\[([^\[\]]+)\]|#([^\s]+)", RegexOptions.CultureInvariant);

	internal static mVoxelAssets.tAsset Info(tText aPath)
	{
		if (mVoxelAssets.TryParse(aPath, out var Asset))
		{
			return Asset;
		}
		
		var Name = Path.GetFileNameWithoutExtension(aPath);
		
		return new(
			"",
			cFileTags.Replace(Name, "").Trim(),
			cFileTags
			.Matches(Name)
			.Select(a => a.Groups[1].Value.Trim().ToLowerInvariant())
			.Where(a => a.Length > 0)
			.Distinct(StringComparer.OrdinalIgnoreCase)
			.ToArray(),
			aPath,
			0
		);
	}

	internal static tText[] SelectedTags(tText aQuery) =>
	cSelectedTags
	.Matches(aQuery)
	.Select(a => (a.Groups[1].Success ? a.Groups[1].Value : a.Groups[2].Value).Trim().ToLowerInvariant())
	.Distinct(StringComparer.OrdinalIgnoreCase)
	.ToArray();

	internal static (tText Tag, tInt32 Count)[] TagCounts(tFolder aFolder, tBool aScenes)
	{
		var Selected = SelectedTags(aScenes ? aFolder.SceneQuery : aFolder.ItemQuery)
		.ToHashSet(StringComparer.OrdinalIgnoreCase);
		
		return Filter(aFolder, aScenes)
		.SelectMany(a => Info(a).Tags)
		.Where(a => !Selected.Contains(a))
		.GroupBy(a => a, StringComparer.OrdinalIgnoreCase)
		.Select(a => (Tag: a.Key, Count: a.Count()))
		.OrderByDescending(a => a.Count)
		.ThenBy(a => a.Tag, StringComparer.OrdinalIgnoreCase)
		.ToArray();
	}

	private static void DrawTags(mRef.tRef<tUIPanel> aP, tFolder aFolder, tBool aScenes, tReal32 aWidth)
	{
		var Prefix = aScenes ? "library-scene-tag-" : "library-item-tag-";
		var Query = aScenes ? aFolder.SceneQuery : aFolder.ItemQuery;
		var Selected = SelectedTags(Query);
		var Counts = TagCounts(aFolder, aScenes);
		ref var Scroll = ref (aScenes ? ref aFolder.SceneTagScroll : ref aFolder.ItemTagScroll);
		ref var Maximum = ref (aScenes ? ref aFolder.SceneTagScrollMax : ref aFolder.ItemTagScrollMax);

		mVoxelScrollUI.Horizontal(
			aP,
			aScenes ? "library-scene-tags" : "library-item-tags",
			aWidth,
			24,
			ref Scroll,
			out Maximum,
			aP =>
			aP.With<mUIButton.tStyle>(
				a => a with { PaddingX = 5, PaddingY = 3 },
				aP =>
				aP.AddListH(
					a => a with { MinSpacing = 4 },
					aRow =>
					{
						foreach (var Tag in Selected)
						{
							if (
								aRow.AddButton(
									new(Prefix + "remove-" + Tag),
									Tag + " x",
									a =>
									a with
									{
										BackgroundStyle = a.BackgroundStyle with { Color = new(30, 131, 188) },
									}
								)
							)
							{
								Query = cSelectedTags.Replace(
									Query,
									a =>
									tText.Equals(
										(a.Groups[1].Success ? a.Groups[1].Value : a.Groups[2].Value).Trim(),
										Tag,
										StringComparison.OrdinalIgnoreCase
									)
									? ""
									: a.Value
								);
							}
						}

						foreach (var (Tag, Count) in Counts)
						{
							if (aRow.AddButton(new(Prefix + "add-" + Tag), $"{Tag} ({Count})"))
							{
								var Incomplete = Query.LastIndexOf('[');
								
								Query =
								Incomplete > Query.LastIndexOf(']')
								? Query[..Incomplete] + "[" + Tag + "] "
								: Query.TrimEnd() + " [" + Tag + "] ";
							}
						}
					}
				)
			)
		);

		if (Query != (aScenes ? aFolder.SceneQuery : aFolder.ItemQuery))
		{
			Query = Regex.Replace(Query, @"\s+", " ").Trim() + " ";

			if (aScenes)
			{
				aFolder.SceneQuery = Query;
				aFolder.SceneScroll = aFolder.SceneTagScroll = 0;
			}
			else
			{
				aFolder.ItemQuery = Query;
				aFolder.ItemScroll = aFolder.ItemTagScroll = 0;
			}
		}
	}
}