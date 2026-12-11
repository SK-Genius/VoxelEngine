using System;
using System.Collections.Generic;
using ImGUI;
using ImGUI.SDL3;
using static mVoxelEditorWin;
using static mVoxelIcons;

internal static class mVoxelPanels
{
	internal enum tPanel { Properties, Assets, Display, Lighting, Diagnostics, Shapes }
	internal sealed class tScroll
	{
		internal tReal32 Value;
		internal tReal32 Maximum;
	}
	internal sealed class tState
	{
		internal tPanel Active;
		internal readonly Dictionary<tPanel, tScroll> Scroll = new();
		internal tScroll Current => Scroll.TryGetValue(Active, out var Value) ? Value : Scroll[Active] = new();
	}
	internal static void Select(tWindowState S, tPanel Panel, tBool Reveal = true)
	{
		mVoxelAssetDock.CancelDrag(S);
		mVoxelProcedural.CancelDrag(S);
		S.Panels.Active = Panel;
		if (Reveal && S.Layout.Compact) { S.Layout.PanelExpanded = true; }
		S.ClearTextFocus = true;
		S.Dock.LastScan = -1000;
	}
	internal static void Draw(mRef.tRef<tUIPanel> Root, tWindowState S, mUIContext.tUIContext Context)
	{
		var Compact = S.Layout.Compact;
		var RailX = S.Layout.Size.X - (Compact ? mVoxelEditorLayout.RailWidth : cAssetDockWidth);
		
		mVoxelEditorLayout.Pane(
			Root,
			S,
			"panel-tabs",
			RailX,
			cTabHeight,
			Compact ? mVoxelEditorLayout.RailWidth : cAssetDockWidth,
			Compact ? S.Layout.Size.Y - cTabHeight - mVoxelChrome.StatusHeight : mVoxelEditorLayout.PanelTabsHeight,
			P =>
			{
				void Tabs(mRef.tRef<tUIPanel> Row)
				{
					foreach (var (Panel, Icon, Name) in new[] { (tPanel.Properties, tIcon.ObjectProperties, "Object"), (tPanel.Assets, S.Scene != null ? tIcon.Folder : tIcon.References, S.Scene != null ? "Assets" : "References"), (tPanel.Display, tIcon.Display, "Display"), (tPanel.Lighting, tIcon.Lighting, "Lighting"), (tPanel.Diagnostics, tIcon.Diagnostics, "Diagnostics"), (tPanel.Shapes, tIcon.Shapes, "Shapes") })
					{
						if (mVoxelChrome.Button(Row, S, "panel-" + Panel, Icon, Name, Name, S.Panels.Active == Panel && (!Compact || S.Layout.PanelExpanded)))
						{
							if (Compact && S.Layout.PanelExpanded && S.Panels.Active == Panel) { S.Layout.PanelExpanded = false; }
							else { Select(S, Panel); }
						}
					}
				}
				
				if (Compact) { P.AddListV(A => A with { Padding = tUIPadding.All(6), MinSpacing = 4 }, Tabs); }
				else { P.AddListH(A => A with { Padding = tUIPadding.All(6), MinSpacing = 4 }, Tabs); }
			}
		);
		
		if (Compact && !S.Layout.PanelExpanded) { return; }
		
		if (S.Panels.Active == tPanel.Assets || S.Scene != null && S.Panels.Active == tPanel.Properties)
		{
			S.Dock.Inspector = S.Panels.Active == tPanel.Properties;
			mVoxelAssetDock.Draw(Root, S, Context);
			return;
		}
		
		var Scroll = S.Panels.Current;
		
		mVoxelEditorLayout.Pane(
			Root,
			S,
			"document-panel",
			mVoxelEditorLayout.ContentX(S),
			mVoxelEditorLayout.ContentTop(S),
			cAssetDockWidth,
			mVoxelEditorLayout.ContentHeight(S),
			P =>
			mVoxelScrollUI.Pane(
				P,
				"document-panel-scroll",
				cAssetDockWidth,
				mVoxelEditorLayout.ContentHeight(S),
				ref Scroll.Value,
				out Scroll.Maximum,
				P =>
				P.With<mUIButton.tStyle>(
					A => A with { PaddingX = 8, PaddingY = 5 },
					P =>
					P.AddListV(
						A => A with { Padding = tUIPadding.All(12), MinSpacing = 8 },
						P =>
						{
							switch (S.Panels.Active)
							{
								case tPanel.Properties: mVoxelInspector.Properties(P, S, Context);
								break;
								case tPanel.Display: mVoxelDisplaySettings.DrawDocument(P, S);
								break;
								case tPanel.Lighting: mVoxelInspector.Lighting(P, S);
								break;
								case tPanel.Shapes: mVoxelProcedural.Draw(P, S);
								break;
								case tPanel.Diagnostics: mVoxelInspector.Diagnostics(P, S);
								break;
							}
						}
					)
				)
			)
		);
	}
}