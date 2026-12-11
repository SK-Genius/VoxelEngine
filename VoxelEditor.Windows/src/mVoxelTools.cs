using System;
using System.IO;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using static mVoxelEditor;
using static mVoxelEditorWin;

internal static class mVoxelTools
{
	internal sealed class tTools
	{
		internal mVoxelToolCatalog.tTool?[] Slots =
		[
			mVoxelToolCatalog.tTool.Build,
			mVoxelToolCatalog.tTool.Paint,
			mVoxelToolCatalog.tTool.Erase,
			mVoxelToolCatalog.tTool.Pick,
			null,
			null,
			null,
			null,
			null,
			null,
		];
		
		internal tBool AssignSlots;
	}

	internal static tText Name(tEditMode Mode) => mVoxelToolCatalog.Get(Enum.Parse<mVoxelToolCatalog.tTool>(Mode.ToString())).Name;
	internal static mVoxelIcons.tIcon Icon(tEditMode Mode) => mVoxelToolCatalog.Get(Enum.Parse<mVoxelToolCatalog.tTool>(Mode.ToString())).Icon;

	internal static mUIListWrapped.tStyle Row(mUIListWrapped.tStyle aStyle, tReal32 aSpacing) =>
	aStyle with
	{
		ListStyle = aStyle.ListStyle with
		{
			MinSpacing = aSpacing,
			Padding = new(6, 0, 6, 0),
			Alignment2 = tUIAlignmentElement.Center,
		},
		MinSpacing2 = 5,
	};


	internal static tText Digit(tInt32 Index) => ((Index + 1) % 10).ToString();

	internal static void Slot(tWindowState S, tInt32 Index, tBool Assign)
	{
		if (Index < 0 || Index >= S.Tools.Slots.Length || S.WorkspaceTab != mVoxelWorkspace.tTab.Document) { return; }
		
		if (!Assign)
		{
			if (S.Tools.Slots[Index] is { } Tool) { mVoxelToolCatalog.Select(S, Tool); }
			return;
		}
		
		S.Tools.Slots[Index] = mVoxelToolCatalog.Current(S);
		mVoxelSettings.Save(S);
	}

	internal static void Load(tTools Tools, tText Path)
	{
		
		try
		{
			if (!File.Exists(Path)) { return; }
			var Fields = mJNI.ParseTree(mJNI.ToLines(File.ReadAllText(Path)), Path);
			
			for (var I = 0; I < Tools.Slots.Length; I++)
			{
				if (!Fields.TryGetValue(Digit(I), out var Entry)) { continue; }
				var Value = mJNI.ToText(Entry.Lines);
				
				if (Value is "Empty" or "Planes" or "5") { Tools.Slots[I] = null; }
				else if (Enum.TryParse<mVoxelToolCatalog.tTool>(Value, out var Tool) && Enum.IsDefined(Tool)) { Tools.Slots[I] = Tool; }
			}
		}
		catch (Exception Error) when (Error is IOException or UnauthorizedAccessException or ArgumentException) { }
	}

	internal static void DrawPalette(mRef.tRef<tUIPanel> P, tWindowState S)
	{
		var Items = mVoxelToolCatalog.Available(S).ToArray();
		var Columns = S.Layout.Compact ? 1 : 4;
		
		if (!S.Tools.AssignSlots)
		{
			for (var I = 0; I < S.Tools.Slots.Length; I++)
			{
				if (S.Tools.Slots[I] is { } Tool && mVoxelToolCatalog.Enabled(S, Tool)) { mVoxelMouseBindings.Register(P, S, "tool-slot-" + Digit(I), Tool); }
			}
		}

		
		for (var I = 0; I < Items.Length; I += Columns)
		{
			var First = I;
			
			P.AddListH(
				A => A with { MinSpacing = 4 },
				Row =>
				{
					foreach (var Tool in Items.Skip(First).Take(Columns))
					{
						var SlotIndex = Array.IndexOf(S.Tools.Slots, Tool.Tool);
						var Badge = SlotIndex < 0 ? "" : Digit(SlotIndex);
						if (mVoxelToolCatalog.Enabled(S, Tool.Tool)) { mVoxelMouseBindings.Register(Row, S, Tool.Id, Tool.Tool); }
						if (mVoxelChrome.Button(Row, S, Tool.Id, Tool.Icon, Tool.Name, Tool.Name + (Badge.Length > 0 ? " | " + Badge : "") + " | Click with left / middle / right to assign", mVoxelToolCatalog.Current(S) == Tool.Tool, aEnabled: mVoxelToolCatalog.Enabled(S, Tool.Tool), aBadge: Badge, aWidth: S.Layout.Compact ? 34 : 64, aHeight: 40)) { mVoxelMouseBindings.Assign(S, Tool.Tool, 1); }
					}
				}
			);
		}
	}

