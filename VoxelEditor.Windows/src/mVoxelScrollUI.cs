using System;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;

// Build only intersecting rows. The viewport also gates input because ImGUI's
// previous-frame element rectangles are not clipped to their parent groups.
internal static class mVoxelScrollUI
{
	internal static void Horizontal(
		mRef.tRef<tUIPanel> aParent,
		tText aId,
		tReal32 aWidth,
		tReal32 aHeight,
		ref tReal32 aScroll,
		out tReal32 aMaximum,
		Action<mRef.tRef<tUIPanel>> aDraw
	)
	{
		var Parent = aParent.RequireOpenPanel();
		
		using var Content = new mRef.tRef<tUIPanel>(
			Parent with
			{
				Draw = new((-aScroll, 0), default, null, []),
				Input = Input(Parent, aId),
				IsRoot = false,
				Size = default,
			}
		);
		
		aDraw(Content);
		var Done = Content.RequireOpenPanel();
		aMaximum = MathF.Max(0, Done.Size.X - aWidth);
		aScroll = Math.Clamp(aScroll, 0, aMaximum);
		var Items = System.Collections.Immutable.ImmutableArray.CreateBuilder<mUICommands.tDraw>();
		Items.Add(Done.Draw with { Pos = (-aScroll, 0), Size = (MathF.Max(aWidth, Done.Size.X), aHeight - 4) });
		
		if (aMaximum > 0)
		{
			Items.Add(
				new mUICommands.tFillRect(
					(aScroll / (aMaximum + aWidth) * aWidth, aHeight - 3),
					(MathF.Max(8, aWidth * aWidth / (aMaximum + aWidth)), 3),
					new(83, 102, 119)
				)
			);
		}
		
		aParent.Set(
			mUI.AddElementDraw(
				Parent with
				{
					State = Done.State,
					AutomationRequests = Done.AutomationRequests,
					FocusOrderCurrent = Done.FocusOrderCurrent,
				},
				new(default, (aWidth, aHeight), new(aId), Items.ToImmutable())
			)
		);
	}

	internal static void Columns(
		mRef.tRef<tUIPanel> aParent,
		tText aId,
		tReal32 aWidth,
		tReal32 aHeight,
		tReal32 aTileWidth,
		tInt32 aCount,
		ref tReal32 aScroll,
		out tReal32 aMaximum,
		Action<mRef.tRef<tUIPanel>, tInt32, tBool> aDraw
	)
	{
		aHeight = MathF.Max(1, aHeight);
		var StrideX = aTileWidth + 8;
		var TextPanel = aParent.RequireOpenPanel();
		var TextHeight = TextPanel.GetStyle(() => mUIText.tStyle.Default).Resolve(TextPanel).Height;
		var StrideY = aTileWidth + 38 + 2 * (TextHeight - 8);
		var Rows = Math.Max(1, (tInt32)((aHeight - 8) / StrideY));
		var Columns = (aCount + Rows - 1) / Rows;
		aMaximum = MathF.Max(0, Columns * StrideX - 8 - aWidth);
		aScroll = Math.Clamp(aScroll, 0, aMaximum);
		var Parent = aParent.RequireOpenPanel();
		
		using var Grid = new mRef.tRef<tUIPanel>(
			Parent with
			{
				Draw = new(default, (aWidth, aHeight), new(aId), []),
				Input = Input(Parent, aId),
				IsRoot = false,
				Size = default,
			}
		);
		
		var First = (tInt32)(aScroll / StrideX);
		var End = Math.Min(Columns, (tInt32)MathF.Ceiling((aScroll + aWidth) / StrideX));

		for (var Column = First; Column < End; Column++)
		{
			for (var Row = 0; Row < Rows && Column * Rows + Row < aCount; Row++)
			{
				var Panel = Grid.RequireOpenPanel();
				
				using var Cell = new mRef.tRef<tUIPanel>(
					Panel with
					{
						Draw = new((Column * StrideX - aScroll, Row * StrideY), (aTileWidth, StrideY - 8), null, []),
						IsRoot = false,
						Size = default,
					}
				);
				
				aDraw(Cell, Column * Rows + Row, Row * StrideY < aHeight);
				var Done = Cell.RequireOpenPanel();
				
				Grid.Set(
					mUI.AddElementDraw(
						Panel with
						{
							State = Done.State,
							AutomationRequests = Done.AutomationRequests,
							FocusOrderCurrent = Done.FocusOrderCurrent,
						},
						Done.Draw
					)
				);
			}
		}

		var Result = Grid.RequireOpenPanel();
		var Items = Result.Draw.Items;
		
		if (aMaximum > 0)
		{
			Items = Items
			.Add(new mUICommands.tFillRect((0, aHeight - 6), (aWidth, 4), new(35, 50, 63)))
			.Add(
				new mUICommands.tFillRect(
					(aScroll / (aMaximum + aWidth) * aWidth, aHeight - 6),
					(MathF.Max(8, aWidth * aWidth / (aMaximum + aWidth)), 4),
					new(83, 102, 119)
				)
			);
		}
		
		aParent.Set(
			mUI.AddElementDraw(
				Parent with
				{
					State = Result.State,
					AutomationRequests = Result.AutomationRequests,
					FocusOrderCurrent = Result.FocusOrderCurrent,
				},
				Result.Draw with
				{
					Items = Items,
				}
			)
		);
	}

