using System;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using static mVoxelEditorWin;

internal static partial class mVoxelReferencesView
{
	internal static void DrawDock(mRef.tRef<tUIPanel> aRoot, tWindowState aState, mUIContext.tUIContext aContext)
	{
		var Height = mVoxelEditorLayout.ContentHeight(aState);
		var State = aState.References;
		
		mVoxelEditorLayout.Pane(
			aRoot,
			aState,
			"asset-dock",
			mVoxelEditorLayout.ContentX(aState),
			mVoxelEditorLayout.ContentTop(aState),
			cAssetDockWidth,
			Height,
			Panel => Panel.With<mUIButton.tStyle>(
				S => S with { PaddingX = 4, PaddingY = 4 },
				P => P.AddListV(
					S => S with { Padding = tUIPadding.All(12), MinSpacing = 6 },
					P =>
					{
						P.AddListH(
							S => S with { MinSpacing = 6 },
							Row =>
							{
								if (mVoxelChrome.Button(Row, aState, "dock-items", mVoxelIcons.tIcon.Folder, "Items", "Browse assets")) { State.ShowList = false; aState.ShowAssets = true; }
								if (mVoxelChrome.Button(Row, aState, "reference-list", mVoxelIcons.tIcon.References, "References", "Show the references in this document", State.ShowList, aCaption: State.Session.Items.Count.ToString())) { State.ShowList = true; }
								if (mVoxelChrome.Button(Row, aState, "reference-close", mVoxelIcons.tIcon.Close, "Close references", "Return to object properties")) { mVoxelPanels.Select(aState, mVoxelPanels.tPanel.Properties); }
							}
						);
					
						if (State.ShowList)
						{
							mVoxelScrollUI.Pane(P, "reference-panel", cAssetDockWidth - 24, Height - mVoxelScrollUI.ContentHeight(P) - 24, ref State.Scroll, out State.ScrollMax, Body => Body.AddListV(S => S with { MinSpacing = 6 }, Body => DrawList(Body, aState, aContext)));
							return;
						}
					
						if (State.Error.Length > 0) { P.AddText(State.Error); }
						P.AddText("Visible only, not saved");
						var Kind = mVoxelItemFilter.Draw(P, "dock-type-", aState.Dock.ItemType);
						if (Kind != aState.Dock.ItemType) { aState.Dock.ItemType = Kind; aState.Dock.Scroll = 0; mVoxelAssetDock.CancelDrag(aState); }
						var Query = aState.Dock.Query;
						P.AddTextInput(new("dock-filter"), ref aState.Dock.Query, "Name / Tags [tag]", S => S with { Length = cAssetDockWidth - 24, FieldHeight = 25 });
						if (Query != aState.Dock.Query) { aState.Dock.Scroll = 0; }
						if (mVoxelChrome.Button(P, aState, "reference-add", mVoxelIcons.tIcon.References, "Add as reference", "Add selected asset as a temporary reference", aCaption: "Add reference")) { Add(aState, State.AssetId); }
						var Assets = mVoxelAssetDock.Items(aState).Where(A => mVoxelAssets.Matches(A, aState.Dock.Query)).ToArray();
						P.AddText($"{Assets.Length} Items");
					
						mVoxelScrollUI.Grid(
							P,
							"dock-grid",
							cAssetDockWidth - 24,
							Height - mVoxelScrollUI.ContentHeight(P) - 24,
							Assets.Length,
							2,
							ref aState.Dock.Scroll,
							out aState.Dock.ScrollMax,
							(Cell, I, ImageVisible) =>
							{
								var Asset = Assets[I];
								var Image = ImageVisible ? aState.File.Dialog == mVoxelEditorFiles.tDialog.None ? aState.Thumbnails.GetFile(aContext.Renderer, Asset.Path) : aState.Thumbnails.PeekFile(Asset.Path) : new();
								if (mVoxelThumbnails.DrawTile(Cell, Image, ("dock-item-" + Asset.Id, "dock-image-" + Asset.Id, "dock-choose-" + Asset.Id), Asset.Name, Asset.IsGroup ? Asset.Id + " .vgrp" : Asset.Id + " .v" + Asset.Edge, Cell.RequireOpenPanel().Draw.Size.X, State.AssetId == Asset.Id, true)) { mVoxelAssetDock.Choose(aState, Asset.Id); }
							}
						);
					}
				)
			)
		);
	}