	internal static void DrawParameters(mRef.tRef<tUIPanel> P, tWindowState S)
	{
		if (S.Procedural.Draft is { } Draft)
		{
			P.AddText(Draft.Plugin.Descriptor.Name, T => T with { Color = new(80, 200, 255) });
			if (mVoxelChrome.Button(P, S, "shape-show-parameters", mVoxelIcons.tIcon.Shapes, "Shape parameters", "Shape parameters | Drag the box to resize or move | Enter: apply | Esc: discard")) { mVoxelPanels.Select(S, mVoxelPanels.tPanel.Shapes); }
			return;
		}
		
		P.AddText(mVoxelMouseTools.Name(S), A => A with { Color = new(80, 200, 255) });
		if (S.MeshImport != null) { mVoxelMeshImport.Draw(P, S); return; }
		if (S.MouseTools.Mode is mVoxelMouseTools.tMode.Pan or mVoxelMouseTools.tMode.Orbit or mVoxelMouseTools.tMode.Zoom or mVoxelMouseTools.tMode.Light) { return; }
		if (S.Scene != null) { mVoxelSceneEditor.DrawSidebar(P, S); return; }
		mVoxelSelectionUI.Draw(P, S);
		if (mVoxelSelection.IsSelecting(S)) { return; }
		
		if (S.Editor.EditMode != tEditMode.Pick)
		{
			mVoxelMouseTools.DrawBrush(P, S);
			mVoxelLayers.DrawTools(P, S);
			mVoxelLayers.Draw(P, S);
		}
		
		if (S.Editor.EditMode is tEditMode.Paint or tEditMode.Build) { mVoxelColorUI.Draw(P, S); }
	}

	internal static void Draw(mRef.tRef<tUIPanel> Root, tWindowState S)
	{
		var Width = Root.RequireOpenPanel().Draw.Size.X;
		
		mVoxelEditorLayout.Pane(
			Root,
			S,
			"tool-shortcuts",
			0,
			S.Layout.Size.Y - mVoxelChrome.StatusHeight,
			Width,
			34,
			P =>
			P.AddListH(
				A => A with { Padding = new(6, 3, 6, 0), MinSpacing = 4 },
				Row =>
				{
					mVoxelMouseBindings.DrawStatus(Row, S);
					
					for (var I = 0; I < S.Tools.Slots.Length; I++)
					{
						var Tool = S.Tools.Slots[I];
						var Definition = Tool.HasValue ? mVoxelToolCatalog.Get(Tool.Value) : null;
						var Label = Digit(I) + " " + (Definition?.Name ?? "Empty");
						if (mVoxelChrome.Button(Row, S, "tool-slot-" + Digit(I), Definition?.Icon ?? mVoxelIcons.tIcon.Add, Label, Label + " | Ctrl+digit or Assign slots binds the active tool", Tool == mVoxelToolCatalog.Current(S), aEnabled: S.Tools.AssignSlots || Tool.HasValue && mVoxelToolCatalog.Enabled(S, Tool.Value), aHeight: 28, aWidth: 34, aBadge: Digit(I))) { if (S.Tools.AssignSlots) { Slot(S, I, true); } else if (Tool.HasValue) { mVoxelMouseBindings.Assign(S, Tool.Value, 1); } }
					}
					
					if (mVoxelChrome.Button(Row, S, "tool-slot-assign", mVoxelIcons.tIcon.Shortcut, "Assign slots", "Click a numbered slot to bind the active tool", S.Tools.AssignSlots, aHeight: 28)) { S.Tools.AssignSlots = !S.Tools.AssignSlots; }
					if (mVoxelChrome.Button(Row, S, "ui-compact", mVoxelIcons.tIcon.Compact, "Collapse UI", "Collapse / expand UI | F11", S.Layout.Compact, aHeight: 28)) { mVoxelEditorLayout.Toggle(S); }
				}
			)
		);
	}
}