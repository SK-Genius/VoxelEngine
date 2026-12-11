using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Collections.Generic;
using System.Threading.Tasks;
using ImGUI;
using ImGUI.SDL3;
using Microsoft.VisualBasic.FileIO;
using SDL3;
using static mVoxelEditorWin;
using static mVoxelRenderer;
using static mVoxelEditorFiles.tDialog;

internal static partial class mVoxelLibrary
{
	internal readonly record struct tVariant(tText Id, tText Label, tInt32 Orientation, tSmoothingMode? Mode = null);

	private const tInt32 cToolColumns = 3;

	private static readonly tVariant[] cRotations = new[] { (Turns: 1, Id: "plus", Label: "+90"), (Turns: 2, Id: "half", Label: "180"), (Turns: -1, Id: "minus", Label: "-90") }.SelectMany(
		Rotation => Enumerable.Range(0, cToolColumns).Select(
			Axis => new tVariant(
				$"rotate-{(tChar)('x' + Axis)}-{Rotation.Id}",
				$"{(tChar)('X' + Axis)} {Rotation.Label}",
				mVoxelOrientation.Turn(0, Axis, Rotation.Turns)
			)
		)
	).ToArray();
	
	private static readonly tVariant[] cMirrors = Enumerable.Range(0, cToolColumns).Select(
		Axis =>
		new tVariant($"mirror-{(tChar)('x' + Axis)}", $"Mirror {(tChar)('X' + Axis)}", mVoxelOrientation.Mirror(0, Axis))
	).ToArray();
	
	private static readonly tVariant[] cSmoothing = Enum.GetValues<tSmoothingMode>().Select(
		Mode =>
		new tVariant("smooth-" + Mode, SmoothingName(Mode), 0, Mode)
	).ToArray();
	
	private static readonly tVariant[] cVariants = [.. cRotations, .. cMirrors, .. cSmoothing];

	internal sealed class tTools(mVoxelAnimation.tClip aClip, tNat8[] aHash) : IDisposable
	{
		internal readonly mVoxelAnimation.tClip Clip = aClip;
		internal readonly tNat8[] Hash = aHash;
		internal readonly mVoxelThumbnails.tImage?[] Images = new mVoxelThumbnails.tImage?[cVariants.Length];
		internal tInt32 Next;

		public void Dispose()
		{
			foreach (var Image in Images) { Image?.Dispose(); }
		}
	}

	internal sealed class tDock
	{
		internal tText Path = "";
		internal tText Name = "";
		internal tText Tag = "";
		internal tText Error = "";
		internal tText PreviewError = "";
		internal tReal32 Scroll;
		internal tReal32 ScrollMax;
		internal tReal32 TagScroll;
		internal tReal32 TagScrollMax;
		internal tBool Reload;
		internal (tText Path, Task<tTools> Work)? Load;
	}

	private static readonly mVoxelThumbnails.tImage cLoading = new() { Loading = true };
	private static readonly mVoxelThumbnails.tImage cFailed = new() { Error = "Preview unavailable." };

