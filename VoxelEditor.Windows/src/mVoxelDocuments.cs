using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using static mV2;
using static mVoxelEditor;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class mVoxelDocuments
{
	internal static tText TypeLabel(tWindowState aState) =>
	aState.Animation is { Clip.Frames.Count: > 1 } ? "VOXEL ANIMATION (.van)" :
	mVoxelEditorCommands.IsVoxelItem(aState)
	? $"VOXEL ITEM ({(aState.File.Path == null ? mVoxelSprite.cExtension : System.IO.Path.GetExtension(aState.File.Path))})"
	: mVoxelGroups.IsGroup(aState.File.Path) ? "GROUP (.vgrp)" : "SCENE (.venv)";
	
	internal sealed class tDocument
	{
		public tInt32 Id;
		public tEditorState Editor;
		public tText? Path;
		public tText AssetsDirectory = mVoxelEditorFiles.FindAssetsDirectory();
		public tInt64 SavedRevision;
		public mVoxelSceneEditor.tSceneState? Scene;
		public mVoxelHistory.tHistory History = new();
		public tReal32 LightHeight;
		public tReal32 LightDirection;
		public tReal32 VoxelViewScale = 1;
		public mVoxelQuadView.tState QuadView = new();
		public mVoxelSelection.tState Selection = new();
		public mVoxelMeshImport.tSession? MeshImport;
		public mVoxelMouseTools.tState MouseTools = new();
		public mVoxelProcedural.tState Procedural = new();
		public mVoxelPanels.tState Panels = new();
		public mVoxelReferencesView.tState References = new();
		public mVoxelAnimationEditor.tState? Animation;
	}

	internal static void Capture(tWindowState aState)
	{
		if (aState.ActiveDocument < 0)
		{
			return;
		}
		
		if (aState.Documents.Count == 0)
		{
			aState.Documents.Add(new() { Id = ++aState.NextDocumentId });
			aState.ActiveDocument = 0;
		}
		
		var Document = aState.Documents[aState.ActiveDocument];
		Document.Editor = aState.Editor;
		Document.Path = aState.File.Path;
		Document.AssetsDirectory = aState.File.AssetsDirectory;
		Document.SavedRevision = aState.File.SavedRevision;
		Document.Scene = aState.Scene;
		Document.History = aState.History;
		Document.LightHeight = aState.LightHeight;
		Document.LightDirection = aState.LightDirection;
		Document.VoxelViewScale = aState.VoxelViewScale;
		Document.QuadView = aState.QuadView;
		Document.Selection = aState.Selection;
		Document.MeshImport = aState.MeshImport;
		Document.MouseTools = aState.MouseTools;
		Document.Procedural = aState.Procedural;
		Document.Panels = aState.Panels;
		Document.References = aState.References;
		Document.Animation = aState.Animation;
	}

	internal static void Activate(tWindowState aState, tInt32 aIndex)
	{
		mVoxelEditorFiles.CancelInteraction(aState);
		mVoxelAnimationEditor.Store(aState);
		Capture(aState);
		Restore(aState, aIndex);
	}

	private static void Restore(tWindowState aState, tInt32 aIndex)
	{
		mVoxelQuadView.Detach(aState);
		aState.ActiveDocument = aIndex;
		aState.WorkspaceTab = mVoxelWorkspace.tTab.Document;
		aState.RevealTab = true;
		var Document = aState.Documents[aIndex];
		var Renderer = aState.Editor.RenderEnv.Renderer;

		aState.Editor = Document.Editor;
		aState.Editor.RenderEnv.Renderer = Renderer;

		aState.File.Path = Document.Path;
		aState.File.AssetsDirectory = Document.AssetsDirectory;
		aState.Dock.LastScan = -1000;
		aState.File.SavedRevision = Document.SavedRevision;
		aState.Scene = Document.Scene;
		aState.History = Document.History;
		aState.LightHeight = Document.LightHeight;
		aState.LightDirection = Document.LightDirection;
		aState.VoxelViewScale = Document.VoxelViewScale;
		aState.QuadView = Document.QuadView;
		aState.Selection = Document.Selection;
		aState.MeshImport = Document.MeshImport;
		aState.MouseTools = Document.MouseTools;
		aState.Procedural = Document.Procedural;
		aState.Panels = Document.Panels;
		aState.References = Document.References;
		aState.Animation = Document.Animation;
		if (aState.QuadView.Initialized) { mVoxelQuadView.Load(aState, aState.QuadView.Active); }
		// Picking needs a fresh resident frame after restoring any document/pane.
		if (Renderer is mGpuResidentRenderer.tRenderer) { aState.Editor.Canvas.Size = V2(); }
		aState.SidebarScroll = 0;
		mVoxelEditorFiles.CancelInteraction(aState);
		
		if (aState.Scene != null)
		{
			mVoxelSceneEditor.Reload(aState);
		}
	}

	internal static void Add(
		tWindowState aState,
		tColor[,,] aVoxels,
		tText? aPath,
		mVoxelSceneEditor.tSceneState? aScene = null,
		tText? aDirectory = null,
		mVoxelAnimation.tClip? aAnimation = null,
		tBool aShowTimeline = true
	)
	{
		if (aScene == null) { mVoxelSprite.ValidateSize(aVoxels.GetSize()); }
		mVoxelEditorFiles.CancelInteraction(aState);
		mVoxelAnimationEditor.Store(aState);
		Capture(aState);
		
		var Directory =
		aPath == null
		? aDirectory ?? aState.File.AssetsDirectory
		: System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(aPath))!;
		
		var Existing =
		aPath == null
		? -1
		: aState.Documents.FindIndex(
			a =>
			tText.Equals(a.Path, aPath, StringComparison.OrdinalIgnoreCase)
			|| a.Path != null
			&& tText.Equals(
				System.IO.Path.GetDirectoryName(a.Path),
				Directory,
				StringComparison.OrdinalIgnoreCase
			)
			&& mVoxelAssets.TryParse(aPath, out var NewAsset)
			&& mVoxelAssets.TryParse(a.Path, out var OldAsset)
			&& NewAsset.Id.Equals(OldAsset.Id, StringComparison.OrdinalIgnoreCase)
		);
		
		if (Existing >= 0)
		{
			aState.Documents[Existing].Path = aPath;
			Restore(aState, Existing);
			return;
		}
		
		var Renderer = aState.Editor.RenderEnv.Renderer;

		var Color = aState.Editor.SelectedColor;
		mVoxelQuadView.Detach(aState);
		aState.QuadView = new();
		aState.Selection = new();
		aState.MeshImport = null;
		aState.MouseTools = new();
		aState.Procedural = new();
		aState.Panels = new() { Active = aScene != null ? mVoxelPanels.tPanel.Assets : mVoxelPanels.tPanel.Properties };
		aState.References = new();
		aState.Animation = aAnimation == null ? null : new() { Clip = aAnimation, ShowTimeline = aShowTimeline, Fps = aAnimation.FramesPerSecond.ToString(System.Globalization.CultureInfo.InvariantCulture), Reference = aAnimation.Frames[0].Reference.ToString() };
		var Size = aState.Editor.Canvas.Size;
		aState.Editor = mVoxelEditor.Create(Size, 1, Renderer is not mGpuResidentRenderer.tRenderer);
		aState.Editor.TargetBlock = aVoxels;

		aState.Editor.SelectedColor = Color;
		aState.Editor.RenderEnv.Renderer = Renderer;

		aState.Scene = aScene;
		aState.File.AssetsDirectory = Directory;
		aState.Dock.LastScan = -1000;
		
		if (aScene != null && (aPath == null || File.Exists(System.IO.Path.Combine(Directory, "Haus_Set.json"))))
		{
			mVoxelMetrics.Apply(aScene.Data, mVoxelMetrics.Read(Directory));
		}
		
		aState.History = new();
		aState.File.Path = aPath;
		aState.File.SavedRevision = 0;
		aState.Editor.Revision = 0;
		aState.SidebarScroll = 0;
		aState.VoxelViewScale = 1;
		SetIsometricView(aState);

		if (aScene != null && !mVoxelGroups.IsGroup(aPath))
		{
			var Lighting = aScene.Data.Lighting ??= mVoxelEnvironment.tSceneLighting.Default with { Colors = aState.Settings.LightColors };
			RestoreLightDirection(aState, Lighting.Direction);
		}

		mVoxelWorkspace.Defaults(aState);

		if (aScene == null && aVoxels.GetLength(0) >= 128)
		{
			aState.Editor.RenderEnv._SetScale(1)._Update();
			mVoxelNavigation.Frame(aState, true);
		}

		if (aScene != null)
		{
			aState.Editor.RenderEnv._SetScale(1)._Update();
			mVoxelSceneEditor.Reload(aState);
		}
		
		mVoxelEditorFiles.CancelInteraction(aState);
		aState.Documents.Add(new() { Id = ++aState.NextDocumentId });
		aState.ActiveDocument = aState.Documents.Count - 1;
		aState.WorkspaceTab = mVoxelWorkspace.tTab.Document;
		aState.RevealTab = true;
		mVoxelMouseBindings.LoadDefaults(aState);
		Capture(aState);
	}

	internal static void RemoveActive(tWindowState aState)
	{
		aState.MeshImport?.Cancel?.Cancel();
		mVoxelAnimationEditor.Store(aState);
		Capture(aState);
		mVoxelQuadView.Detach(aState);
		aState.QuadView.Dispose();
		aState.QuadView = new();
		aState.Documents.RemoveAt(aState.ActiveDocument);

		if (aState.Documents.Count > 0)
		{
			Restore(aState, Math.Min(aState.ActiveDocument, aState.Documents.Count - 1));
		}
		else
		{
			aState.ActiveDocument = -1;
			aState.MeshImport = null;
			aState.Selection = new();
			aState.MouseTools = new();
			aState.Procedural = new();
			aState.Panels = new();
			aState.References = new();
			aState.Scene = null;
			aState.Animation = null;
			aState.History = new();
			aState.File.Path = null;
			aState.File.SavedRevision = aState.Editor.Revision;
			mVoxelWorkspace.Show(aState, mVoxelWorkspace.tTab.Library);
		}
	}

	internal static void DrawTabs(mRef.tRef<tUIPanel> aRoot, tWindowState aState, mUIContext.tUIContext aContext)
	{
		Capture(aState);
		var Root = aRoot.RequireOpenPanel();
		var Width = Root.Draw.Size.X;

		using var Tabs = new mRef.tRef<tUIPanel>(
			Root with
			{
				Draw = new(
					default,
					(Width, cTabHeight),
					new("document-tabs"),
					[new mUICommands.tFillRect(default, (Width, cTabHeight), new(24, 30, 37))]
				),
				Input = aState.File.Dialog == mVoxelEditorFiles.tDialog.None ? Root.Input : mUIInput.tSnapshot.Empty,
				AutomationRequests =
				aState.File.Dialog == mVoxelEditorFiles.tDialog.None ? Root.AutomationRequests : [],
				IsRoot = false,
				Size = default,
			}
		);

		Button(
			"tab-settings",
			"Settings",
			2,
			32,
			aState.WorkspaceTab == mVoxelWorkspace.tTab.Settings,
			() =>
			mVoxelWorkspace.Show(aState, mVoxelWorkspace.tTab.Settings),
			mVoxelIcons.tIcon.Settings
		);
		
		const tInt32 DocumentStart = 38;
		var AreaWidth = MathF.Max(1, Width - DocumentStart - 38);
		var Seed = Tabs.RequireOpenPanel();
		
		using var Documents = new mRef.tRef<tUIPanel>(
			Seed with
			{
				Draw = new((DocumentStart, 0), (AreaWidth, cTabHeight), null, []),
				IsRoot = false,
				Size = default,
			}
		);
		
		var Count = Math.Max(1, (tInt32)(AreaWidth - 58) / 156);
		
		if (aState.RevealTab && aState.ActiveDocument >= 0)
		{
			aState.TabPage = aState.ActiveDocument / Count;
			aState.RevealTab = false;
		}
		
		aState.TabPage = Math.Clamp(aState.TabPage, 0, Math.Max(0, (aState.Documents.Count - 1) / Count));

		Documents.With<mUIButton.tStyle>(
			a => a with { PaddingX = 5, PaddingY = 6 },
			aP =>
			aP.AddListH(
				a => a with { MinSpacing = 3, Padding = tUIPadding.All(2) },
				aP =>
				{
					if (aState.Documents.Count > Count && mVoxelChrome.Button(aP, aState, "tabs-prev", mVoxelIcons.tIcon.Left, "Previous tabs", "Previous document tabs", aWidth: 24, aHeight: 28))
					{
						aState.TabPage = Math.Max(0, aState.TabPage - 1);
					}

					foreach (var Document in aState.Documents.Skip(aState.TabPage * Count).Take(Count).ToArray())
					{
						var Index = aState.Documents.IndexOf(Document);
						
						var Name =
						Document.Path == null
						? Document.Scene == null
						? Document.MeshImport == null ? "New item" : "Mesh: " + System.IO.Path.GetFileName(Document.MeshImport.Path)
						: "New scene"
						: Path.GetFileNameWithoutExtension(Document.Path);
						
						if (Document.Path != null && mVoxelAssets.TryParse(Document.Path, out var Asset))
						{
							Name = Asset.Name;
						}
						
						var Dirty = Document.Procedural.Draft != null || Document.MeshImport != null || Document.Editor.Revision != Document.SavedRevision;

						if (
							aP.AddButton(
								new($"tab-{Document.Id}"),
								(Name.Length > 13 ? Name[..10] + "..." : Name) + (Dirty ? "*" : ""),
								a =>
								a with
								{
									MinWidth = 112,
									BackgroundStyle = a.BackgroundStyle with
									{
										Color =
										aState.WorkspaceTab == mVoxelWorkspace.tTab.Document
										&& Index == aState.ActiveDocument
										? new(30, 131, 188)
										: new(35, 50, 63),
									},
								}
							)
						)
						{
							Activate(aState, Index);
						}

						if (mVoxelChrome.Button(aP, aState, $"tab-close-{Document.Id}", mVoxelIcons.tIcon.Close, "Close " + Name, "Close " + Name + " | Ctrl+F4", aWidth: 28, aHeight: 28))
						{
							Activate(aState, Index);
							mVoxelEditorFiles.Request(aState, aContext, mVoxelEditorFiles.tAction.CloseTab);
							break;
						}
					}

					if (aState.Documents.Count > Count && mVoxelChrome.Button(aP, aState, "tabs-next", mVoxelIcons.tIcon.Right, "Next tabs", "Next document tabs", aWidth: 24, aHeight: 28))
					{
						aState.TabPage = Math.Min(
							Math.Max(0, (aState.Documents.Count - 1) / Count),
							aState.TabPage + 1
						);
					}
				}
			)
		);

		var Done = Documents.RequireOpenPanel();
		
		Tabs.Set(
			mUI.AddElementDraw(
				Seed with
				{
					State = Done.State,
					AutomationRequests = Done.AutomationRequests,
					FocusOrderCurrent = Done.FocusOrderCurrent,
				},
				Done.Draw
			)
		);
		
		var Right = Done
		.Draw.Items.OfType<mUICommands.tDrawGroup>()
		.SelectMany(a => a.Items.OfType<mUICommands.tDrawGroup>())
		.Select(a => a.Pos.X + a.Size.X)
		.DefaultIfEmpty(0)
		.Max();
		
		Button(
			"tab-plus",
			"Library",
			MathF.Min(Width - 34, DocumentStart + 4 + Right),
			32,
			aState.WorkspaceTab == mVoxelWorkspace.tTab.Library,
			() => mVoxelWorkspace.Show(aState, mVoxelWorkspace.tTab.Library),
			mVoxelIcons.tIcon.Add
		);

		void Button(tText aId, tText aText, tReal32 aX, tReal32 aWidth, tBool aActive, Action aAction, mVoxelIcons.tIcon? aIcon = null)
		{
			var Parent = Tabs.RequireOpenPanel();
			
			using var Button = new mRef.tRef<tUIPanel>(
				Parent with
				{
					Draw = new((aX, 2), (aWidth, cTabHeight - 4), null, []),
					IsRoot = false,
					Size = default,
				}
			);
			
			if (
				Button.AddButton(
					new(aId),
					aIcon.HasValue ? "" : aText,
					a =>
					a with
					{
						MinWidth = aWidth,
						PaddingX = aIcon.HasValue ? 0 : 5,
						PaddingY = aIcon.HasValue ? 0 : 6,
						TextStyle = aIcon.HasValue ? Panel => a.TextStyle(Panel) with { Height = cTabHeight - 4 } : a.TextStyle,
						BackgroundStyle = a.BackgroundStyle with
						{
							Color = aActive ? new(30, 131, 188) : new(35, 50, 63),
						},
					}
				)
			)
			{
				aAction();
			}
			
			var Result = Button.RequireOpenPanel();
			
			if (aIcon is { } Icon)
			{
				var Texture = aState.Icons.Texture(aContext.Renderer, Icon);
				
				Result = Result with
				{
					Draw = Result.Draw with
					{
						Items = Result.Draw.Items.Select(
							Item => Item is mUICommands.tDrawGroup Group && Group.Id == new tUIId(aId)
							? Group with
							{
								Items = Group.Items.Select(
									Draw => Draw is mUICommands.tDrawText
									? (mUICommands.tDraw)new mUICommands.tDrawTexture(((aWidth - 24) / 2, 2), (24, 24), Texture) : Draw
								).ToImmutableArray(),
								Automation = Group.Automation! with { Text = aText, Selected = aActive },
							} : Item
						).ToImmutableArray(),
					},
				};
			}
			
			Tabs.Set(
				mUI.AddElementDraw(
					Parent with
					{
						State = Result.State,
						AutomationRequests = Result.AutomationRequests,
						FocusOrderCurrent = Result.FocusOrderCurrent,
					},
					Result.Draw
				)
			);
		}

		var Panel = Tabs.RequireOpenPanel();
		
		aRoot.Set(
			mUI.AddElementDraw(
				aRoot.RequireOpenPanel() with
				{
					State = Panel.State,
					AutomationRequests =
					aState.File.Dialog == mVoxelEditorFiles.tDialog.None
					? Panel.AutomationRequests
					: Root.AutomationRequests,
					FocusOrderCurrent = Panel.FocusOrderCurrent,
				},
				Panel.Draw
			)
		);
	}
}