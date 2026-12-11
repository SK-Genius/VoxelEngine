using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mVoxelEditorWin;

internal static partial class mVoxelLibrary
{
	internal sealed class tFolder
	{
		internal tText ItemQuery = "";
		internal mVoxelItemFilter.tKind ItemType;
		internal tText SelectedPath = "";
		internal tText[] Items = [];
		internal tReal32 ItemScroll;
		internal tReal32 ItemScrollMax;
		internal tReal32 ItemTagScroll;
		internal tReal32 ItemTagScrollMax;
		internal tInt64 LastScan = -1000;
	}

	internal sealed class tState
	{
		internal tText Root = "";
		internal tText Directory = "";
		internal tText Edge = "32";
		internal tText Error = "";
		internal tInt32 FolderPage;
		internal tInt32 FolderPageSize;
		internal tText PagedDirectory = "";
		internal (tText Root, tText Assets, tText Settings, tText Current)? DirectoryContext;
		internal tInt64 LastDirectoryScan = -1000;
		internal tText[] DirectoryPaths = [];
		internal tTools? Tools;
		internal readonly tDock Dock = new();
		internal readonly Dictionary<tText, tFolder> Folders = new(StringComparer.OrdinalIgnoreCase);

		internal void ClearTools()
		{
			Tools?.Dispose();
			Tools = null;
		}
	}

	internal static void Ensure(tWindowState aState)
	{
		var State = aState.Library;
		var Preferred = aState.Settings.Folder.Length > 0 ? aState.Settings.Folder : aState.File.AssetsDirectory;
		
		if (State.Root.Length == 0)
		{
			State.Root = Preferred;
		}
		
		State.Root = Path.TrimEndingDirectorySeparator(mVoxelEditorFiles.AssetRoot(State.Root));
		var Current = State.Directory.Length > 0 ? new DirectoryInfo(State.Directory) : null;
		
		if (Current == null || !Current.Exists || !tText.Equals(Current.Parent?.FullName, State.Root, StringComparison.OrdinalIgnoreCase))
		{
			var Paths = ChildLibraries(State.Root);
			State.Directory = Paths.FirstOrDefault(PathName => PathName.Equals(Path.TrimEndingDirectorySeparator(Preferred), StringComparison.OrdinalIgnoreCase)) ?? Paths.FirstOrDefault() ?? State.Root;
		}
		
		State.Directory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(State.Directory));
		