	private static void DrawDock(mRef.tRef<tUIPanel> aPanel, tWindowState aState, mUIContext.tUIContext aContext, tText aPath, tReal32 aWidth, tReal32 aHeight)
	{
		var State = aState.Library;
		var Dock = State.Dock;
		
		if (Dock.Path != aPath)
		{
			Dock.Path = aPath;
			Dock.Name = aPath.Length == 0 ? "" : Info(aPath).Name;
			Dock.Tag = Dock.Error = "";
			Dock.Scroll = Dock.TagScroll = 0;
			Dock.Reload = true;
		}

		if (Dock.Reload)
		{
			State.ClearTools();
			Dock.Reload = false;
			Dock.PreviewError = "";
		}

		if (aPath.Length == 0)
		{
			aPanel.AddListV(a => a with { Padding = tUIPadding.All(12) }, Body => Body.AddText("Select an item"));
			return;
		}

		var Asset = Info(aPath);
		var Editable = aState.File.Dialog == mVoxelEditorFiles.tDialog.None;
		var Voxel = mVoxelAnimation.IsFile(aPath);
		if (Voxel && Editable) { PreparePreviews(aState, aContext, aPath); }

		mVoxelScrollUI.Pane(
			aPanel,
			"library-dock-scroll",
			aWidth,
			aHeight,
			ref Dock.Scroll,
			out Dock.ScrollMax,
			Body =>
			Body.AddListV(
				a => a with { Padding = tUIPadding.All(12), MinSpacing = 7 },
				Body =>
				{
					var Width = aWidth - 28;
					var Panel = Body.RequireOpenPanel();
					var Enter = Panel.Input.IsPressed(SDL.Keycode.Return) || Panel.Input.IsPressed(SDL.Keycode.KpEnter);
					var Focus = Panel.State.Focus;
					Body.AddText(Asset.Id.Length == 0 ? Path.GetExtension(aPath) : Asset.Id + "  " + Path.GetExtension(aPath));
					aState.Chrome.Hints[new("library-edit-name")] = "Name | Enter: save | Esc: discard";
					Body.AddTextInput(new("library-edit-name"), ref Dock.Name, "Name", a => a with { Length = Width });
					
					if (Enter && Focus == new tUIId("library-edit-name"))
					{
						RunDockAction(aState, () => RenameFile(aState, Asset, Dock.Name, Asset.Tags));
					}

					Body.AddText("Tags");
					
					mVoxelScrollUI.Horizontal(
						Body,
						"library-edit-tags",
						Width,
						38,
						ref Dock.TagScroll,
						out Dock.TagScrollMax,
						Tags =>
						Tags.AddListH(
							a => a with { MinSpacing = 4 },
							Row =>
							{
								foreach (var Tag in Asset.Tags)
								{
									if (Row.AddButton(new("library-edit-tag-remove-" + Tag), Tag + " x"))
									{
										RunDockAction(aState, () => RenameFile(aState, Asset, Asset.Name, Asset.Tags.Where(a => a != Tag)));
									}
								}
							}
						)
					);

					Body.AddListH(
						a => a with { MinSpacing = 6 },
						Row =>
						{
							Row.AddTextInput(new("library-new-tag"), ref Dock.Tag, "Add tag", a => a with { Length = Math.Max(32, Width - 62) });
							
							if (mVoxelChrome.Button(Row, aState, "library-edit-tag-add", mVoxelIcons.tIcon.Tag, "Add tag", "Add tag | Enter", aWidth: 28, aHeight: 28) || Enter && Focus == new tUIId("library-new-tag"))
							{
								var Tag = Dock.Tag.Trim();
								
								if (Tag.Length > 0 && RunDockAction(aState, () => RenameFile(aState, Asset, Asset.Name, Asset.Tags.Append(Tag))))
								{
									Dock.Tag = "";
								}
							}
						}
					);

					if (mVoxelChrome.Button(Body, aState, "library-delete", mVoxelIcons.tIcon.Delete, "Delete asset", "Move selected asset to the Recycle Bin"))
					{
						aState.File.LibraryPath = aPath;
						aState.File.Dialog = LibraryDelete;
						mVoxelEditorFiles.CancelInteraction(aState);
					}

					if (Dock.Error.Length > 0) { Body.AddText(Panel.GetStyle(() => mUIText.tStyle.Default).Resolve(Panel).Ellipsize(Dock.Error, Width), a => a with { Color = new(255, 128, 128) }); }
					if (Voxel) { DrawTools(Body, aState, aPath, Width, aHeight - 24 - mVoxelScrollUI.ContentHeight(Body, 7)); }
				}
			)
		);
	}

