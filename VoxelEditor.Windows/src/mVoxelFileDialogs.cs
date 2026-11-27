using System;
using System.IO;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using static mVoxelEditorWin;

internal static partial class mVoxelEditorFiles
{
	internal static void DrawToolbar(mRef.tRef<tUIPanel> aP, tWindowState aState, mUIContext.tUIContext aContext)
	{
		var Name =
		aState.File.Path == null
		? aState.Scene == null
		? "Untitled"
		: "New scene"
		: Path.GetFileName(aState.File.Path);
		
		if (aState.File.Path != null && mVoxelAssets.TryParse(aState.File.Path, out var Info))
		{
			Name = Info.Name;
		}
		
		aP.AddText((Name.Length > 28 ? Name[..25] + "..." : Name) + (IsDirty(aState) ? " *" : ""));

		aP.AddListH(
			S => S with { MinSpacing = 6 },
			Row =>
			{
				if (mVoxelChrome.Button(Row, aState, "file-save", mVoxelIcons.tIcon.Save, "Save", "Save | Ctrl+S")) { Save(aState, aContext); }
				if (mVoxelChrome.Button(Row, aState, "file-save-all", mVoxelIcons.tIcon.SaveAll, "Save all", "Save all documents | Ctrl+Shift+S")) { SaveAll(aState, aContext); }
				if (mVoxelChrome.Button(Row, aState, "file-save-as", mVoxelIcons.tIcon.SaveAs, "Save as", "Save a copy under a new name")) { Save(aState, aContext, true); }
				if (mVoxelChrome.Button(Row, aState, "edit-undo", mVoxelIcons.tIcon.Undo, "Undo", "Undo | Ctrl+Z", aEnabled: aState.History.CanUndo)) { mVoxelHistory.Step(aState, false); }
				if (mVoxelChrome.Button(Row, aState, "edit-redo", mVoxelIcons.tIcon.Redo, "Redo", "Redo | Ctrl+Shift+Z", aEnabled: aState.History.CanRedo)) { mVoxelHistory.Step(aState, true); }
			}
		);

		if ((aState.Scene == null || mVoxelGroups.IsGroup(aState.File.Path)) && aState.File.Path != null && mVoxelAssets.TryParse(aState.File.Path, out var Asset))
		{
			if (aState.Scene != null || mVoxelSelection.HasSelection(aState) || mVoxelSelection.IsSelecting(aState)) { aP.AddText("ID: " + Asset.Id); }

			if (aP.AddButton(new("file-rename"), "Edit name / tags"))
			{
				aState.File.Name = Asset.Name;
				aState.File.Tags = tText.Join(", ", Asset.Tags);
				aState.File.SaveId = Asset.Id;
				aState.File.Dialog = tDialog.Rename;
				CancelInteraction(aState);
			}
		}

		if (aState.File.Error.Length > 0)
		{
			aP.AddText(
				aState.File.Error[..Math.Min(34, aState.File.Error.Length)],
				a =>
				a with
				{
					Color = new(255, 128, 128),
				}
			);
		}
	}