		if (!State.Folders.ContainsKey(State.Directory))
		{
			State.Folders.Add(State.Directory, new());
		}
	}

	internal static tText[] Directories(tWindowState aState)
	{
		Ensure(aState);
		var State = aState.Library;
		var Context = (State.Root, aState.File.AssetsDirectory, aState.Settings.Folder, State.Directory);
		var Now = aState.Clock.ElapsedMilliseconds;
		if (State.DirectoryContext == Context && Now - State.LastDirectoryScan < 1000) { return State.DirectoryPaths; }
		
		State.DirectoryPaths = ChildLibraries(State.Root);
		if (State.DirectoryPaths.Length == 0 && System.IO.Directory.Exists(State.Root)) { State.DirectoryPaths = [State.Root]; }
		
		State.DirectoryContext = Context;
		State.LastDirectoryScan = Now;
		return State.DirectoryPaths;
	}
	
	internal static tText[] ChildLibraries(tText aRoot)
	{
		try
		{
			return System.IO.Directory.Exists(aRoot)
			? System.IO.Directory.EnumerateDirectories(aRoot)
			.Order(StringComparer.OrdinalIgnoreCase)
			.ToArray() : [];
		}
		catch (Exception Error) when (Error is IOException or UnauthorizedAccessException) { return []; }
	}
	
	internal static tText Id(tText aPath) => "library-item-" + Path.GetFullPath(aPath);

	private static void Refresh(tWindowState aState)
	{
		Ensure(aState);
		var State = aState.Library;
		var Folder = State.Folders[State.Directory];
		
		if (aState.Clock.ElapsedMilliseconds - Folder.LastScan < 1000)
		{
			return;
		}
		
		Folder.LastScan = aState.Clock.ElapsedMilliseconds;

		try
		{
			var Files = System
			.IO.Directory.EnumerateFiles(State.Directory)
			.Order(StringComparer.OrdinalIgnoreCase)
			.ToArray();
			
			Folder.Items = Files.Where(a => mVoxelGroups.IsItem(a) || mVoxelEnvironment.IsEnvironment(a)).ToArray();
			if (Folder.SelectedPath.Length > 0 && !Folder.Items.Contains(Folder.SelectedPath, StringComparer.OrdinalIgnoreCase)) { Folder.SelectedPath = ""; }
			State.Error = "";
		}
		catch (Exception Error) when (Error is IOException or UnauthorizedAccessException)
		{
			State.Error = Error.Message;
		}
	}

	private static tText[] Filter(tFolder aFolder) => aFolder.Items.Where(
		a => mVoxelItemFilter.Matches(aFolder.ItemType, a)
		&& (tText.IsNullOrWhiteSpace(aFolder.ItemQuery) || mVoxelAssets.Matches(Info(a), aFolder.ItemQuery))
	)
	.ToArray();

	internal static void New(tWindowState aState, tBool aScene)
	{
		Ensure(aState);

		try
		{
			var Edge = 1;
			
			if (!aScene && (!tInt32.TryParse(aState.Library.Edge, out Edge) || !mVoxelSprite.IsEdge(Edge)))
			{
				throw new ArgumentException("Edge length must be a power of two from 1 to 256.");
			}
			
			if (!System.IO.Directory.Exists(aState.Library.Directory))
			{
				throw new DirectoryNotFoundException("Folder not found.");
			}
			
			mVoxelDocuments.Add(
				aState,
				mVoxelSprite.Create(aScene ? 1 : Edge),
				null,
				aScene ? new() : null,
				aState.Library.Directory
			);
			
			aState.Library.Error = "";
		}
		catch (Exception Error) when (Error is IOException or ArgumentException or UnauthorizedAccessException)
		{
			aState.Library.Error = Error.Message;
		}
	}

	internal static void Draw(mRef.tRef<tUIPanel> aRoot, tWindowState aState, mUIContext.tUIContext aContext)
	{
		Refresh(aState);
		var Root = aRoot.RequireOpenPanel();
		var State = aState.Library;
		var Height = Root.Draw.Size.Y - cTabHeight - mVoxelChrome.StatusHeight;
		
		using var Panel = new mRef.tRef<tUIPanel>(
			Root with
			{
				Draw = new(
					(0, cTabHeight),
					(Root.Draw.Size.X, Height),
					new("library"),
					[new mUICommands.tFillRect(default, (Root.Draw.Size.X, Height), new(24, 30, 37))]
				),
				Input = aState.File.Dialog == mVoxelEditorFiles.tDialog.None ? Root.Input : mUIInput.tSnapshot.Empty,
				AutomationRequests =
				aState.File.Dialog == mVoxelEditorFiles.tDialog.None ? Root.AutomationRequests : [],
				IsRoot = false,
				Size = default,
			}
		);
		
		var Paths = Directories(aState);
		var DockWidth = Math.Min(360, Root.Draw.Size.X * .47f);
		var LeftWidth = Root.Draw.Size.X - DockWidth;
		var Width = LeftWidth - 24;

		Panel.With<mUIButton.tStyle>(
			a => a with { PaddingX = 6, PaddingY = 5 },
			aP =>
			aP.AddListV(
				a => a with { Padding = tUIPadding.All(12), MinSpacing = 6 },
				aP =>
				{
					var Count = Math.Max(1, (tInt32)(LeftWidth - 92) / 156);
					
					if (State.PagedDirectory != State.Directory || State.FolderPageSize != Count)
					{
						var Index = Array.FindIndex(Paths, PathName => PathName.Equals(State.Directory, StringComparison.OrdinalIgnoreCase));
						State.PagedDirectory = State.Directory;
						State.FolderPageSize = Count;
						State.FolderPage = Math.Max(0, Index) / Count;
					}
					
					State.FolderPage = Math.Clamp(State.FolderPage, 0, Math.Max(0, (Paths.Length - 1) / Count));

					aP.AddListH(
						a => a with { MinSpacing = 6 },
						aRow =>
						{
							if (mVoxelChrome.Button(aRow, aState, "library-folder-prev", mVoxelIcons.tIcon.Left, "Previous folders", "Previous folder page", aWidth: 28, aHeight: 28))
							{
								State.FolderPage = Math.Max(0, State.FolderPage - 1);
							}

							foreach (var Directory in Paths.Skip(State.FolderPage * Count).Take(Count))
							{
								var Name = Path.GetFileName(Directory);
								
								if (
									aRow.AddButton(
										new("library-folder-" + Directory),
										Name.Length > 16 ? Name[..13] + "..." : Name,
										a =>
										a with
										{
											MinWidth = 144,
											BackgroundStyle = a.BackgroundStyle with
											{
												Color =
												tText.Equals(Directory, State.Directory, StringComparison.OrdinalIgnoreCase)
												? new(30, 131, 188)
												: new(35, 50, 63),
											},
										}
									)
								)
								{
									State.Directory = Directory;
									Ensure(aState);
									Refresh(aState);
								}
							}

							if (mVoxelChrome.Button(aRow, aState, "library-folder-next", mVoxelIcons.tIcon.Right, "Next folders", "Next folder page", aWidth: 28, aHeight: 28))
							{
								State.FolderPage = Math.Min(
									Math.Max(0, (Paths.Length - 1) / Count),
									State.FolderPage + 1
								);
							}
						}
					);

					aP.AddListH(
						a => a with { MinSpacing = 8 },
						aRow =>
						{
							if (mVoxelChrome.Button(aRow, aState, "library-new-scene", mVoxelIcons.tIcon.Scene, "New scene", "Create a scene in a new tab", aCaption: "New scene"))
							{
								New(aState, true);
							}
							
							if (mVoxelChrome.Button(aRow, aState, "library-new-item", mVoxelIcons.tIcon.Voxel, "New item", "Create a voxel model in a new tab", aCaption: "New item"))
							{
								New(aState, false);
							}
							
							aRow.AddTextInput(
								new("library-edge"),
								ref State.Edge,
								"Edge",
								a =>
								a with
								{
									Length = 80,
									FieldHeight = 26,
								}
							);
							
						}
					);

					if (mVoxelChrome.Button(aP, aState, "library-import-mesh", mVoxelIcons.tIcon.MeshImport, "Import 3D mesh model", "Import OBJ, GLB or glTF", aCaption: "Import mesh")) { mVoxelMeshImport.Request(aState); }
					
					if (State.Error.Length > 0)
					{
						aP.AddText(State.Error, a => a with { Color = new(255, 128, 128) });
					}
					
					Files(aP, aState, aContext, Width, Height - 24 - mVoxelScrollUI.ContentHeight(aP));
				}
			)
		);

		var Parent = Panel.RequireOpenPanel();
		
		using var Dock = new mRef.tRef<tUIPanel>(
			Parent with
			{
				Draw = new(
					(LeftWidth, 0),
					(DockWidth, Height),
					new("library-item-dock"),
					[new mUICommands.tFillRect(default, (DockWidth, Height), new(30, 37, 45))]
				),
				Size = default,
				IsRoot = false,
			}
		);
		
		DrawDock(Dock, aState, aContext, State.Folders[State.Directory].SelectedPath, DockWidth, Height);
		var Finished = Dock.RequireOpenPanel();
		
		Panel.Set(
			mUI.AddElementDraw(
				Parent with
				{
					State = Finished.State,
					AutomationRequests = Finished.AutomationRequests,
					FocusOrderCurrent = Finished.FocusOrderCurrent,
				},
				Finished.Draw with { Items = Finished.Draw.Items.Add(new mUICommands.tFillRect(default, (1, Height), new(58, 72, 86))) }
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

	private static void Files(mRef.tRef<tUIPanel> aPanel, tWindowState aState, mUIContext.tUIContext aContext, tReal32 aWidth, tReal32 aHeight)
	{
		var Folder = aState.Library.Folders[aState.Library.Directory];
		
		aPanel.AddListV(
			a => a with { MinSpacing = 6 },
			Body =>
			{
				Body.AddText("ITEMS", a => a with { Color = new(248, 216, 105) });
				var Type = mVoxelItemFilter.Draw(Body, "library-item-type-", Folder.ItemType, true);
				
				if (Type != Folder.ItemType)
				{
					Folder.ItemType = Type;
					Folder.ItemScroll = Folder.ItemTagScroll = 0;
				}

				var Query = Folder.ItemQuery;
				Body.AddTextInput(new("library-item-filter"), ref Folder.ItemQuery, "Search items / tags", a => a with { Length = aWidth, FieldHeight = 26 });
				if (Query != Folder.ItemQuery) { Folder.ItemScroll = Folder.ItemTagScroll = 0; }

				var Entries = Filter(Folder);
				DrawTags(Body, Folder, Entries, aWidth);
				Body.AddText($"{Entries.Length} files");
				
				mVoxelScrollUI.Columns(
					Body,
					"library-item-grid",
					aWidth,
					aHeight - mVoxelScrollUI.ContentHeight(Body),
					mVoxelThumbnails.cSize / aContext.Scale,
					Entries.Length,
					ref Folder.ItemScroll,
					out Folder.ItemScrollMax,
					(Cell, Index, Visible) =>
					{
						var PathName = Entries[Index];
						var Name = Info(PathName).Name;
						
						var Image = !Visible ? new()
						: aState.File.Dialog == mVoxelEditorFiles.tDialog.None ? aState.Thumbnails.GetFile(aContext.Renderer, PathName)
						: aState.Thumbnails.PeekFile(PathName);
						
						var Key = Id(PathName);
						
						if (
							mVoxelThumbnails.DrawTile(
								Cell,
								Image,
								(Key, Key + "-preview", Key + "-select"),
								Name,
								Path.GetExtension(PathName),
								Cell.RequireOpenPanel().Draw.Size.X,
								Folder.SelectedPath == PathName,
								true
							)
						)
						{
							Folder.SelectedPath = PathName;
						}
					}
				);
			}
		);
	}

	internal static void Event(tWindowState aState, mUIContext.tUIContext aContext, SDL.Event aEvent)
	{
		Ensure(aState);
		var Folder = aState.Library.Folders[aState.Library.Directory];
		
		if ((SDL.EventType)aEvent.Type == SDL.EventType.MouseWheel)
		{
			SDL.RenderCoordinatesFromWindow(aContext.Renderer, aEvent.Wheel.MouseX, aEvent.Wheel.MouseY, out var X, out var Y);
			var Sign = aEvent.Wheel.Direction == SDL.MouseWheelDirection.Flipped ? -1 : 1;
			var Amount = (aEvent.Wheel.X - aEvent.Wheel.Y) * Sign * 64;
			var Dock = aState.Library.Dock;
			
			if (Hit("library-edit-tags", X, Y)) { Dock.TagScroll = Math.Clamp(Dock.TagScroll + Amount, 0, Dock.TagScrollMax); }
			else if (Hit("library-dock-scroll", X, Y)) { Dock.Scroll = Math.Clamp(Dock.Scroll - aEvent.Wheel.Y * Sign * 48, 0, Dock.ScrollMax); }
			else if (Hit("library-item-tags", X, Y)) { Folder.ItemTagScroll = Math.Clamp(Folder.ItemTagScroll + Amount, 0, Folder.ItemTagScrollMax); }
			else if (Hit("library-item-grid", X, Y)) { Folder.ItemScroll = Math.Clamp(Folder.ItemScroll + Amount, 0, Folder.ItemScrollMax); }
			
			return;
		}

		if ((SDL.EventType)aEvent.Type != SDL.EventType.MouseButtonUp || aEvent.Button.Button != 1 || aEvent.Button.Clicks < 2) { return; }
		SDL.RenderCoordinatesFromWindow(aContext.Renderer, aEvent.Button.X, aEvent.Button.Y, out var MouseX, out var MouseY);
		if (!Hit("library-item-grid", MouseX, MouseY)) { return; }
		
		foreach (var PathName in Filter(Folder))
		{
			if (!Hit(Id(PathName), MouseX, MouseY)) { continue; }
			mVoxelEditorFiles.OpenPath(aState, PathName);
			aState.Library.Error = aState.File.Error;
			return;
		}

		tBool Hit(tText aId, tReal32 aX, tReal32 aY) =>
		aContext.State.ElementRectsPrev.TryGetValue(new(aId), out var Rect) && Rect.Contains((aX, aY));
	}
}