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
		internal tText SceneQuery = "";
		internal tText ItemQuery = "";
		internal mVoxelItemFilter.tKind ItemType;
		internal tText SelectedScene = "";
		internal tText SelectedItem = "";
		internal tText SelectedPath = "";
		internal readonly mVoxelMetadata.tScroll Details = new();
		internal tText[] Scenes = [];
		internal tText[] Items = [];
		internal tReal32 SceneScroll;
		internal tReal32 SceneScrollMax;
		internal tReal32 ItemScroll;
		internal tReal32 ItemScrollMax;
		internal tReal32 SceneTagScroll;
		internal tReal32 SceneTagScrollMax;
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
		internal (tText Root, tText Assets, tText Settings, tText Current)? DirectoryContext;
		internal tInt64 LastDirectoryScan = -1000;
		internal tText[] DirectoryPaths = [];
		internal readonly Dictionary<tText, tFolder> Folders = new(StringComparer.OrdinalIgnoreCase);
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
	
	internal static tText Id(tBool aScene, tText aPath) =>
	"library-" + (aScene ? "scene-" : "item-") + Path.GetFullPath(aPath);

	private static tText DetailsText(tFolder aFolder)
	{
		if (aFolder.SelectedPath.Length == 0) { return "No element selected"; }
		var Asset = Info(aFolder.SelectedPath);
		return "Name: " + Asset.Name + "\n" + mVoxelMetadata.Identity(Asset);
	}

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
			
			Folder.Scenes = Files.Where(a => mVoxelEnvironment.IsEnvironment(a) && !mVoxelGroups.IsGroup(a)).ToArray();
			Folder.Items = Files.Where(mVoxelGroups.IsItem).ToArray();
			State.Error = "";
		}
		catch (Exception Error) when (Error is IOException or UnauthorizedAccessException)
		{
			State.Error = Error.Message;
		}
	}

	private static tText[] Filter(tFolder aFolder, tBool aScenes) =>
	(aScenes ? aFolder.Scenes : aFolder.Items)
	.Where(
		a =>
		{
			if (!aScenes && !mVoxelItemFilter.Matches(aFolder.ItemType, mVoxelGroups.IsGroup(a))) { return false; }
			var Query = aScenes ? aFolder.SceneQuery : aFolder.ItemQuery;
			return mVoxelAssets.Matches(Info(a), Query);
		}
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
		var Width = Root.Draw.Size.X - 24;
		var FooterHeight = 0f;

		Panel.With<mUIButton.tStyle>(
			a => a with { PaddingX = 6, PaddingY = 5 },
			aP =>
			aP.AddListV(
				a => a with { Padding = tUIPadding.All(12), MinSpacing = 6 },
				aP =>
				{
					var Count = Math.Max(1, (tInt32)(Root.Draw.Size.X - 92) / 156);
					State.FolderPage = Math.Clamp(State.FolderPage, 0, Math.Max(0, (Paths.Length - 1) / Count));

					aP.AddListH(
						a => a with { MinSpacing = 6 },
						aRow =>
						{
							if (aRow.AddButton(new("library-folder-prev"), "<"))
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

							if (aRow.AddButton(new("library-folder-next"), ">"))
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
							if (aRow.AddButton(new("library-new-scene"), "New scene"))
							{
								New(aState, true);
							}
							
							if (aRow.AddButton(new("library-new-item"), "New item"))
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
							
							aRow.AddText("Voxels | Double-click: open");
						}
					);

					FooterHeight = Math.Max(24, mVoxelMetadata.Height(DetailsText(State.Folders[State.Directory]), Width, Root, 88));
					
					var Available = MathF.Max(
						160,
						Height - 36 - FooterHeight - mVoxelScrollUI.ContentHeight(aP) - (State.Error.Length > 0 ? 20 : 0)
					);
					
					var Half = (Available - 6) / 2;
					var TextPanel = aP.RequireOpenPanel();
					var TextHeight = TextPanel.GetStyle(() => mUIText.tStyle.Default).Resolve(TextPanel).Height;
					var Minimum = mVoxelThumbnails.cSize / aContext.Scale + 136 + 6 * TextHeight;
					
					if (Half < Minimum && Width >= 600)
					{
						aP.AddListH(
							a => a with { MinSpacing = 6 },
							aRow =>
							{
								Files(aRow, aState, aContext, true, (Width - 6) / 2, Available);
								Files(aRow, aState, aContext, false, (Width - 6) / 2, Available);
							}
						);
					}
					else
					{
						Files(aP, aState, aContext, true, Width, Half);
						Files(aP, aState, aContext, false, Width, Half);
					}
					
					if (State.Error.Length > 0)
					{
						aP.AddText(State.Error, a => a with { Color = new(255, 128, 128) });
					}
				}
			)
		);

		var Parent = Panel.RequireOpenPanel();
		
		using var Footer = new mRef.tRef<tUIPanel>(
			Parent with
			{
				Draw = new((12, Height - FooterHeight - 12), (Width, FooterHeight), null, []),
				Size = default,
				IsRoot = false,
			}
		);
		
		var Folder = State.Folders[State.Directory];
		mVoxelMetadata.Draw(Footer, "library-selection-details", DetailsText(Folder), Width, FooterHeight, Folder.Details);
		var Finished = Footer.RequireOpenPanel();
		
		Panel.Set(
			mUI.AddElementDraw(
				Parent with
				{
					State = Finished.State,
					AutomationRequests = Finished.AutomationRequests,
					FocusOrderCurrent = Finished.FocusOrderCurrent,
				},
				Finished.Draw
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

	private static void Files(
		mRef.tRef<tUIPanel> aParent,
		tWindowState aState,
		mUIContext.tUIContext aContext,
		tBool aScenes,
		tReal32 aWidth,
		tReal32 aHeight
	)
	{
		var Parent = aParent.RequireOpenPanel();
		var State = aState.Library;
		var Folder = State.Folders[State.Directory];
		
		using var Panel = new mRef.tRef<tUIPanel>(
			Parent with
			{
				Draw = new(default, (aWidth, aHeight), new(aScenes ? "library-scenes" : "library-items"), []),
				IsRoot = false,
				Size = default,
			}
		);

		Panel.AddListV(
			a => a with { MinSpacing = 6 },
			aP =>
			{
				aP.AddText(aScenes ? "SCENES" : "ITEMS", a => a with { Color = new(248, 216, 105) });
				var Query = aScenes ? Folder.SceneQuery : Folder.ItemQuery;

				if (aScenes)
				{
					aP.AddTextInput(
						new("library-scene-filter"),
						ref Folder.SceneQuery,
						"Search scenes",
						a =>
						a with
						{
							Length = aWidth,
							FieldHeight = 26,
						}
					);
				}
				else
				{
					var ItemType = mVoxelItemFilter.Draw(aP, "library-item-type-", Folder.ItemType);
					
					if (ItemType != Folder.ItemType)
					{
						Folder.ItemType = ItemType;
						Folder.ItemScroll = Folder.ItemTagScroll = 0;
					}
					
					aP.AddTextInput(
						new("library-item-filter"),
						ref Folder.ItemQuery,
						"Search items / tags",
						a =>
						a with
						{
							Length = aWidth,
							FieldHeight = 26,
						}
					);
				}

				if (Query != (aScenes ? Folder.SceneQuery : Folder.ItemQuery))
				{
					if (aScenes)
					{
						Folder.SceneScroll = 0;
					}
					else
					{
						Folder.ItemScroll = 0;
					}
				}
				
				DrawTags(aP, Folder, aScenes, aWidth);
				var Entries = Filter(Folder, aScenes);
				aP.AddText($"{Entries.Length} files");

				ref var Scroll = ref (aScenes ? ref Folder.SceneScroll : ref Folder.ItemScroll);
				ref var Maximum = ref (aScenes ? ref Folder.SceneScrollMax : ref Folder.ItemScrollMax);

				mVoxelScrollUI.Columns(
					aP,
					aScenes ? "library-scene-grid" : "library-item-grid",
					aWidth,
					aHeight - mVoxelScrollUI.ContentHeight(aP),
					mVoxelThumbnails.cSize / aContext.Scale,
					Entries.Length,
					ref Scroll,
					out Maximum,
					(aCell, aIndex, aVisible) =>
					{
						var PathName = Entries[aIndex];
						var HasId = mVoxelAssets.TryParse(PathName, out var Asset);
						
						var Image = aVisible
						? aState.File.Dialog == mVoxelEditorFiles.tDialog.None
						? aState.Thumbnails.GetFile(aContext.Renderer, PathName)
						: aState.Thumbnails.PeekFile(PathName)
						: new();
						
						var IdName = Id(aScenes, PathName);
						
						if (
							mVoxelThumbnails.DrawTile(
								aCell,
								Image,
								(IdName, IdName + "-preview", IdName + "-select"),
								HasId ? Asset.Name : Path.GetFileNameWithoutExtension(PathName),
								aScenes ? ".venv" : Path.GetExtension(PathName),
								aCell.RequireOpenPanel().Draw.Size.X,
								(aScenes ? Folder.SelectedScene : Folder.SelectedItem) == PathName,
								true
							)
						)
						{
							Folder.SelectedPath = PathName;
							
							if (aScenes)
							{
								Folder.SelectedScene = PathName;
							}
							else
							{
								Folder.SelectedItem = PathName;
							}
						}
					}
				);
			}
		);

		var Done = Panel.RequireOpenPanel();
		
		aParent.Set(
			mUI.AddElementDraw(
				Parent with
				{
					State = Done.State,
					AutomationRequests = Done.AutomationRequests,
					FocusOrderCurrent = Done.FocusOrderCurrent,
				},
				Done.Draw
			)
		);
	}

	internal static void Event(tWindowState aState, mUIContext.tUIContext aContext, SDL.Event aEvent)
	{
		Ensure(aState);
		var Folder = aState.Library.Folders[aState.Library.Directory];

		if ((SDL.EventType)aEvent.Type == SDL.EventType.MouseWheel)
		{
			SDL.RenderCoordinatesFromWindow(aContext.Renderer, aEvent.Wheel.MouseX, aEvent.Wheel.MouseY, out var X, out var Y);
			var Amount = aEvent.Wheel.Y * (aEvent.Wheel.Direction == SDL.MouseWheelDirection.Flipped ? -1 : 1) * 48;
			if (mVoxelMetadata.Wheel(aContext, "library-selection-details", X, Y, Amount, Folder.Details)) { return; }
		}

		foreach (var Scene in new[] { true, false })
		{
			if (
				(SDL.EventType)aEvent.Type == SDL.EventType.MouseWheel
				&& aContext.State.ElementRectsPrev.TryGetValue(
					new(Scene ? "library-scene-tags" : "library-item-tags"),
					out var Tags
				)
			)
			{
				SDL.RenderCoordinatesFromWindow(
					aContext.Renderer,
					aEvent.Wheel.MouseX,
					aEvent.Wheel.MouseY,
					out var TX,
					out var TY
				);

				if (Tags.Contains((TX, TY)))
				{
					var Delta =
					(aEvent.Wheel.X - aEvent.Wheel.Y)
					* (aEvent.Wheel.Direction == SDL.MouseWheelDirection.Flipped ? -1 : 1)
					* 64;

					if (Scene)
					{
						Folder.SceneTagScroll = Math.Clamp(Folder.SceneTagScroll + Delta, 0, Folder.SceneTagScrollMax);
					}
					else
					{
						Folder.ItemTagScroll = Math.Clamp(Folder.ItemTagScroll + Delta, 0, Folder.ItemTagScrollMax);
					}

					return;
				}
			}

			if (
				!aContext.State.ElementRectsPrev.TryGetValue(
					new(Scene ? "library-scene-grid" : "library-item-grid"),
					out var Grid
				)
			)
			{
				continue;
			}

			if ((SDL.EventType)aEvent.Type == SDL.EventType.MouseWheel)
			{
				SDL.RenderCoordinatesFromWindow(
					aContext.Renderer,
					aEvent.Wheel.MouseX,
					aEvent.Wheel.MouseY,
					out var X,
					out var Y
				);
				
				if (!Grid.Contains((X, Y)))
				{
					continue;
				}
				
				var Amount =
				(aEvent.Wheel.X - aEvent.Wheel.Y)
				* (aEvent.Wheel.Direction == SDL.MouseWheelDirection.Flipped ? -1 : 1)
				* 64;

				if (Scene)
				{
					Folder.SceneScroll = Math.Clamp(Folder.SceneScroll + Amount, 0, Folder.SceneScrollMax);
				}
				else
				{
					Folder.ItemScroll = Math.Clamp(Folder.ItemScroll + Amount, 0, Folder.ItemScrollMax);
				}
			}
			else if (
				(SDL.EventType)aEvent.Type == SDL.EventType.MouseButtonUp
				&& aEvent.Button.Button == 1
				&& aEvent.Button.Clicks >= 2
			)
			{
				SDL.RenderCoordinatesFromWindow(
					aContext.Renderer,
					aEvent.Button.X,
					aEvent.Button.Y,
					out var X,
					out var Y
				);
				
				if (!Grid.Contains((X, Y)))
				{
					continue;
				}

				foreach (var PathName in Filter(Folder, Scene))
				{
					if (
						aContext.State.ElementRectsPrev.TryGetValue(new(Id(Scene, PathName)), out var Rect)
						&& Rect.Contains((X, Y))
					)
					{
						mVoxelEditorFiles.OpenPath(aState, PathName);
						aState.Library.Error = aState.File.Error;
						return;
					}
				}
			}
		}
	}
}