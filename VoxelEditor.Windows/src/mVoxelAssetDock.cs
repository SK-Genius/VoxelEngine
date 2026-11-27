using System;
using System.Collections.Generic;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mVoxelEditorWin;

internal static class mVoxelAssetDock
{
	internal sealed class tDockState
	{
		public tText Query = "";
		public mVoxelItemFilter.tKind ItemType;
		public tReal32 Scroll;
		public tReal32 ScrollMax;
		public tBool Inspector;
		public mVoxelAssets.tAsset[] Assets = [];
		public tInt64 LastScan = -1000;
		public tText DragId = "";
		public (tReal32 X, tReal32 Y) Down;
		public tBool Moved;
	}

	internal static void Refresh(tWindowState aState)
	{
		if (!Visible(aState) || aState.Clock.ElapsedMilliseconds - aState.Dock.LastScan < 1000)
		{
			return;
		}
		
		aState.Dock.LastScan = aState.Clock.ElapsedMilliseconds;
		
		mVoxelEditorFiles.Try(
			aState,
			() =>
			aState.Dock.Assets = mVoxelAssets
			.Scan(aState.File.AssetsDirectory)
			.GroupBy(a => a.Id, StringComparer.OrdinalIgnoreCase)
			.Select(a => a.First())
			.ToArray()
		);
	}

	internal static void Choose(tWindowState aState, tText aId)
	{
		if (aState.Scene == null)
		{
			aState.References.AssetId = aId;
			return;
		}
		
		aState.Scene.AssetId = aId;
		mVoxelSceneEditor.Reload(aState);
		mVoxelSceneEditor.Select(aState, -1);
		aState.Scene.MirrorX = aState.Scene.MirrorY = false;
		aState.Scene.Tilt = 0;
		aState.Scene.Z = aState.Scene.BaseHeight.ToString();
		aState.Scene.PlaceMode = aState.MouseTools.Mode == mVoxelMouseTools.tMode.Place;
	}

	internal static IEnumerable<mVoxelAssets.tAsset> Items(tWindowState aState) =>
	aState.Dock.Assets.Where(a => mVoxelItemFilter.Matches(aState.Dock.ItemType, a.IsGroup));

	internal static void CancelDrag(tWindowState aState)
	{
		if (aState.Dock.DragId.Length > 0 && aState.Scene != null)
		{
			aState.Scene.PlaceMode = aState.MouseTools.Mode == mVoxelMouseTools.tMode.Place;
		}
		
		aState.Dock.DragId = "";
	}

	internal static tText? Hit(tWindowState aState, mUIContext.tUIContext aContext, tReal32 aX, tReal32 aY)
	{
		if (
			!Visible(aState)
			|| !aState.ShowAssets
			|| aState.Scene != null && aState.Dock.Inspector
			|| mVoxelReferencesView.Available(aState) && aState.References.ShowList
			|| !aContext.State.ElementRectsPrev.TryGetValue(new("dock-grid"), out var Viewport)
			|| !Viewport.Contains((aX, aY))
		)
		{
			return null;
		}

		foreach (var Asset in Items(aState))
		{
			if (
				aContext.State.ElementRectsPrev.TryGetValue(new("dock-item-" + Asset.Id), out var Rect)
				&& Rect.Contains((aX, aY))
			)
			{
				return Asset.Id;
			}
		}

		return null;
	}

