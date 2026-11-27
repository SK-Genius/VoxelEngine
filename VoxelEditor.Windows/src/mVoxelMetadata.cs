using System;
using System.Collections.Generic;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;

internal static class mVoxelMetadata
{
	internal sealed class tScroll
	{
		internal tText Text = "";
		internal tReal32 Offset;
		internal tReal32 Maximum;
	}

	internal static tText Tags(IEnumerable<tText> aTags)
	{
		var Tags = aTags.ToArray();
		return "Tags: " + (Tags.Length == 0 ? "none" : tText.Join(" ", Tags.Select(a => "[" + a + "]")));
	}

	internal static tText Identity(mVoxelAssets.tAsset? aAsset) =>
	"ID: " + (aAsset is { Id.Length: > 0 } ? aAsset.Id : "not assigned") + "\n" + Tags(aAsset?.Tags ?? []);

	private static tText[] Lines(tText aText, tReal32 aWidth, mUIText.tStyle aStyle)
	{
		var Result = new List<tText>();
		
		foreach (var Paragraph in aText.Split('\n'))
		{
			var Remaining = Paragraph;
			
			while (aStyle.Width(Remaining) > aWidth - 4 && Remaining.Length > 0)
			{
				var Limit = Math.Max(1, aStyle.Fit(Remaining, aWidth - 4));
				if (Limit >= Remaining.Length) { break; }
				var End = Remaining.LastIndexOf(' ', Limit, Limit + 1);
				if (End <= 0) { End = Limit; }
				Result.Add(Remaining[..End]);
				Remaining = Remaining[End..].TrimStart();
			}
			
			Result.Add(Remaining);
		}
		
		return Result.ToArray();
	}

	internal static tReal32 Height(tText aText, tReal32 aWidth, tUIPanel aPanel, tReal32 aMaximum = 72)
	{
		var Style = aPanel.GetStyle(() => mUIText.tStyle.Default).Resolve(aPanel);
		return Math.Min(aMaximum, Lines(aText, aWidth, Style).Length * (Style.Height + 4) - 4);
	}

	internal static void Draw(mRef.tRef<tUIPanel> aP, tText aId, tText aText, tReal32 aWidth, tReal32 aHeight, tScroll aScroll)
	{
		if (aScroll.Text != aText) { aScroll.Text = aText; aScroll.Offset = 0; }
		var Panel = aP.RequireOpenPanel();
		var Rows = Lines(aText, aWidth, Panel.GetStyle(() => mUIText.tStyle.Default).Resolve(Panel));
		
		mVoxelScrollUI.Pane(
			aP,
			aId,
			aWidth,
			aHeight,
			ref aScroll.Offset,
			out aScroll.Maximum,
			aContent => aContent.UseText(
				new(aId + "-text"),
				aText,
				(_, aTextPanel) =>
				aTextPanel.AddListV(
					a => a with { MinSpacing = 4 },
					aLines =>
					{
						foreach (var Line in Rows) { aLines.AddText(Line); }
					}
				)
			)
		);
	}

	internal static tBool Wheel(mUIContext.tUIContext aContext, tText aId, tReal32 aX, tReal32 aY, tReal32 aAmount, tScroll aScroll)
	{
		if (!aContext.State.ElementRectsPrev.TryGetValue(new(aId), out var Rect) || !Rect.Contains((aX, aY))) { return false; }
		aScroll.Offset = Math.Clamp(aScroll.Offset - aAmount, 0, aScroll.Maximum);
		return true;
	}
}