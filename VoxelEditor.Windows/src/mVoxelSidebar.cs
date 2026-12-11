using System;
using ImGUI;
using ImGUI.SDL3;
using static mVoxelEditorWin;

internal static class mVoxelSidebar
{
	internal static void Draw(mRef.tRef<tUIPanel> Root, tWindowState S)
	{
		var Width = mVoxelEditorLayout.Left(S);
		var Height = Math.Max(1, S.Layout.Size.Y - cTabHeight - mVoxelChrome.StatusHeight);
		
		mVoxelEditorLayout.Pane(
			Root,
			S,
			"editor",
			0,
			cTabHeight,
			Width,
			Height,
			P =>
			{
				if (S.Layout.Compact)
				{
					mVoxelScrollUI.Pane(
						P,
						"sidebar-general",
						Width,
						Height,
						ref S.SidebarScroll,
						out S.SidebarScrollMax,
						Body =>
						Body.AddListV(A => A with { Padding = tUIPadding.All(6), MinSpacing = 8 }, Body => { mVoxelLayers.DrawMode(Body, S); mVoxelTools.DrawPalette(Body, S); })
					);
					
					return;
				}
				
				P.AddListV(
					A => A with { Padding = tUIPadding.All(6), MinSpacing = 8 },
					Body =>
					{
						mVoxelLayers.DrawMode(Body, S);
						mVoxelTools.DrawPalette(Body, S);
						
						Body.AddListH(
							A => A with { MinSpacing = 4 },
							Row =>
							{
								if (mVoxelChrome.Button(Row, S, "mouse-fit", mVoxelIcons.tIcon.Fit, "Fit view", "Fit the model or selection | F")) { mVoxelNavigation.Frame(S); }
								if (mVoxelEditorCommands.IsVoxelItem(S) && mVoxelChrome.Button(Row, S, "voxel-quad-view", mVoxelIcons.tIcon.QuadView, "Toggle 1 / 4 views", "Toggle 1 / 4 views | Ctrl+Alt+Q", S.Settings.QuadView)) { mVoxelQuadView.Toggle(S); }
							}
						);
					}
				);
				
				var Top = MathF.Ceiling(P.RequireOpenPanel().Size.Y);
				
				mVoxelEditorLayout.Pane(
					P,
					S,
					"tool-parameters",
					0,
					Top,
					Width,
					Math.Max(1, Height - Top),
					Parameters =>
					mVoxelScrollUI.Pane(
						Parameters,
						"sidebar-general",
						Width,
						Math.Max(1, Height - Top),
						ref S.SidebarScroll,
						out S.SidebarScrollMax,
						Body =>
						Body.AddListV(A => A with { Padding = tUIPadding.All(12), MinSpacing = 8 }, Body => mVoxelTools.DrawParameters(Body, S))
					)
				);
			}
		);
	}
}