	internal static void DrawDialog(
		mRef.tRef<tUIPanel> aRoot,
		tWindowState aState,
		mUIContext.tUIContext aContext,
		mUIInput.tSnapshot aInput
	)
	{
		var State = aState.File;
		
		if (State.Dialog == tDialog.None)
		{
			return;
		}
		
		var Root = aRoot.RequireOpenPanel();
		var Browser = State.Dialog == tDialog.Open;
		
		var Size = (
			X: MathF.Min(Browser ? 1180 : 520, Root.Draw.Size.X - 24),
			Y: MathF.Min(
				Browser ? 860
				: State.Dialog is tDialog.New or tDialog.SaveAs or tDialog.Rename or tDialog.Group ? 350
				: 220,
				Root.Draw.Size.Y - 24
			)
		);
		
		var Pos = ((Root.Draw.Size.X - Size.X) / 2, (Root.Draw.Size.Y - Size.Y) / 2);
		var Enter = aInput.IsPressed(SDL3.SDL.Keycode.Return) || aInput.IsPressed(SDL3.SDL.Keycode.KpEnter);

		using var Dialog = new mRef.tRef<tUIPanel>(
			Root with
			{
				Input = aInput,
				Draw = new(
					Pos,
					Size,
					null,
					[
						new mUICommands.tFillRect(default, Size, new(24, 30, 37)),
						new mUICommands.tDrawStrokeRect(default, Size, new(248, 216, 105)),
					]
				),
				FocusOrderCurrent = [],
				IsRoot = false,
				Size = default,
			}
		);

		Dialog.With<mUIButton.tStyle>(
			a => a with { PaddingX = 8, PaddingY = 5 },
			aP =>
			aP.AddListV(
				a => a with { Padding = tUIPadding.All(16), MinSpacing = Browser ? 6 : 8 },
				aP =>
				{
					switch (State.Dialog)
					{
						case tDialog.New:
						aP.AddText("New file in a separate tab");

						aP.AddListH(
							a => a with { MinSpacing = 4 },
							aRow =>
							{
								if (aRow.AddButton(new("file-new-sprite"), "Voxel model"))
								{
									State.NewScene = false;
								}
								
								if (aRow.AddButton(new("file-new-scene"), "Scene (.venv)"))
								{
									State.NewScene = true;
								}
							}
						);

						aP.AddText(
							State.NewScene ? "Empty environment with linked assets" : "Empty voxel model"
						);

						if (!State.NewScene)
						{
							aP.AddTextInput(
								new("file-edge"),
								ref State.NewEdge,
								$"Edge length (1-{mVoxelSprite.cMaxEdge})",
								a => a with { Length = Size.X - 32 }
							);

							aP.AddListH(
								a => a with { MinSpacing = 4 },
								aRow =>
								{
									foreach (var Edge in new[] { 1, 2, 4, 8, 16, 32, 64, 128, 256 })
									{
										if (aRow.AddButton(new($"file-size-{Edge}"), Edge.ToString()))
										{
											State.NewEdge = Edge.ToString();
										}
									}
								}
							);
						}

						if (
							aP.AddButton(new("file-create"), "Create")
							|| Enter && Root.State.Focus == new tUIId("file-edge")
						)
						{
							New(aState);
						}
						
						break;
						case tDialog.Open:
						if (State.MissingInstance >= 0)
						{
							aP.AddText("Missing object: " + State.MissingId);
							
							aP.AddListH(
								a => a with { MinSpacing = 6 },
								Row =>
								{
									if (Row.AddButton(new("missing-scope-one"), "This object", Style => Style with { BackgroundStyle = Style.BackgroundStyle with { Color = !State.MissingAll ? new(30, 131, 188) : new(35, 50, 63) } })) { State.MissingAll = false; }
									if (Row.AddButton(new("missing-scope-all"), "All matching objects", Style => Style with { BackgroundStyle = Style.BackgroundStyle with { Color = State.MissingAll ? new(30, 131, 188) : new(35, 50, 63) } })) { State.MissingAll = true; }
									if (Row.AddButton(new("missing-remove"), "Remove placeholder")) { mVoxelMissingAssets.Remove(aState); Cancel(aState); }
								}
							);
							
							if (State.Dialog == tDialog.None) { break; }
							aP.AddText($"Affected objects: {mVoxelMissingAssets.Targets(aState).Length}");
						}
						
						DrawBrowser(aP, aState, aContext, Size);
						
						if (
							aP.AddButton(
								new("file-open-confirm"),
								State.MissingInstance >= 0 ? "Replace" : State.SelectingAsset ? "Use asset" : "Open in tab"
							)
							|| Enter && Root.State.Focus == new tUIId("file-name")
						)
						{
							Open(aState);
						}
						
						break;
						case tDialog.SaveAs:
						case tDialog.Rename:
						case tDialog.Group:
						var Renaming = State.Dialog == tDialog.Rename;
						var Grouping = State.Dialog == tDialog.Group;
						
						aP.AddText(
							Grouping ? "Save selection as voxel group (.vgrp)" : Renaming
							? "Edit name / tags (preserve ID)"
							: "Save as | " + Path.GetFileName(State.AssetsDirectory)
						);
						
						aP.AddTextInput(
							new("file-name"),
							ref State.Name,
							"Name",
							a =>
							a with
							{
								Length = Size.X - 32,
							}
						);

						if (Grouping || (aState.Scene == null || mVoxelGroups.IsGroup(State.Path)) && UsesAssetName(aState))
						{
							aP.AddText("ID: " + State.SaveId);
							
							aP.AddTextInput(
								new("file-tags"),
								ref State.Tags,
								"Tags, separated by commas",
								a =>
								a with
								{
									Length = Size.X - 32,
								}
							);
						}
						else
						{
							aP.AddText(
								aState.Scene != null
								? "Extension: .venv"
								: $".vxx / {aState.Editor.TargetBlock.GetLength(0)}Â³ voxels"
							);
						}

						if (
							aP.AddButton(
								new(Grouping ? "file-group-confirm" : Renaming ? "file-rename-confirm" : "file-save-confirm"),
								Renaming ? "Rename" : "Save"
							)
							|| Enter && Root.State.Focus == new tUIId("file-name")
						)
						{
							if (Grouping)
							{
								Try(aState, () => mVoxelSceneEditor.CreateGroup(aState, State.Name, ParseTags(State.Tags), State.SaveId));
							}
							else if (Renaming)
							{
								Rename(aState);
							}
							else
							{
								Try(
									aState,
									() =>
									{
										var Path = AssetPath(aState, State.Name, true);
										
										if (File.Exists(Path))
										{
											State.OverwritePath = Path;
											State.Dialog = tDialog.Overwrite;
										}
										else
										{
											SaveTo(aState, aContext, Path);
										}
									}
								);
							}
						}

						break;
						case tDialog.Unsaved:
						aP.AddText("Unsaved changes in this tab");
						aP.AddText("Save before closing?");
						
						if (aP.AddButton(new("file-unsaved-save"), "Save"))
						{
							Save(aState, aContext);
						}

						if (aP.AddButton(new("file-unsaved-discard"), "Discard"))
						{
							if (State.Pending == tAction.Close)
							{
								mVoxelDocuments.RemoveActive(aState);
								State.Pending = tAction.Close;
							}
							
							Continue(aState, aContext);
						}

						break;
						case tDialog.Overwrite:
						aP.AddText("File already exists");
						aP.AddText("Replace existing file?");
						
						if (aP.AddButton(new("file-overwrite"), "Replace"))
						{
							SaveTo(aState, aContext, State.OverwritePath!);
						}
						
						break;
					}

					if (aP.AddButton(new("file-cancel"), "Cancel"))
					{
						Cancel(aState);
					}
					
					for (var Start = 0; Start < Math.Min(150, State.Error.Length); Start += 50)
					{
						aP.AddText(
							State.Error.Substring(Start, Math.Min(50, State.Error.Length - Start)),
							a =>
							a with
							{
								Color = new(255, 128, 128),
							}
						);
					}
				}
			)
		);

		var Panel = Dialog.RequireOpenPanel();
		
		aRoot.Set(
			mUI.AddElementDraw(
				Root with
				{
					State = Panel.State,
					AutomationRequests = Panel.AutomationRequests,
					FocusOrderCurrent = Panel.FocusOrderCurrent,
				},
				Panel.Draw
			)
		);
	}

