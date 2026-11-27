using System;
using ImGUI;
using ImGUI.SDL3;
using static mV3;
using static mVoxelRenderer;

internal static class mVoxelColorPicker
{
	internal const tInt32 cBoxWidth = 52;
	internal const tInt32 cBoxHeight = 28;

	internal static tInt32 Level(tInt32 aValue, tInt32 aMaximum = 255) =>
	Math.Clamp((aValue * 4 + aMaximum / 2) / aMaximum, 0, 4);

	internal static tV3 Choice(tV3 aColor, tInt32 aChannel, tInt32 aLevel, tInt32 aMaximum = 255)
	{
		var Value = (aLevel * aMaximum + 2) / 4;
		
		return aChannel == 0 ? V3(Value, aColor.Y, aColor.Z)
		: aChannel == 1 ? V3(aColor.X, Value, aColor.Z)
		: V3(aColor.X, aColor.Y, Value);
	}

	internal static void Palette(mRef.tRef<tUIPanel> aP, tText aId, tColor aColor, Action<tColor> aSet) =>
	Draw(
		aP,
		aId,
		ToRGB(aColor),
		a => aSet(RGB((tNat8)Level(a.X, 252), (tNat8)Level(a.Y, 252), (tNat8)Level(a.Z, 252))),
		252
	);

	internal static void Draw(mRef.tRef<tUIPanel> aP, tText aId, tV3 aColor, Action<tV3> aSet, tInt32 aMaximum = 255)
	{
		for (var Channel = 0; Channel < 3; Channel++)
		{
			var C = Channel;

			aP.AddListH(
				a => a with { MinSpacing = 4 },
				aRow =>
				{
					for (var Value = 0; Value < 5; Value++)
					{
						var Candidate = Choice(aColor, C, Value, aMaximum);
						var Fill = new tUIColor((tNat8)Candidate.X, (tNat8)Candidate.Y, (tNat8)Candidate.Z);
						
						var Component =
						C == 0 ? aColor.X
						: C == 1 ? aColor.Y
						: aColor.Z;
						
						var Selected = Level(Component, aMaximum) == Value;
						
						var Contrast =
						Candidate.X * 299 + Candidate.Y * 587 + Candidate.Z * 114 > 140000
						? new tUIColor(0, 0, 0)
						: new tUIColor(255, 255, 255);

						if (
							aRow.AddButton(
								new($"{aId}-{C}-{Value}"),
								"",
								a =>
								a with
								{
									MinWidth = cBoxWidth,
									PaddingX = 0,
									PaddingY = 0,
									TextStyle = aPanel =>
									aPanel.GetStyle(() => mUIText.tStyle.Default) with
									{
										Height = cBoxHeight,
									},
									BackgroundStyle = a.BackgroundStyle with
									{
										Color = Fill,
										HoverColor = Fill,
										ActiveColor = Fill,
									},
									BorderStyle = a.BorderStyle with
									{
										Color = Selected ? Contrast : new(66, 89, 108),
										HoverColor = Contrast,
										FocusColor = new(248, 216, 105),
									},
								}
							)
						)
						{
							aSet(Candidate);
						}

						if (Selected)
						{
							var Panel = aRow.RequireOpenPanel();
							var Items = Panel.Draw.Items;
							var Box = (mUICommands.tDrawGroup)Items[^1];
							
							Box = Box with
							{
								Items = Box.Items.Add(
									new mUICommands.tDrawStrokeRect((2, 2), (cBoxWidth - 4, cBoxHeight - 4), Contrast)
								),
							};
							
							aRow.Set(
								Panel with
								{
									Draw = Panel.Draw with { Items = Items.SetItem(Items.Length - 1, Box) },
								}
							);
						}
					}
				}
			);
		}
	}
}