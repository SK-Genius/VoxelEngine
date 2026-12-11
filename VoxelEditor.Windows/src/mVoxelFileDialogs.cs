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

			if (mVoxelChrome.Button(aP, aState, "file-rename", mVoxelIcons.tIcon.Rename, "Edit name / tags", "Edit name / tags"))
			{
				aState.File.Name = Asset.Name;
				aState.File.Tags = tText.Join(", ", Asset.Tags);
				aState.File.SaveId = Asset.Id;
				aState.File.Dialog = tDialog.Rename;
				CancelInteraction(aState);
			}
		}

		if (aState.Scene == null && aState.Animation is not { ShowTimeline: true } && mVoxelChrome.Button(aP, aState, "animation-create", mVoxelIcons.tIcon.Timeline, "Open animation timeline", "Open animation timeline")) { mVoxelAnimationEditor.Convert(aState); }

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
		var Opening = State.Dialog != State.DrawnDialog;
		State.DrawnDialog = State.Dialog;
		
		if (State.Dialog == tDialog.None)
		{
			return;
		}
		
		var Root = aRoot.RequireOpenPanel();
		var Focus = Opening ? InitialFocus(State) : Root.State.Focus;
		tUIId? NextFocus = null;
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
		var Enter = !Opening && (aInput.IsPressed(SDL3.SDL.Keycode.Return) || aInput.IsPressed(SDL3.SDL.Keycode.KpEnter));
		if (Opening) { aInput = aInput with { KeysPressed = aInput.KeysPressed.Remove(SDL3.SDL.Keycode.Return).Remove(SDL3.SDL.Keycode.KpEnter) }; }

		using var Dialog = new mRef.tRef<tUIPanel>(
			Root with
			{
				Input = aInput,
				State = Root.State with { Focus = Focus },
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
						case tDialog.ImportMesh:
						aP.AddText("Import 3D Mesh Model");
						aP.AddTextInput(new("mesh-import-path"), ref State.MeshPath, "OBJ / GLB / glTF file path", T => T with { Length = Size.X - 32 });
						
						if (mVoxelChrome.Button(aP, aState, "mesh-import-browse", mVoxelIcons.tIcon.Folder, "Browse for a mesh", "Browse for an OBJ, GLB or glTF file", aCaption: "Browse..."))
						{
							using var Picker = new System.Windows.Forms.OpenFileDialog { Filter = "3D meshes (*.obj;*.glb;*.gltf)|*.obj;*.glb;*.gltf", CheckFileExists = true };
							if (Picker.ShowDialog() == System.Windows.Forms.DialogResult.OK) { State.MeshPath = Picker.FileName; }
						}
						
						if (mVoxelChrome.Button(aP, aState, "mesh-import-open", mVoxelIcons.tIcon.Open, "Open mesh preview", "Open mesh preview | Enter", aCaption: "Open preview") || Enter && (Focus == null || Focus == new tUIId("mesh-import-path"))) { mVoxelMeshImport.Open(aState, State.MeshPath); }
						if (State.Error.Length > 0) { aP.AddText(State.Error, T => T with { Color = new(255, 128, 128) }); }
						break;
						case tDialog.LibraryDelete:
						mVoxelLibrary.DrawDeleteDialog(aP, aState, Size.X - 32);
						break;
						case tDialog.New:
						aP.AddText("New file in a separate tab");

						aP.AddListH(
							a => a with { MinSpacing = 4 },
							aRow =>
							{
								if (mVoxelChrome.Button(aRow, aState, "file-new-sprite", mVoxelIcons.tIcon.Voxel, "Voxel model", "New voxel model", !State.NewScene && !State.NewAnimation, aCaption: "Voxel"))
								{
									State.NewScene = false;
									State.NewAnimation = false;
									NextFocus = new("file-edge");
								}
								
								if (mVoxelChrome.Button(aRow, aState, "file-new-scene", mVoxelIcons.tIcon.Scene, "Scene", "New scene (.venv)", State.NewScene, aCaption: "Scene"))
								{
									State.NewScene = true;
									State.NewAnimation = false;
									NextFocus = new("file-create");
								}
								
								if (mVoxelChrome.Button(aRow, aState, "file-new-animation", mVoxelIcons.tIcon.Timeline, "Animation", "New animation (.van)", State.NewAnimation, aCaption: "Animation")) { State.NewScene = false; State.NewAnimation = true; NextFocus = new("file-edge"); }
							}
						);

						aP.AddText(
							State.NewScene ? "Empty environment with linked assets" : State.NewAnimation ? "Empty voxel animation" : "Empty voxel model"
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
							mVoxelChrome.Button(aP, aState, "file-create", mVoxelIcons.tIcon.Add, "Create", "Create document | Enter", aCaption: "Create")
							|| Enter && (Focus == null || Focus == new tUIId("file-edge"))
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
									if (mVoxelChrome.Button(Row, aState, "missing-remove", mVoxelIcons.tIcon.Delete, "Remove placeholder", "Remove the missing object placeholder")) { mVoxelMissingAssets.Remove(aState); Cancel(aState); }
								}
							);
							
							if (State.Dialog == tDialog.None) { break; }
							aP.AddText($"Affected objects: {mVoxelMissingAssets.Targets(aState).Length}");
						}
						
						DrawBrowser(aP, aState, aContext, Size);
						
						if (
							mVoxelChrome.Button(
								aP,
								aState,
								"file-open-confirm",
								mVoxelIcons.tIcon.Open,
								State.MissingInstance >= 0 ? "Replace object" : State.SelectingAsset ? "Use asset" : "Open in tab",
								"Open the selected file | Enter",
								aCaption: State.MissingInstance >= 0 ? "Replace" : State.SelectingAsset ? "Use asset" : "Open"
							)
							|| Enter && Focus == new tUIId("file-name")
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
								: $"{(aState.Animation == null ? mVoxelSprite.cExtension : mVoxelAnimation.cExtension)} / {aState.Editor.TargetBlock.GetLength(0)}Â³ voxels"
							);
						}

						if (
							mVoxelChrome.Button(
								aP,
								aState,
								Grouping ? "file-group-confirm" : Renaming ? "file-rename-confirm" : "file-save-confirm",
								Renaming ? mVoxelIcons.tIcon.Rename : mVoxelIcons.tIcon.Save,
								Renaming ? "Rename" : "Save",
								Renaming ? "Save name and tags | Enter" : "Save | Enter",
								aCaption: Renaming ? "Rename" : "Save"
							)
							|| Enter && (Focus == null || Focus?.Value is "file-name" or "file-tags")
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
						
						if (mVoxelChrome.Button(aP, aState, "file-unsaved-save", mVoxelIcons.tIcon.Save, "Save", "Save before closing | Enter", aCaption: "Save") || Enter && Focus == null)
						{
							Save(aState, aContext);
						}

						if (mVoxelChrome.Button(aP, aState, "file-unsaved-discard", mVoxelIcons.tIcon.Delete, "Discard changes", "Close without saving changes", aCaption: "Discard changes"))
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
						
						if (mVoxelChrome.Button(aP, aState, "file-overwrite", mVoxelIcons.tIcon.SaveAs, "Replace existing file", "Replace existing file", aCaption: "Replace"))
						{
							SaveTo(aState, aContext, State.OverwritePath!);
						}
						
						break;
					}

					if (State.Dialog != tDialog.None && mVoxelChrome.Button(aP, aState, State.Dialog == tDialog.ImportMesh ? "mesh-import-cancel" : "file-cancel", mVoxelIcons.tIcon.Close, "Cancel", "Cancel dialog | Esc", aCaption: "Cancel"))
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
					State = State.Dialog == tDialog.New && NextFocus is { } Next ? Panel.State with { Focus = Next } : Panel.State,
					AutomationRequests = Panel.AutomationRequests,
					FocusOrderCurrent = Panel.FocusOrderCurrent,
				},
				Panel.Draw
			)
		);
	}

	private static tUIId? InitialFocus(tFileState aState) => aState.Dialog switch
	{
		tDialog.ImportMesh => new("mesh-import-path"),
		tDialog.New when !aState.NewScene => new("file-edge"),
		tDialog.SaveAs or tDialog.Rename or tDialog.Group => new("file-name"),
		_ => null,
	};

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

					if (mVoxelChrome.Button(aRow, aState, "file-filter-clear", mVoxelIcons.tIcon.Close, "Clear filter", "Clear the file and tag filter", aWidth: 28, aHeight: 28))
					{
						State.Query = "";
						State.Scroll = 0;
					}
				}
			);
		}
		else if (mVoxelChrome.Button(aP, aState, "file-filter-clear", mVoxelIcons.tIcon.Close, "Clear filter", "Clear the file filter", aWidth: 28, aHeight: 28))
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
				: HasId ? Asset.IsGroup ? $"{Asset.Id} .vgrp" : $"{Asset.Id} {Path.GetExtension(Asset.Path)} ({Asset.Edge}Â³)"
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