	private static void DrawList(mRef.tRef<tUIPanel> aPanel, tWindowState aState, mUIContext.tUIContext aContext)
	{
		var State = aState.References;
		if (State.Error.Length > 0) { aPanel.AddText(State.Error); }
		aPanel.AddText("Only for this open document");
		
		aPanel.AddListH(
			S => S with { MinSpacing = 6 },
			Row =>
			{
				if (mVoxelChrome.Button(Row, aState, "reference-select-single", mVoxelIcons.tIcon.Select, "Select one reference", "Click a reference to select it", !State.Multiple && !State.Range)) { State.Multiple = State.Range = false; }
				if (mVoxelChrome.Button(Row, aState, "reference-select-multiple", mVoxelIcons.tIcon.Group, "Multiple references", "Click references to add / remove them from the selection", State.Multiple, aCaption: "Multi")) { State.Multiple = !State.Multiple; State.Range = false; }
				if (mVoxelChrome.Button(Row, aState, "reference-select-range", mVoxelIcons.tIcon.Rectangle, "Select reference range", "Click the first reference, then another to select the range", State.Range, aCaption: "Range")) { State.Range = !State.Range; State.Multiple = false; if (State.Range) { State.Session.Selection.Clear(); Sync(aState); } }
			}
		);
		
		foreach (var Reference in State.Session.Items.ToArray())
		{
			aPanel.AddListH(
				S => S with { MinSpacing = 6 },
				Row =>
				{
					mVoxelThumbnails.Draw(Row, aState.File.Dialog == mVoxelEditorFiles.tDialog.None ? aState.Thumbnails.GetFile(aContext.Renderer, Reference.Path) : aState.Thumbnails.PeekFile(Reference.Path), "reference-image-" + Reference.Id, Reference.Asset.Name, 48, 48);
					var Panel = Row.RequireOpenPanel();
					var Style = Panel.GetStyle(() => mUIText.tStyle.Default).Resolve(Panel);
					var Name = Style.Ellipsize(Reference.Asset.Name, cAssetDockWidth - 24 - 54 - 8 - Style.Width($" ({Reference.Alpha}%)"));
					var ImageClicked = Panel.Input.MouseLeftPressed && Panel.GetHitRect(new("reference-image-" + Reference.Id)).Contains(Panel.Input.Mouse);
					
					if (Row.AddButton(new("reference-item-" + Reference.Id), $"{Name} ({Reference.Alpha}%)", S => S with { BackgroundStyle = S.BackgroundStyle with { Color = State.Session.Selection.Contains(Reference.Id) ? new(30, 131, 188) : new(35, 50, 63) } }) || ImageClicked)
					{
						State.Session.Select(Reference.Id, State.Multiple, State.Range);
						Sync(aState);
					}
				}
			);
		}
		
		var Selected = State.Session.Selected().ToArray();
		if (Selected.Length == 0) { aPanel.AddText("Add items with Ctrl+F"); return; }
		aPanel.AddText($"{Selected.Length} reference(s) selected");
		
		aPanel.AddListH(
			S => S with { MinSpacing = 4 },
			Row =>
			{
				foreach (var Alpha in new[] { 0, 25, 50, 100 })
				{
					if (Row.AddButton(new("reference-alpha-" + Alpha), Alpha + "%", S => S with { BackgroundStyle = S.BackgroundStyle with { Color = Selected.All(R => R.Alpha == Alpha) ? new(30, 131, 188) : new(35, 50, 63) } })) { State.Session.SetAlpha(Alpha); }
				}
			}
		);
		
		aPanel.AddText("POSITION (voxels, relative to center)");
		
		aPanel.AddListH(
			S => S with { MinSpacing = 4 },
			Row =>
			{
				Row.AddTextInput(new("reference-x"), ref State.X, "X", S => S with { Length = 80, FieldHeight = 25 });
				Row.AddTextInput(new("reference-y"), ref State.Y, "Y", S => S with { Length = 80, FieldHeight = 25 });
				Row.AddTextInput(new("reference-z"), ref State.Z, "Z", S => S with { Length = 80, FieldHeight = 25 });
			}
		);
		
		if (mVoxelChrome.Button(aPanel, aState, "reference-position", mVoxelIcons.tIcon.Check, "Apply reference position", "Apply reference position | Enter")) { ApplyPosition(aState); }
		aPanel.AddText("ROTATE / MIRROR (Selection)");
		
		for (var Axis = 0; Axis < 3; Axis++)
		{
			var A = Axis;
			
			aPanel.AddListH(
				S => S with { MinSpacing = 4 },
				Row =>
				{
					Row.AddText("XYZ"[A].ToString());
					if (mVoxelChrome.Button(Row, aState, "reference-rotate-" + A + "-minus", mVoxelIcons.tIcon.RotateLeft, "Rotate by −90 degrees", "Rotate selected references by −90 degrees", aCaption: "-90", aHeight: 28)) { State.Session.Rotate(A, -1); }
					if (mVoxelChrome.Button(Row, aState, "reference-rotate-" + A + "-plus", mVoxelIcons.tIcon.RotateRight, "Rotate by +90 degrees", "Rotate selected references by +90 degrees", aCaption: "+90", aHeight: 28)) { State.Session.Rotate(A, 1); }
					if (mVoxelChrome.Button(Row, aState, "reference-mirror-" + A, mVoxelIcons.tIcon.Mirror, "Mirror", "Mirror selected references around the indicated axis", aHeight: 28)) { State.Session.Mirror(A); }
				}
			);
		}
		
		if (mVoxelChrome.Button(aPanel, aState, "reference-remove", mVoxelIcons.tIcon.Delete, "Remove references", "Remove selected references")) { State.Session.RemoveSelected(); State.Software.Clear(); Sync(aState); }
	}
}