	internal static tBool Button(
		tWindowState aState,
		mUIContext.tUIContext aContext,
		SDL.MouseButtonEvent aButton,
		tBool aDown,
		tBool aInside
	)
	{
		if (!Visible(aState) || aButton.Button != 1)
		{
			return false;
		}
		
		SDL.RenderCoordinatesFromWindow(aContext.Renderer, aButton.X, aButton.Y, out var X, out var Y);
		
		if (
			!aDown
			&& aButton.Clicks >= 2
			&& aState.Scene is { } Scene
			&& Scene.AssetId.Length > 0
			&& aContext.State.ElementRectsPrev.TryGetValue(new("scene-asset-preview"), out var Preview)
			&& Preview.Contains((X, Y))
		)
		{
			mVoxelEditorFiles.OpenAsset(aState, Scene.AssetId);
			return true;
		}
		
		var Dock = aState.Dock;

		if (aDown)
		{
			var Id = Hit(aState, aContext, X, Y);
			
			if (Id == null)
			{
				return false;
			}
			
			Dock.DragId = Id;
			Dock.Down = (X, Y);
			Dock.Moved = false;
			Choose(aState, Id);
			return true;
		}

		if (Dock.DragId.Length == 0)
		{
			return false;
		}
		
		var DragId = Dock.DragId;
		Dock.DragId = "";

		if (!Dock.Moved && aButton.Clicks >= 2 && Hit(aState, aContext, X, Y) == DragId)
		{
			if (mVoxelReferencesView.Available(aState)) { mVoxelReferencesView.Add(aState, DragId); }
			else { mVoxelEditorFiles.OpenAsset(aState, DragId); }
		}
		else if (Dock.Moved && aInside && mVoxelReferencesView.Available(aState)) { mVoxelReferencesView.Add(aState, DragId); }
		else if (Dock.Moved && aState.Scene != null)
		{
			if (aInside && mVoxelSceneEditor.Drop(aState, DragId))
			{
				mVoxelSceneEditor.Select(aState, aState.Scene.Selected);
			}
			
			aState.Scene.PlaceMode = aState.MouseTools.Mode == mVoxelMouseTools.tMode.Place;
		}

		return true;
	}

	internal static void Motion(tWindowState aState, mUIContext.tUIContext aContext, tReal32 aX, tReal32 aY)
	{
		if (!Visible(aState) || aState.Dock.DragId.Length == 0)
		{
			return;
		}
		
		SDL.RenderCoordinatesFromWindow(aContext.Renderer, aX, aY, out var X, out var Y);
		
		if (Math.Abs(X - aState.Dock.Down.X) + Math.Abs(Y - aState.Dock.Down.Y) > 4)
		{
			aState.Dock.Moved = true;
			
			if (aState.Scene != null)
			{
				aState.Scene.PlaceMode = true;
			}
		}
	}

	internal static tBool Visible(tWindowState aState) =>
	aState.WorkspaceTab == mVoxelWorkspace.tTab.Document && (aState.Scene != null || mVoxelReferencesView.Available(aState) && aState.References.ShowDock);

