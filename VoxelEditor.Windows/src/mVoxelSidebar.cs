using System;
using ImGUI;
using ImGUI.SDL3;
using static mVoxelEditorWin;

internal static class mVoxelSidebar
{
	internal static void Draw(
		mRef.tRef<tUIPanel> aRoot,
		tWindowState aState,
		mUIContext.tUIContext aContext,
		mUIInput.tSnapshot aInput
	)
	{
		var Root = aRoot.RequireOpenPanel();
		var Height = Root.Draw.Size.Y - cTabHeight - mVoxelTools.Height(aState) - mVoxelChrome.StatusHeight;
		var Top = 0;
		
		using var Panel = new mRef.tRef<tUIPanel>(
			Root with
			{
				Draw = new((0, cTabHeight), (cSidebarWidth, Height), new("editor"), [new mUICommands.tFillRect(default, (cSidebarWidth, Height), new(24, 30, 37)), new mUICommands.tFillRect((cSidebarWidth - 1, 0), (1, Height), new(48, 60, 72))]),
				Input = aState.File.Dialog == mVoxelEditorFiles.tDialog.None ? aInput : mUIInput.tSnapshot.Empty,
				AutomationRequests =
				aState.File.Dialog == mVoxelEditorFiles.tDialog.None ? Root.AutomationRequests : [],
				IsRoot = false,
				Size = default,
			}
		);

		if (aState.Scene == null && !mVoxelSelection.HasSelection(aState) && !mVoxelSelection.IsSelecting(aState))
		{
			using var Preview = new mRef.tRef<tUIPanel>(
				Panel.RequireOpenPanel() with
				{
					Draw = new((12, 12), (280, 280), null, []),
					Size = default,
				}
			);
			
			Preview.AddListV(
				a => a with { MinSpacing = 8 },
				aP =>
				{
					mVoxelThumbnails.Draw(
						aP,
						aState.Previews.GetCurrent(aContext.Renderer, aState.Editor.TargetBlock, aState.Editor.Revision),
						"sprite-preview",
						"Preview of the current voxel model",
						280,
						280
					);
					
					var Tags = mVoxelMetadata.Identity(aState.File.Path is { } Path ? mVoxelLibrary.Info(Path) : null);
					mVoxelMetadata.Draw(aP, "asset-metadata", Tags, 280, mVoxelMetadata.Height(Tags, 280, aP.RequireOpenPanel()), aState.PreviewTags);
				}
			);

			var PreviewPanel = Preview.RequireOpenPanel();
			Top = (tInt32)MathF.Ceiling(PreviewPanel.Size.Y + 24);
			
			Panel.Set(
				mUI.AddElementDraw(
					Panel.RequireOpenPanel() with
					{
						State = PreviewPanel.State,
						AutomationRequests = PreviewPanel.AutomationRequests,
						FocusOrderCurrent = PreviewPanel.FocusOrderCurrent,
					},
					PreviewPanel.Draw with { Size = (280, PreviewPanel.Size.Y) }
				)
			);
		}

		var Parent = Panel.RequireOpenPanel();
		
		using var General = new mRef.tRef<tUIPanel>(
			Parent with
			{
				Draw = new((0, Top), (cSidebarWidth, Height - Top), null, []),
				Size = default,
			}
		);
		
		mVoxelScrollUI.Pane(
			General,
			"sidebar-general",
			cSidebarWidth,
			Height - Top,
			ref aState.SidebarScroll,
			out aState.SidebarScrollMax,
			aP =>
			aP.With<mUIButton.tStyle>(
				a => a with { PaddingX = 8, PaddingY = 5 },
				aP =>
				aP.AddListV(
					a => a with { Padding = tUIPadding.All(12), MinSpacing = 8 },
					aP => mVoxelEditorUI.DrawSidebar(aP, aState, aContext)
				)
			)
		);
		
		var Done = General.RequireOpenPanel();
		
		Panel.Set(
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
		
		Done = Panel.RequireOpenPanel();
		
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
}