	internal static void DiscardDockField(tWindowState aState, tUIId? aFocus)
	{
		var Dock = aState.Library.Dock;
		if (aFocus?.Value == "library-edit-name" && Dock.Path.Length > 0) { Dock.Name = Info(Dock.Path).Name; Dock.Error = ""; }
		if (aFocus?.Value == "library-new-tag") { Dock.Tag = ""; Dock.Error = ""; }
	}

	private static tBool RunDockAction(tWindowState aState, Action aAction)
	{
		mVoxelEditorFiles.Try(aState, aAction);
		aState.Library.Dock.Error = aState.File.Error;
		return aState.File.Error.Length == 0;
	}

	private static void PreparePreviews(tWindowState aState, mUIContext.tUIContext aContext, tText aPath)
	{
		var State = aState.Library;
		var Dock = State.Dock;
		
		if (Dock.Load is { } Load && Load.Work.IsCompleted)
		{
			Dock.Load = null;
			
			if (Load.Path == aPath)
			{
				if (Load.Work.IsCompletedSuccessfully) { State.Tools = Load.Work.Result; }
				else { Dock.PreviewError = Load.Work.Exception?.GetBaseException().Message ?? "Preview unavailable."; }
			}
			else { _ = Load.Work.Exception; }
		}

		if (State.Tools == null && Dock.Load == null && Dock.PreviewError.Length == 0)
		{
			Dock.Load = (
				aPath,
				Task.Run(
					() =>
					{
						var Bytes = File.ReadAllBytes(aPath);
						return new tTools(mVoxelAnimation.Decode(Bytes), SHA256.HashData(Bytes));
					}
				)
			);
		}

		if (State.Tools is not { } Tools || Tools.Next == cVariants.Length) { return; }
		var Variant = cVariants[Tools.Next];
		
		try { Tools.Images[Tools.Next] = aState.Previews.CreateVariant(aContext.Renderer, Tools.Clip.Frames[0].Voxels, Variant.Orientation, Variant.Mode); }
		catch (Exception Error) when (Error is IOException or InvalidOperationException or NotSupportedException or ArgumentException)
		{ Tools.Images[Tools.Next] = new() { Error = Error.Message }; }
		
		Tools.Next++;
	}

	private static void DrawTools(mRef.tRef<tUIPanel> aPanel, tWindowState aState, tText aPath, tReal32 aWidth, tReal32 aHeight)
	{
		var Tools = aState.Library.Tools;
		var Error = aState.Library.Dock.PreviewError;
		var Panel = aPanel.RequireOpenPanel();
		var TextStyle = Panel.GetStyle(() => mUIText.tStyle.Default).Resolve(Panel);
		var Rows = cVariants.Length / cToolColumns;
		var Width = Math.Min((aWidth - 4 * (cToolColumns - 1)) / cToolColumns, Math.Clamp((aHeight - TextStyle.Height - 7) / Rows - TextStyle.Height - 18, 48, 96));
		aPanel.AddText("Rotate / Mirror / Smoothing");
		
		if (Error.Length > 0)
		{
			aPanel.AddText(TextStyle.Ellipsize(Error, aWidth));
		}

		for (var Start = 0; Start < cVariants.Length; Start += cToolColumns)
		{
			aPanel.AddListH(
				a => a with { MinSpacing = 4 },
				Row =>
				{
					for (var Index = Start; Index < Start + cToolColumns; Index++)
					{
						var Variant = cVariants[Index];
						var Id = "library-voxel-" + Variant.Id;
						var Image = Tools?.Images[Index];
						var Active = Variant.Mode is { } Mode && Tools != null && CustomColors(Tools.Clip.Frames[0].Voxels).SmoothMode == Mode;
						
						if (mVoxelThumbnails.DrawTile(Row, Image ?? (Error.Length == 0 ? cLoading : cFailed), (Id, Id + "-preview", Id + "-select"), Variant.Label, "", Width, Active, true) && Image != null)
						{
							if (Image.Error is { } Failure) { aState.Library.Dock.Error = Failure; }
							else { RunDockAction(aState, () => SaveVariant(aState, aPath, Tools!, Variant)); }
						}
					}
				}
			);
		}
	}