	internal static void Draw(mRef.tRef<tUIPanel> aRoot, tWindowState aState, mUIContext.tUIContext aContext)
	{
		if (!Visible(aState))
		{
			return;
		}
		
		Refresh(aState);
		if (mVoxelReferencesView.Available(aState)) { mVoxelReferencesView.DrawDock(aRoot, aState, aContext); return; }
		var Root = aRoot.RequireOpenPanel();
		var Height = Root.Draw.Size.Y - cTabHeight - mVoxelTools.Height(aState) - mVoxelChrome.StatusHeight;

		using var Panel = new mRef.tRef<tUIPanel>(
			Root with
			{
				Draw = new(
					(Root.Draw.Size.X - cAssetDockWidth, cTabHeight),
					(cAssetDockWidth, Height),
					new("asset-dock"),
					[new mUICommands.tFillRect(default, (cAssetDockWidth, Height), new(24, 30, 37))]
				),
				Input = aState.File.Dialog == mVoxelEditorFiles.tDialog.None ? Root.Input : mUIInput.tSnapshot.Empty,
				AutomationRequests =
				aState.File.Dialog == mVoxelEditorFiles.tDialog.None ? Root.AutomationRequests : [],
				IsRoot = false,
				Size = default,
			}
		);

		Panel.With<mUIButton.tStyle>(
			a => a with { PaddingX = 4, PaddingY = 4 },
			aP =>
			aP.AddListV(
				a => a with { Padding = tUIPadding.All(12), MinSpacing = 6 },
				aP =>
				{
					if (aState.Scene is { } Scene)
					{
						var Linked = Scene.Linked.GetValueOrDefault(Scene.AssetId);
						var Tags = mVoxelMetadata.Identity(Linked?.Asset);
						var Content = aP.RequireOpenPanel();
						var TextHeight = Content.GetStyle(() => mUIText.tStyle.Default).Resolve(Content).Height;
						var MetadataHeight = mVoxelMetadata.Height(Tags, cAssetDockWidth - 24, Content);
						var ButtonHeight = TextHeight + 8;
						var TileWidth = (cAssetDockWidth - 36) / 2f;
						
						// Keep the preview pinned at the same size in Items and Object,
						// leaving room for the search controls and a row of item cards.
						var Reserved = MetadataHeight + 3 * ButtonHeight + 2 * TextHeight
						+ MathF.Max(16, TextHeight + 4) + MathF.Max(25, TextHeight + 4) + 72
						+ TileWidth + 48 + 2 * (TextHeight - 8);
						
						var PreviewHeight = Math.Clamp(Height - Reserved, 64, cAssetDockWidth - 24);
						
						mVoxelThumbnails.Draw(
							aP,
							Linked == null
							? new() { Empty = true }
							: (
								aState.File.Dialog == mVoxelEditorFiles.tDialog.None
								? aState.Previews.GetFile(aContext.Renderer, Linked.Asset.Path)
								: aState.Previews.PeekFile(Linked.Asset.Path)
							),
							"scene-asset-preview",
							Linked?.Asset.Name ?? "No item selected",
							cAssetDockWidth - 24,
							PreviewHeight
						);
						
						mVoxelMetadata.Draw(
							aP,
							"asset-metadata",
							Tags,
							cAssetDockWidth - 24,
							MetadataHeight,
							aState.PreviewTags
						);

						aP.AddListH(
							a => a with { MinSpacing = 6 },
							aRow =>
							{
								if (aRow.AddButton(new("dock-items"), "Items"))
								{
									aState.Dock.Inspector = false;
									aState.ShowAssets = true;
								}
								
								if (aRow.AddButton(new("dock-inspector"), "Object"))
								{
									aState.Dock.Inspector = true;
								}
							}
						);

						if (!aState.ShowAssets)
						{
							aState.Dock.Inspector = true;
						}
					}

					if (aState.Scene != null && aState.Dock.Inspector)
					{
						var Document = aState.Documents[aState.ActiveDocument].Id;

						if (
							aState.InspectorDocument != Document
							|| aState.InspectorSelection != aState.Scene.Selected
						)
						{
							aState.InspectorScroll = 0;
							aState.InspectorDocument = Document;
							aState.InspectorSelection = aState.Scene.Selected;
						}

						mVoxelScrollUI.Pane(
							aP,
							"selected-object",
							cAssetDockWidth - 24,
							Height - mVoxelScrollUI.ContentHeight(aP) - 24,
							ref aState.InspectorScroll,
							out aState.InspectorScrollMax,
							aP =>
							aP.AddListV(
								a => a with { MinSpacing = 6 },
								aP => mVoxelSceneEditor.DrawInspector(aP, aState)
							)
						);
						
						return;
					}

					aP.AddText(
						$"{(aState.Scene?.Metrics ?? mVoxelMetrics.Read(aState.File.AssetsDirectory)).Meter} voxels = 1 m"
					);
					
					var Query = aState.Dock.Query;
					var ItemType = mVoxelItemFilter.Draw(aP, "dock-type-", aState.Dock.ItemType);
					
					if (ItemType != aState.Dock.ItemType)
					{
						aState.Dock.ItemType = ItemType;
						aState.Dock.Scroll = 0;
						CancelDrag(aState);
					}
					
					aP.AddTextInput(
						new("dock-filter"),
						ref aState.Dock.Query,
						"Name / Tags [tag]",
						a =>
						a with
						{
							Length = cAssetDockWidth - 24,
							FieldHeight = 25,
						}
					);
					
					if (Query != aState.Dock.Query)
					{
						aState.Dock.Scroll = 0;
					}

					aP.AddListH(
						a => a with { MinSpacing = 4 },
						aRow =>
						{
							foreach (
								var Tag in mVoxelAssets.SuggestTags(Items(aState), aState.Dock.Query).Take(2)
							)
							{
								if (
									aRow.AddButton(
										new("dock-tag-" + Tag),
										"[" + (Tag.Length > 9 ? Tag[..7] + ".." : Tag) + "]"
									)
								)
								{
									aState.Dock.Query = mVoxelAssets.CompleteTag(aState.Dock.Query, Tag);
									aState.Dock.Scroll = 0;
								}
							}

							if (aRow.AddButton(new("dock-clear"), "x"))
							{
								aState.Dock.Query = "";
								aState.Dock.Scroll = 0;
							}
						}
					);

					var Assets = Items(aState)
					.Where(a => mVoxelAssets.Matches(a, aState.Dock.Query))
					.ToArray();
					
					aP.AddText($"{Assets.Length} Items");

					mVoxelScrollUI.Grid(
						aP,
						"dock-grid",
						cAssetDockWidth - 24,
						Height - mVoxelScrollUI.ContentHeight(aP) - 24,
						Assets.Length,
						2,
						ref aState.Dock.Scroll,
						out aState.Dock.ScrollMax,
						(aCell, aIndex, aImageVisible) =>
						{
							var Asset = Assets[aIndex];
							
							var Image = aImageVisible
							? aState.File.Dialog == mVoxelEditorFiles.tDialog.None
							? aState.Thumbnails.GetFile(aContext.Renderer, Asset.Path)
							: aState.Thumbnails.PeekFile(Asset.Path)
							: new();
							
							if (
								mVoxelThumbnails.DrawTile(
									aCell,
									Image,
									("dock-item-" + Asset.Id, "dock-image-" + Asset.Id, "dock-choose-" + Asset.Id),
									Asset.Name,
									Asset.IsGroup ? $"{Asset.Id} .vgrp" : $"{Asset.Id} .vxx ({Asset.Edge}Â³)",
									aCell.RequireOpenPanel().Draw.Size.X,
									aState.Scene?.AssetId == Asset.Id,
									true
								)
							)
							{
								Choose(aState, Asset.Id);
							}
						}
					);
				}
			)
		);

		var Done = Panel.RequireOpenPanel();
		
		aRoot.Set(
			mUI.AddElementDraw(
				Root with
				{
					State = Done.State,
					AutomationRequests =
					aState.File.Dialog == mVoxelEditorFiles.tDialog.None
					? Done.AutomationRequests
					: Root.AutomationRequests,
					FocusOrderCurrent = Done.FocusOrderCurrent,
				},
				Done.Draw
			)
		);
	}

