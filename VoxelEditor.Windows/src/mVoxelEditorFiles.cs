using System;
using System.Globalization;
using System.IO;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static partial class mVoxelEditorFiles
{
	internal enum tAction
	{
		None,
		New,
		Open,
		OpenScene,
		Close,
		CloseTab,
	}

	internal enum tDialog
	{
		None,
		New,
		Open,
		SaveAs,
		Unsaved,
		Overwrite,
		Rename,
		Group,
		LibraryDelete,
		ImportMesh,
	}

	internal sealed class tFileState
	{
		public tText AssetsDirectory = FindAssetsDirectory();
		public tText? BrowseDirectory;
		public tText? Path;
		public tInt64 SavedRevision;
		public tDialog Dialog;
		internal tDialog DrawnDialog;
		public tAction Pending;
		public tSaveAll? SaveAll;
		public tText Name = "";
		public tText Tags = "";
		public tText SaveId = "";
		public tText Query = "";
		public tText NewEdge = "32";
		public tText Error = "";
		public tText MeshPath = "";
		public tBool NewScene;
		public tBool NewAnimation;
		public tBool SelectingAsset;
		public tInt32 MissingInstance = -1;
		public tText MissingId = "";
		public tBool MissingAll;
		public tBool OpenScenes;
		public tText[] Entries = [];
		public tReal32 Scroll;
		public tReal32 ScrollMax;
		public tText? OverwritePath;
		public tText? LibraryPath;
	}

	internal static tText FindAssetsDirectory()
	{
		for (var Dir = new DirectoryInfo(AppContext.BaseDirectory); Dir != null; Dir = Dir.Parent)
		{
			if (File.Exists(System.IO.Path.Combine(Dir.FullName, "VoxelEditor.Windows", "VoxelEditor.Windows.csproj")))
			{
				return System.IO.Path.Combine(Dir.FullName, "Assets");
			}
		}

		return System.IO.Path.Combine(AppContext.BaseDirectory, "Assets");
	}

	internal static tText BrowserDirectory(tFileState aFile) => aFile.BrowseDirectory ?? aFile.AssetsDirectory;

	internal static tText AssetRoot(tText aDirectory)
	{
		for (var Dir = new DirectoryInfo(aDirectory); Dir != null; Dir = Dir.Parent)
		{
			if (Dir.Name.Equals("Assets", StringComparison.OrdinalIgnoreCase)) { return Dir.FullName; }
		}
		
		return Directory.Exists(aDirectory) ? System.IO.Path.GetFullPath(aDirectory) : FindAssetsDirectory();
	}

	internal static tText[] AssetDirectories(tWindowState aState) =>
	mVoxelLibrary.ChildLibraries(AssetRoot(aState.Settings.Folder.Length > 0 ? aState.Settings.Folder : aState.File.AssetsDirectory));

	internal static void BrowseAssets(tWindowState aState, tText aDirectory)
	{
		aState.File.BrowseDirectory = aDirectory;
		OpenBrowser(aState, false);
	}

	internal static tBool UsesAssetName(tInt32 aEdge) => aEdge >= 8 && mVoxelSprite.IsEdge(aEdge);

	internal static tBool UsesAssetName(tWindowState aState) =>
	UsesAssetName(aState.Editor.TargetBlock.GetLength(0))
	|| aState.File.Path != null && mVoxelAssets.TryParse(aState.File.Path, out _);

	internal static tBool IsDirty(tWindowState aState) =>
	aState.ActiveDocument >= 0 && (aState.Procedural.Draft != null || aState.MeshImport != null || aState.Editor.Revision != aState.File.SavedRevision);

	internal static void CancelInteraction(tWindowState aState, tBool aClearEvents = true)
	{
		aState.Chrome.ToolPress = null;
		mVoxelPointer.Finish(aState);
		mVoxelZoomUI.EndSmooth(aState);
		mVoxelHistory.Commit(aState);
		aState.Editor.Keys = mEvents.tKeys.None;
		aState.Editor.SelectedAxis = tAxis._;
		aState.Editor.MousePos = mV2.V2(-1);
		aState.Mouse = null;
		mVoxelAssetDock.CancelDrag(aState);
		mVoxelProcedural.CancelDrag(aState);
		
		if (aState.Scene != null)
		{
			aState.Scene.Dragging = aState.Scene.Panning = false;
		}
		
		if (aClearEvents)
		{
			aState.Events.Clear();
		}
	}

	internal static void Cancel(tWindowState aState)
	{
		aState.File.Dialog = tDialog.None;
		aState.ClearTextFocus = true;
		aState.RequestedFocus = null;
		aState.File.Pending = tAction.None;
		aState.File.SaveAll = null;
		aState.File.Error = "";
		aState.File.OverwritePath = null;
		aState.File.LibraryPath = null;
		aState.File.SelectingAsset = false;
		aState.File.MissingInstance = -1;
		aState.File.MissingId = "";
		aState.File.MissingAll = false;
		aState.File.BrowseDirectory = null;
		CancelInteraction(aState);
	}

	internal static void Request(tWindowState aState, mUIContext.tUIContext aContext, tAction aAction)
	{
		CancelInteraction(aState);
		mVoxelDocuments.Capture(aState);
		aState.File.Error = "";

		if (aAction == tAction.Close)
		{
			var Dirty = aState.Documents.FindIndex(a => a.Editor.Revision != a.SavedRevision);
			
			if (Dirty < 0)
			{
				aContext.Running = false;
				return;
			}
			
			if (!IsDirty(aState))
			{
				mVoxelDocuments.Activate(aState, Dirty);
			}
		}

		aState.File.Pending = aAction;

		if ((aAction is tAction.Close or tAction.CloseTab) && IsDirty(aState))
		{
			aState.File.Dialog = tDialog.Unsaved;
		}
		else
		{
			Continue(aState, aContext);
		}
	}

	private static void Continue(tWindowState aState, mUIContext.tUIContext aContext)
	{
		var State = aState.File;
		var Action = State.Pending;
		State.Pending = tAction.None;
		State.Dialog = tDialog.None;

		switch (Action)
		{
			case tAction.Close:
			Request(aState, aContext, tAction.Close);
			break;
			case tAction.CloseTab:
			mVoxelDocuments.RemoveActive(aState);
			break;
			case tAction.New:
			State.NewScene = false;
			State.NewAnimation = false;
			State.NewEdge = aState.Settings.Edge.ToString();
			State.Dialog = tDialog.New;
			break;
			case tAction.Open:
			case tAction.OpenScene:
			State.SelectingAsset = false;
			State.OpenScenes = Action == tAction.OpenScene;
			OpenBrowser(aState);
			break;
			case tAction.None:
			NextSaveAll(aState, aContext);
			break;
		}
	}

	private static void OpenBrowser(tWindowState aState, tBool aResetDirectory = true)
	{
		var State = aState.File;
		State.Name = State.Query = "";
		State.Scroll = 0;
		State.Dialog = tDialog.Open;
		
		if (aResetDirectory)
		{
			State.BrowseDirectory = null;
		}

		Try(
			aState,
			() =>
			{
				Directory.CreateDirectory(BrowserDirectory(State));

				State.Entries = Directory
				.EnumerateFiles(BrowserDirectory(State))
				.Where(
					a =>
					State.SelectingAsset ? mVoxelAssets.TryParse(a, out _)
					: State.OpenScenes ? mVoxelEnvironment.IsEnvironment(a) && !mVoxelGroups.IsGroup(a)
					: mVoxelGroups.IsItem(a)
				)
				.Select(a => System.IO.Path.GetFileName(a))
				.Order(StringComparer.OrdinalIgnoreCase)
				.ToArray();
			}
		);
	}

	internal static void BrowserEvent(tWindowState aState, mUIContext.tUIContext aContext, SDL3.SDL.Event aEvent)
	{
		if (
			aState.File.Dialog != tDialog.Open
			|| !aContext.State.ElementRectsPrev.TryGetValue(new("file-grid"), out var Grid)
		)
		{
			return;
		}

		if ((SDL3.SDL.EventType)aEvent.Type == SDL3.SDL.EventType.MouseWheel)
		{
			SDL3.SDL.RenderCoordinatesFromWindow(
				aContext.Renderer,
				aEvent.Wheel.MouseX,
				aEvent.Wheel.MouseY,
				out var X,
				out var Y
			);
			
			if (Grid.Contains((X, Y)))
			{
				aState.File.Scroll = Math.Clamp(
					aState.File.Scroll
					- aEvent.Wheel.Y
					* (aEvent.Wheel.Direction == SDL3.SDL.MouseWheelDirection.Flipped ? -1 : 1)
					* 48,
					0,
					aState.File.ScrollMax
				);
			}
		}
		else if (
			(SDL3.SDL.EventType)aEvent.Type == SDL3.SDL.EventType.MouseButtonUp
			&& aEvent.Button.Button == 1
			&& aEvent.Button.Clicks >= 2
		)
		{
			SDL3.SDL.RenderCoordinatesFromWindow(
				aContext.Renderer,
				aEvent.Button.X,
				aEvent.Button.Y,
				out var X,
				out var Y
			);
			
			if (!Grid.Contains((X, Y)))
			{
				return;
			}

			foreach (var Name in Filtered(aState))
			{
				if (
					aContext.State.ElementRectsPrev.TryGetValue(new("file-item-" + Name), out var Rect)
					&& Rect.Contains((X, Y))
				)
				{
					aState.File.Name = Name;
					Open(aState);
					break;
				}
			}
		}
	}

	internal static void SelectAsset(tWindowState aState)
	{
		CancelInteraction(aState);
		aState.File.SelectingAsset = true;
		aState.File.OpenScenes = false;
		OpenBrowser(aState);
	}

	internal static void Save(tWindowState aState, mUIContext.tUIContext aContext, tBool aSaveAs = false)
	{
		mVoxelProcedural.Apply(aState);
		if (aState.Procedural.Draft != null) { aState.File.Error = aState.Procedural.Draft.Error; return; }
		if (aState.MeshImport != null) { aState.File.Error = "Voxelize the mesh before saving a voxel model."; return; }
		CancelInteraction(aState);
		
		if (aSaveAs || aState.File.Path == null)
		{
			aState.File.Name =
			aState.File.Path == null
			? aState.Scene == null
			? aState.Animation == null ? "Voxel model" : "Voxel animation"
			: "Scene"
			: System.IO.Path.GetFileNameWithoutExtension(aState.File.Path);
			
			aState.File.Tags = "";
			aState.File.SaveId = mVoxelAssets.NewId();
			
			if (
				(aState.Scene == null || mVoxelGroups.IsGroup(aState.File.Path))
				&& aState.File.Path != null
				&& mVoxelAssets.TryParse(aState.File.Path, out var Asset)
			)
			{
				aState.File.Name = Asset.Name;
				aState.File.Tags = tText.Join(", ", Asset.Tags);
			}
			
			aState.File.Error = "";
			aState.File.Dialog = tDialog.SaveAs;
		}
		else
		{
			SaveTo(aState, aContext, aState.File.Path);
		}
	}

	private static void SaveTo(tWindowState aState, mUIContext.tUIContext aContext, tText aPath)
	{
		mVoxelProcedural.Apply(aState);
		if (aState.Procedural.Draft != null) { aState.File.Error = aState.Procedural.Draft.Error; return; }
		if (aState.MeshImport != null) { aState.File.Error = "Voxelize the mesh before saving a voxel model."; return; }
		
		Try(
			aState,
			() =>
			{
				if (mVoxelAssets.TryParse(aPath, out var Target))
				{
					if (
						aState.File.Path != null
						&& mVoxelAssets.TryParse(aState.File.Path, out var Current)
						&& Target.Id.Equals(Current.Id, StringComparison.OrdinalIgnoreCase)
					)
					{
						aPath = ResolvePath(aState, aPath);
					}
					else if (
						mVoxelAssets
						.Scan(aState.File.AssetsDirectory)
						.Any(a => a.Id.Equals(Target.Id, StringComparison.OrdinalIgnoreCase))
					)
					{
						throw new InvalidDataException(
							"This asset ID is already in use. Reopen Save as."
						);
					}
				}

				mVoxelDocuments.Capture(aState);
				
				if (
					aState
					.Documents.Where((a, i) => i != aState.ActiveDocument)
					.Any(a => tText.Equals(a.Path, aPath, StringComparison.OrdinalIgnoreCase))
				)
				{
					throw new InvalidDataException(
						"This file is already open in another tab. Save it there or choose a different name."
					);
				}

				if (aState.Scene != null)
				{
					if (mVoxelGroups.IsGroup(aPath) && mVoxelAssets.TryParse(aPath, out var GroupAsset))
					{
						new mVoxelGroups.tLibrary(mVoxelAssets.Index(aState.File.AssetsDirectory)).Validate(aState.Scene.Data, GroupAsset.Id);
					}
					
					mVoxelEnvironment.Save(aPath, aState.Scene.Data);
				}
				else if (aState.Animation is { } Animation) { mVoxelAnimationEditor.Store(aState); mVoxelAnimation.Save(aPath, Animation.Clip); }
				else { mVoxelSprite.Save(aPath, mVoxelSelection.Merged(aState)); }

				aState.Thumbnails.Invalidate(aPath);
				aState.Previews.Invalidate(aPath);
				aState.File.Path = aPath;
				aState.File.SavedRevision = aState.Editor.Revision;
				aState.File.OverwritePath = null;
				aState.Dock.LastScan = -1000;
				
				foreach (var Folder in aState.Library.Folders.Values)
				{
					Folder.LastScan = -1000;
				}
				
				mVoxelDocuments.Capture(aState);
				
				foreach (var Doc in aState.Documents)
				{
					if (Doc.Scene != null)
					{
						Doc.Scene.LastScan = -1000;
					}
				}
				
				Continue(aState, aContext);
			}
		);
	}

	private static tText ResolvePath(tWindowState aState, tText aPath)
	{
		if (!mVoxelAssets.TryParse(aPath, out var Asset))
		{
			return aPath;
		}
		
		var Matches = mVoxelAssets
		.Scan(aState.File.AssetsDirectory)
		.Where(a => a.Id.Equals(Asset.Id, StringComparison.OrdinalIgnoreCase))
		.ToArray();
		
		if (Matches.Length > 1)
		{
			throw new InvalidDataException("Duplicate asset ID: " + Asset.Id);
		}
		
		return Matches.Length == 1 ? Matches[0].Path : aPath;
	}

	private static tText[] ParseTags(tText aText) =>
	aText.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

	internal static tText AssetPath(tWindowState aState, tText aName, tBool aForSaving)
	{
		var Name = aName.Trim();
		
		if (
			Name.Length == 0
			|| Name is "." or ".."
			|| Name.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0
			|| Name.EndsWith('.')
		)
		{
			throw new ArgumentException("Enter a file name without a directory path.");
		}

		if (aForSaving)
		{
			if (mVoxelSprite.IsFile(Name) || mVoxelEnvironment.IsEnvironment(Name))
			{
				Name = System.IO.Path.GetFileNameWithoutExtension(Name);
			}

			if (aState.Scene != null)
			{
				Name = mVoxelGroups.IsGroup(aState.File.Path)
				? mVoxelAssets.FileName(aState.File.SaveId, Name, ParseTags(aState.File.Tags), 0)
				: Name + ".venv";
			}
			else
			{
				var Edge = aState.Editor.TargetBlock.GetLength(0);
				
				var Extension = aState.Animation == null ? mVoxelSprite.cExtension : mVoxelAnimation.cExtension;
				
				Name = UsesAssetName(aState)
				? mVoxelAssets.FileName(aState.File.SaveId, Name, ParseTags(aState.File.Tags), Edge, Extension)
				: Name + Extension;
			}
		}

		return System.IO.Path.Combine(aForSaving ? aState.File.AssetsDirectory : BrowserDirectory(aState.File), Name);
	}

	internal static void Open(tWindowState aState)
	{
		Try(
			aState,
			() =>
			{
				var Path = AssetPath(aState, aState.File.Name, false);

				if (aState.File.SelectingAsset)
				{
					if (!mVoxelAssets.TryParse(Path, out var Asset))
					{
						throw new InvalidDataException("This asset has no stable ID in its file name.");
					}
					
					if (aState.File.MissingInstance >= 0) { mVoxelMissingAssets.Replace(aState, Asset.Id); }
					else { aState.Scene!.AssetId = Asset.Id; mVoxelSceneEditor.Reload(aState); }
					
					aState.Scene!.PlaceMode = false;
				}
				else if (mVoxelEnvironment.IsEnvironment(Path))
				{
					mVoxelDocuments.Add(
						aState,
						mVoxelSprite.Create(1),
						Path,
						new() { Data = mVoxelEnvironment.Load(Path) }
					);
				}
				else
				{
					OpenModel(aState, Path);
				}

				Cancel(aState);
			}
		);
	}

	internal static void OpenPath(tWindowState aState, tText aPath)
	{
		Try(
			aState,
			() =>
			{
				if (mVoxelEnvironment.IsEnvironment(aPath))
				{
					mVoxelDocuments.Add(
						aState,
						mVoxelSprite.Create(1),
						aPath,
						new() { Data = mVoxelEnvironment.Load(aPath) }
					);
				}
				else
				{
					OpenModel(aState, aPath);
				}

				Cancel(aState);
			}
		);
	}

	private static void OpenModel(tWindowState aState, tText aPath)
	{
		var Animation = mVoxelAnimation.Load(aPath);
		mVoxelDocuments.Add(aState, Animation.Frames[0].Voxels, aPath, aAnimation: Animation, aShowTimeline: Animation.Frames.Count > 1);
	}

	internal static void OpenAsset(tWindowState aState, tText aId)
	{
		Try(
			aState,
			() =>
			{
				var Assets = mVoxelAssets.Index(aState.File.AssetsDirectory);
				
				if (!Assets.TryGetValue(aId, out var Asset))
				{
					throw new InvalidDataException("Missing asset: " + aId);
				}
				
				OpenPath(aState, Asset.Path);
			}
		);
	}

	internal static void New(tWindowState aState)
	{
		Try(
			aState,
			() =>
			{
				if (aState.File.NewScene)
				{
					mVoxelDocuments.Add(aState, mVoxelSprite.Create(1), null, new());
				}
				else
				{
					if (!tInt32.TryParse(aState.File.NewEdge, NumberStyles.None, CultureInfo.InvariantCulture, out var Edge))
					{
						throw new ArgumentException($"Edge length must be between 1 and {mVoxelSprite.cMaxEdge}.");
					}
					
					var Voxels = mVoxelSprite.Create(Edge);
					mVoxelDocuments.Add(aState, Voxels, null, aAnimation: aState.File.NewAnimation ? mVoxelAnimation.Create(Voxels) : null);
				}

				Cancel(aState);
			}
		);
	}

	internal static void Rename(tWindowState aState)
	{
		Try(
			aState,
			() =>
			{
				var Old = ResolvePath(
					aState,
					aState.File.Path ?? throw new ArgumentException("Save the asset first.")
				);
				
				if (!mVoxelAssets.TryParse(Old, out var Asset))
				{
					throw new ArgumentException("The file name does not have a stable ID yet.");
				}
				
				var Destination = System.IO.Path.Combine(
					aState.File.AssetsDirectory,
					mVoxelAssets.FileName(Asset.Id, aState.File.Name, ParseTags(aState.File.Tags), Asset.Edge, System.IO.Path.GetExtension(Old))
				);
				
				if (!tText.Equals(Old, Destination, StringComparison.Ordinal))
				{
					File.Move(Old, Destination);
				}
				
				LibraryFileChanged(aState, Old, Destination);
				Cancel(aState);
			}
		);
	}

	internal static void LibraryFileChanged(tWindowState aState, tText aPath, tText? aRenamed = null)
	{
		aState.Thumbnails.Invalidate(aPath);
		aState.Previews.Invalidate(aPath);
		aState.Dock.LastScan = -1000;
		if (aState.Scene != null) { aState.Scene.LastScan = -1000; }
		if (aRenamed != null && tText.Equals(aState.File.Path, aPath, StringComparison.OrdinalIgnoreCase)) { aState.File.Path = aRenamed; }
		
		foreach (var Doc in aState.Documents)
		{
			if (aRenamed != null && tText.Equals(Doc.Path, aPath, StringComparison.OrdinalIgnoreCase)) { Doc.Path = aRenamed; }
			if (Doc.Scene != null) { Doc.Scene.LastScan = -1000; }
		}
	}

	internal static void Try(tWindowState aState, Action aAction)
	{
		try
		{
			aState.File.Error = "";
			aAction();
		}
		catch (Exception Error)
		when (
			Error
			is IOException
			or InvalidDataException
			or UnauthorizedAccessException
			or ArgumentException
			or NotSupportedException
		)
		{
			aState.File.Error = Error.Message;
		}
	}

	internal static tText[] Filtered(tWindowState aState) =>
	aState
	.File.Entries.Where(
		aName =>
		aState.File.Query.Trim().Length == 0
		|| (
			mVoxelAssets.TryParse(aName, out var Asset)
			? mVoxelAssets.Matches(Asset, aState.File.Query)
			: aName.Contains(aState.File.Query.Trim(), StringComparison.OrdinalIgnoreCase)
		)
	)
	.ToArray();
}