	private static void DrawBrowser(
		mRef.tRef<tUIPanel> aP,
		tWindowState aState,
		mUIContext.tUIContext aContext,
		(tReal32 X, tReal32 Y) aSize
	)
	{
		var State = aState.File;
		
		aP.AddText(
			(
				State.SelectingAsset ? "Asset for the scene"
				: State.OpenScenes ? "Open scene"
				: "Open voxel model"
			)
			+ " | "
			+ Path.GetFileName(BrowserDirectory(State))
		);

		if (!State.SelectingAsset && AssetDirectories(aState) is { Length: > 1 } Directories)
		{
			aP.AddListH(
				a => a with { MinSpacing = 4 },
				aRow =>
				{
					foreach (var Directory in Directories)
					{
						if (aRow.AddButton(new("file-set-" + Path.GetFileName(Directory)), Path.GetFileName(Directory)))
						{
							BrowseAssets(aState, Directory);
						}
					}
				}
			);
		}

		var OldQuery = State.Query;
		
		aP.AddTextInput(
			new("file-filter"),
			ref State.Query,
			State.OpenScenes ? "Search scene names" : "Search / tags: [wohnen] [holz] | Tab / Enter completes",
			a => a with { Length = aSize.X - 32, FieldHeight = 26 }
		);
		
		if (OldQuery != State.Query)
		{
			State.Scroll = 0;
		}

		if (!State.OpenScenes)
		{
			var Assets = mVoxelAssets.Scan(BrowserDirectory(State));

			aP.AddListH(
				a => a with { MinSpacing = 4 },
				aRow =>
				{
					aRow.AddText("Tags:");

					foreach (
						var Tag in mVoxelAssets
						.SuggestTags(Assets, State.Query)
						.Take(Math.Clamp((tInt32)(aSize.X - 100) / 110, 1, 4))
					)
					{
						if (
							aRow.AddButton(
								new("tag-" + Tag),
								"[" + (Tag.Length > 10 ? Tag[..8] + ".." : Tag) + "]",
								a => a with { PaddingX = 4, PaddingY = 4 }
							)
						)
						{
							State.Query = mVoxelAssets.CompleteTag(State.Query, Tag);
							State.Scroll = 0;
						}
					}

					if (aRow.AddButton(new("file-filter-clear"), "x", a => a with { PaddingX = 4, PaddingY = 4 }))
					{
						State.Query = "";
						State.Scroll = 0;
					}
				}
			);
		}
		else if (aP.AddButton(new("file-filter-clear"), "Clear filter", a => a with { PaddingY = 4 }))
		{
			State.Query = "";
			State.Scroll = 0;
		}

		var Entries = Filtered(aState);
		var Columns = Math.Clamp((tInt32)(aSize.X - 32) / 140, 1, 8);
		var ErrorLines = (Math.Min(150, State.Error.Length) + 49) / 50;
		var TextPanel = aP.RequireOpenPanel();
		var TextHeight = TextPanel.GetStyle(() => mUIText.tStyle.Default).Resolve(TextPanel).Height;
		var FooterHeight = State.MissingInstance >= 0 ? 4 * TextHeight + 96 : 146;
		var GridHeight = MathF.Max(40, aSize.Y - mVoxelScrollUI.ContentHeight(aP) - FooterHeight - ErrorLines * 14);
		aP.AddText($"{Entries.Length} results | Double-click: load");

		mVoxelScrollUI.Grid(
			aP,
			"file-grid",
			aSize.X - 32,
			GridHeight,
			Entries.Length,
			Columns,
			ref State.Scroll,
			out State.ScrollMax,
			(aCell, aIndex, aImageVisible) =>
			{
				var Name = Entries[aIndex];
				var HasId = mVoxelAssets.TryParse(Name, out var Asset);
				
				var Preview = aImageVisible
				? aState.Thumbnails.GetFile(aContext.Renderer, Path.Combine(BrowserDirectory(State), Name))
				: new();
				
				var Label = HasId ? Asset.Name : Path.GetFileNameWithoutExtension(Name);
				
				var Detail =
				State.OpenScenes ? ".venv"
				: HasId ? Asset.IsGroup ? $"{Asset.Id} .vgrp" : $"{Asset.Id} .vxx ({Asset.Edge}Â³)"
				: Path.GetExtension(Name);
				
				if (
					mVoxelThumbnails.DrawTile(
						aCell,
						Preview,
						("file-item-" + Name, "preview-" + Name, "asset-" + Name),
						Label,
						Detail,
						aCell.RequireOpenPanel().Draw.Size.X,
						State.Name == Name,
						true
					)
				)
				{
					State.Name = Name;
				}
			}
		);

		aP.AddTextInput(
			new("file-name"),
			ref State.Name,
			"Selection / File name",
			a =>
			a with
			{
				Length = aSize.X - 32,
				FieldHeight = 26,
			}
		);
	}
}