	internal static void Ghost(mRef.tRef<tUIPanel> aRoot, tWindowState aState, mUIContext.tUIContext aContext)
	{
		if (
			!Visible(aState)
			|| aState.Dock.DragId.Length == 0
			|| !aState.Dock.Moved
			|| aState.Mouse == null
			|| aState.File.Dialog != mVoxelEditorFiles.tDialog.None
		)
		{
			return;
		}
		
		var Asset = aState.Dock.Assets.FirstOrDefault(a => a.Id == aState.Dock.DragId);
		
		if (Asset == null)
		{
			return;
		}
		
		SDL.RenderCoordinatesFromWindow(
			aContext.Renderer,
			aState.Mouse.Value.X,
			aState.Mouse.Value.Y,
			out var X,
			out var Y
		);
		
		var Root = aRoot.RequireOpenPanel();
		
		using var Ghost = new mRef.tRef<tUIPanel>(
			Root with
			{
				Draw = new(
					(
						Math.Clamp(X + 12, 0, Math.Max(0, Root.Draw.Size.X - 80)),
						Math.Clamp(Y + 12, 0, Math.Max(0, Root.Draw.Size.Y - 80))
					),
					(80, 80),
					null,
					[]
				),
				IsRoot = false,
				Size = default,
			}
		);
		
		mVoxelThumbnails.Draw(
			Ghost,
			aState.Thumbnails.GetFile(aContext.Renderer, Asset.Path),
			"dock-drag-preview",
			Asset.Name,
			80,
			80,
			true
		);
		
		aRoot.Set(mUI.AddElementDraw(Root, Ghost.RequireOpenPanel().Draw));
	}
}