	internal static void DrawDeleteDialog(mRef.tRef<tUIPanel> aPanel, tWindowState aState, tReal32 aWidth)
	{
		var PathName = aState.File.LibraryPath!;
		var Panel = aPanel.RequireOpenPanel();
		aPanel.AddText(Panel.GetStyle(() => mUIText.tStyle.Default).Resolve(Panel).Ellipsize(Path.GetFileName(PathName), aWidth));
		aPanel.AddText("Move the selected file to the Recycle Bin?");
		
		if (mVoxelChrome.Button(aPanel, aState, "library-delete-confirm", mVoxelIcons.tIcon.Delete, "Move to Recycle Bin", "Move to Recycle Bin", aCaption: "Move to Recycle Bin"))
		{
			mVoxelEditorFiles.Try(
				aState,
				() =>
				{
					RequireClosed(aState, PathName);
					
					try { FileSystem.DeleteFile(PathName, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin); }
					catch (OperationCanceledException) { return; }
					
					FinishFileAction(aState, PathName, "");
					mVoxelEditorFiles.Cancel(aState);
				}
			);
		}
	}


	private static void RequireClosed(tWindowState aState, tText aPath)
	{
		if (aState.Documents.Any(Doc => tText.Equals(Doc.Path, aPath, StringComparison.OrdinalIgnoreCase)))
		{
			throw new ArgumentException("Close the selected file's editor tab before changing its contents or deleting it.");
		}
	}

	private static void RenameFile(tWindowState aState, mVoxelAssets.tAsset aAsset, tText aName, IEnumerable<tText> aTags)
	{
		var Name = mVoxelAssets.TaggedName(aName, aTags);
		var FileName = (aAsset.Id.Length == 0 ? "" : aAsset.Id + "_") + Name + Path.GetExtension(aAsset.Path);
		var Destination = Path.Combine(Path.GetDirectoryName(aAsset.Path)!, FileName);
		if (tText.Equals(aAsset.Path, Destination, StringComparison.Ordinal)) { return; }
		File.Move(aAsset.Path, Destination);
		FinishFileAction(aState, aAsset.Path, Destination);
	}

	private static void SaveVariant(tWindowState aState, tText aPath, tTools aTools, tVariant aVariant)
	{
		RequireClosed(aState, aPath);
		
		if (!SHA256.HashData(File.ReadAllBytes(aPath)).AsSpan().SequenceEqual(aTools.Hash))
		{
			aState.Library.Dock.Reload = true;
			throw new IOException("The file changed on disk. Refreshing previews.");
		}

		var Clip = aTools.Clip.CopySettings();
		
		foreach (var Frame in aTools.Clip.Frames)
		{
			var Voxels = aVariant.Orientation == 0 ? CloneVoxels(Frame.Voxels) : mVoxelEnvironment.Transform(Frame.Voxels, aVariant.Orientation);
			if (aVariant.Mode is { } Mode) { CustomColors(Voxels).SmoothMode = Mode; }
			Clip.Frames.Add(new() { Voxels = Voxels, Reference = Frame.Reference });
		}

		mVoxelAnimation.Save(aPath, Clip);
		aState.Library.Dock.Reload = true;
		FinishFileAction(aState, aPath, aPath);
	}

	private static void FinishFileAction(tWindowState aState, tText aOld, tText aNew)
	{
		mVoxelEditorFiles.LibraryFileChanged(aState, aOld, aNew.Length == 0 ? null : aNew);
		var Folder = aState.Library.Folders[Path.GetDirectoryName(aOld)!];
		if (Folder.SelectedPath == aOld) { Folder.SelectedPath = aNew; }
		if (aNew.Length > 0) { aState.Library.Dock.Path = aNew; }
		Folder.LastScan = -1000;
	}
}