	internal static void Grid(
		mRef.tRef<tUIPanel> aParent,
		tText aId,
		tReal32 aWidth,
		tReal32 aHeight,
		tInt32 aCount,
		tInt32 aColumns,
		ref tReal32 aScroll,
		out tReal32 aMaximum,
		Action<mRef.tRef<tUIPanel>, tInt32, tBool> aDraw
	)
	{
		aHeight = MathF.Max(1, aHeight);
		var Width = (aWidth - 6 * (aColumns - 1) - 6) / aColumns;
		var TextPanel = aParent.RequireOpenPanel();
		var TextHeight = TextPanel.GetStyle(() => mUIText.tStyle.Default).Resolve(TextPanel).Height;
		var Stride = Width + 48 + 2 * (TextHeight - 8);
		var Rows = (aCount + aColumns - 1) / aColumns;
		aMaximum = MathF.Max(0, Rows * Stride - 6 - aHeight);
		aScroll = Math.Clamp(aScroll, 0, aMaximum);
		var Parent = aParent.RequireOpenPanel();
		
		using var Grid = new mRef.tRef<tUIPanel>(
			Parent with
			{
				Draw = new(default, (aWidth, aHeight), new(aId), []),
				Input = Input(Parent, aId),
				IsRoot = false,
				Size = default,
			}
		);
		
		var First = (tInt32)(aScroll / Stride);
		var End = Math.Min(Rows, (tInt32)MathF.Ceiling((aScroll + aHeight) / Stride));

		for (var Row = First; Row < End; Row++)
		{
			var Y = Row * Stride - aScroll;

			for (var Column = 0; Column < aColumns && Row * aColumns + Column < aCount; Column++)
			{
				var Panel = Grid.RequireOpenPanel();
				
				using var Cell = new mRef.tRef<tUIPanel>(
					Panel with
					{
						Draw = new((Column * (Width + 6), Y), (Width, Stride - 6), null, []),
						IsRoot = false,
						Size = default,
					}
				);
				
				aDraw(Cell, Row * aColumns + Column, Y + Width > 0 && Y < aHeight);
				var Done = Cell.RequireOpenPanel();
				
				Grid.Set(
					mUI.AddElementDraw(
						Panel with
						{
							State = Done.State,
							AutomationRequests = Done.AutomationRequests,
							FocusOrderCurrent = Done.FocusOrderCurrent,
						},
						Done.Draw
					)
				);
			}
		}

		var Result = Grid.RequireOpenPanel();
		var Items = Result.Draw.Items;
		
		if (aMaximum > 0)
		{
			Items = Items.Add(
				new mUICommands.tFillRect(
					(aWidth - 4, aScroll / (aMaximum + aHeight) * aHeight),
					(4, MathF.Max(8, aHeight * aHeight / (aMaximum + aHeight))),
					new(83, 102, 119)
				)
			);
		}
		
		aParent.Set(
			mUI.AddElementDraw(
				Parent with
				{
					State = Result.State,
					AutomationRequests = Result.AutomationRequests,
					FocusOrderCurrent = Result.FocusOrderCurrent,
				},
				Result.Draw with
				{
					Items = Items,
				}
			)
		);
	}

	internal static tReal32 ContentHeight(mRef.tRef<tUIPanel> aPanel, tReal32 aSpacing = 6) =>
	aPanel.RequireOpenPanel().Draw.Items.Sum(a => a.Size.Y + aSpacing);

	internal static mUIInput.tSnapshot Input(tUIPanel aPanel, tText aId) =>
	aPanel.GetHitRect(new(aId)).Contains(aPanel.Input.Mouse)
	? aPanel.Input
	: aPanel.Input with
	{
		Mouse = (-100000, -100000),
	};

	internal static void Pane(
		mRef.tRef<tUIPanel> aParent,
		tText aId,
		tReal32 aWidth,
		tReal32 aHeight,
		ref tReal32 aScroll,
		out tReal32 aMaximum,
		Action<mRef.tRef<tUIPanel>> aDraw
	)
	{
		aHeight = MathF.Max(1, aHeight);
		var Parent = aParent.RequireOpenPanel();
		
		using var Content = new mRef.tRef<tUIPanel>(
			Parent with
			{
				Draw = new((0, -aScroll), (aWidth, 0), null, []),
				Input = Input(Parent, aId),
				IsRoot = false,
				Size = default,
			}
		);
		
		aDraw(Content);
		var Done = Content.RequireOpenPanel();
		aMaximum = MathF.Max(0, Done.Size.Y - aHeight);
		aScroll = Math.Clamp(aScroll, 0, aMaximum);
		var Items = System.Collections.Immutable.ImmutableArray.CreateBuilder<mUICommands.tDraw>();
		Items.Add(new mUICommands.tFillRect(default, (aWidth, aHeight), new(24, 30, 37)));
		Items.Add(Done.Draw with { Pos = (0, -aScroll), Size = (aWidth, MathF.Max(aHeight, Done.Size.Y)) });
		
		if (aMaximum > 0)
		{
			Items.Add(
				new mUICommands.tFillRect(
					(aWidth - 4, aScroll / Done.Size.Y * aHeight),
					(4, MathF.Max(8, aHeight * aHeight / Done.Size.Y)),
					new(83, 102, 119)
				)
			);
		}
		
		aParent.Set(
			mUI.AddElementDraw(
				Parent with
				{
					State = Done.State,
					AutomationRequests = Done.AutomationRequests,
					FocusOrderCurrent = Done.FocusOrderCurrent,
				},
				new(default, (aWidth, aHeight), new(aId), Items.ToImmutable())
			)
		);
	}
}