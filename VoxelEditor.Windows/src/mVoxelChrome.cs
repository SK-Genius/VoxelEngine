using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using static mVoxelEditorWin;
using static mVoxelIcons;

internal static class mVoxelChrome
{
	internal const tInt32 StatusHeight = 64;
	internal sealed class tState
	{
		internal readonly Dictionary<tUIId, tText> Hints = new();
		internal readonly Dictionary<tUIId, mVoxelToolCatalog.tTool> ToolButtons = new();
		internal tUIId? ToolPress;
		internal tNat8 ToolButton;
		internal tText Message = "";
	}

	internal static tBool Button(mRef.tRef<tUIPanel> aPanel, tWindowState aState, tText aId, tIcon aIcon, tText aName, tText aHint, tBool aActive = false, tBool aEnabled = true, tText aCaption = "", tReal32 aWidth = 34, tReal32 aHeight = 32, tText aBadge = "")
	{
		var Seed = aPanel.RequireOpenPanel();
		var Id = Seed.ResolveUIId(new(aId));
		aState.Chrome.Hints[Id] = aHint;
		var Style = Seed.GetStyle(() => mUIText.tStyle.Default).Resolve(Seed);
		var Width = MathF.Max(aWidth, aCaption.Length == 0 ? aWidth : Style.Width(aCaption) + 38);
		
		var Clicked = aPanel.AddButton(
			new(aId),
			"",
			S => S with
			{
				MinWidth = Width,
				PaddingX = 0,
				PaddingY = 0,
				TextStyle = P => S.TextStyle(P) with { Height = aHeight },
				BackgroundStyle = S.BackgroundStyle with { Color = aActive ? new(28, 119, 176) : new(32, 40, 49), HoverColor = new(46, 63, 78), ActiveColor = new(28, 119, 176) },
				BorderStyle = S.BorderStyle with { Color = aActive ? new(70, 173, 231) : new(48, 60, 72), HoverColor = new(86, 126, 153) },
			}
		);
		
		var Done = aPanel.RequireOpenPanel();
		var Texture = aState.Icons.Texture(aState.UIRenderer, aIcon);
		var Size = MathF.Min(22, aHeight - 8);
		var IconX = aCaption.Length == 0 ? (Width - Size) / 2 : 8;
		
		aPanel.Set(
			Done with
			{
				Draw = Done.Draw with
				{
					Items = Done.Draw.Items.Select(
						D => D is mUICommands.tDrawGroup G && G.Id == Id ? G with
						{
							Items = [
								.. G.Items.Where(I => I is not mUICommands.tDrawText),
								new mUICommands.tDrawTexture((IconX, (aHeight - Size) / 2), (Size, Size), Texture),
								.. aCaption.Length == 0 ? Array.Empty<mUICommands.tDraw>() : [new mUICommands.tDrawText((34, (aHeight - Style.Height) / 2), (Width - 38, Style.Height), aCaption, aEnabled ? new(229, 235, 241) : new(109, 123, 137), Font: Style.Font)],
								.. aBadge.Length == 0 ? Array.Empty<mUICommands.tDraw>() : [new mUICommands.tDrawText((4, 2), (10, 8), aBadge, new(153, 172, 188), Font: Style.Font)],
								.. aEnabled ? Array.Empty<mUICommands.tDraw>() : [new mUICommands.tFillRect((1, 1), (Width - 2, aHeight - 2), new(24, 30, 37, 155))]
							],
							Automation = G.Automation! with { Text = aName, Selected = aActive, Enabled = aEnabled },
						} : D
					).ToImmutableArray(),
				},
			}
		);
		
		return Clicked && aEnabled;
	}

	internal static void BeginFrame(tWindowState aState)
	{
		aState.Chrome.Hints.Clear();
		aState.Chrome.ToolButtons.Clear();
		
		foreach (
			var (Id, Text) in new[]
			{
				("tab-settings", "Settings | Rendering, display profiles and workspace preferences"),
				("tab-plus", "Library | Open or create items and scenes"),
				("dock-items", "Items | Drag into the scene or double-click to open"),
				("dock-inspector", "Object | Properties of the selected scene object"),
				("dock-filter", "Filter by name or tags | Tab: complete suggested tag"),
				("scene-x", "X position in voxels | Enter: apply | Move tool: drag in scene"),
				("scene-y", "Y position in voxels | Enter: apply | Move tool: drag in scene"),
				("scene-z", "Z height in voxels | Enter: apply | Height tool: drag up / down"),
				("scene-floor-number", "Current floor | Ctrl+PageUp / PageDown: change floor | Enter: apply"),
				("scene-base-height", "Placement height in voxels | Enter: apply"),
				("file-rename", "Edit the asset name and tags; keep its stable ID"),
				("layer-choose", "Choose edit planes | Choose planes tool: click an axis view"),
				("layer-value-width", "Brush width | Odd numbers from 1 to 33 voxels"),
				("layer-value-0", "Plane X | Enter: apply | Esc: discard"),
				("layer-value-1", "Plane Y | Enter: apply | Esc: discard"),
				("layer-value-2", "Plane Z | Enter: apply | Esc: discard"),
				("animation-fps", "Frames per second | Enter: apply | Esc: discard"),
				("animation-reference", "Base frame offset | 0 = empty | Enter: apply | Esc: discard"),
				("library-new-tag", "New tag | Enter: add | Esc: discard"),
				("settings-folder", "Default asset folder | Enter: apply | Esc: discard"),
				("settings-edge", "Default edge length | Enter: apply | Esc: discard"),
				("color-transparent", "Toggle transparency of the selected paint color"),
				("reference-add", "Add a visible reference for this open document; references are not saved"),
			}
		) { aState.Chrome.Hints[new(Id)] = Text; }
	}

	internal static tText DefaultHint(tWindowState S)
	{
		if (S.WorkspaceTab == mVoxelWorkspace.tTab.Library) { return "Library | Open a scene or drag an item into the editor"; }
		if (S.WorkspaceTab == mVoxelWorkspace.tTab.Settings) { return "Settings | Display profiles and workspace preferences"; }
		if (S.Pointer.Kind != mVoxelPointer.tKind.None) { return mVoxelMouseTools.Name(S) + " | Enter: apply gesture | Esc: cancel gesture"; }
		if (S.Procedural.Draft != null) { return "Shape draft | Drag to resize or move | Enter: apply | Esc: discard"; }
		if (S.MeshImport is { Job: not null }) { return "Mesh import | Esc: stop voxelization"; }
		if (S.MeshImport != null) { return "Mesh draft | Drag to transform | Enter: voxelize | Esc: discard"; }
		if (S.Selection.Masks.Count > 0) { return "Plane masks | Enter: apply | Esc: discard"; }
		return mVoxelMouseTools.Hint(S);
	}

	internal static void DrawStatus(mRef.tRef<tUIPanel> aRoot, tWindowState aState)
	{
		var Root = aRoot.RequireOpenPanel();
		var Mouse = Root.Input.Mouse;
		tText? Hover = null;
		tText? Focus = null;
		
		void Visit(mUICommands.tDrawGroup G, tReal32 X, tReal32 Y, tReal32 Left, tReal32 Top, tReal32 Right, tReal32 Bottom)
		{
			X += G.Pos.X;
			Y += G.Pos.Y;
			Left = MathF.Max(Left, X);
			Top = MathF.Max(Top, Y);
			Right = MathF.Min(Right, X + G.Size.X);
			Bottom = MathF.Min(Bottom, Y + G.Size.Y);
			if (Right <= Left || Bottom <= Top) { return; }
			
			if (G.Id is { } Id && G.Automation is { } Node && Node.Role is mUIAutomationShared.tRole.Button or mUIAutomationShared.tRole.TextBox)
			{
				var Text = aState.Chrome.Hints.GetValueOrDefault(Id) ?? Node.Text;
				if (Mouse.X >= Left && Mouse.Y >= Top && Mouse.X < Right && Mouse.Y < Bottom) { Hover = Text; }
				if (Root.State.Focus == Id) { Focus = Text; }
			}
			
			foreach (var Child in G.Items.OfType<mUICommands.tDrawGroup>()) { Visit(Child, X, Y, Left, Top, Right, Bottom); }
		}
		
		Visit(Root.Draw, 0, 0, 0, 0, Root.Draw.Size.X, Root.Draw.Size.Y);
		var OverCanvas = Root.State.ElementRectsPrev.TryGetValue(new("viewport"), out var View) && View.Contains(Mouse);
		var Message = Hover ?? (OverCanvas ? null : Focus) ?? DefaultHint(aState);
		if (aState.File.Dialog != mVoxelEditorFiles.tDialog.None) { Message = aState.File.Error.Length > 0 ? aState.File.Error : Hover ?? Focus ?? "Tab: move focus | Esc: cancel"; }
		aState.Chrome.Message = Message;
		var Width = Root.Draw.Size.X;
		var DetailWidth = aState.WorkspaceTab == mVoxelWorkspace.tTab.Document ? MathF.Min(260, Width * .28f) : 0;
		var Style = Root.GetStyle(() => mUIText.tStyle.Default).Resolve(Root);
		var FontHeight = MathF.Max(10, MathF.Min(14, Style.Height));
		Style = Style with { Height = FontHeight };
		var Details = aState.WorkspaceTab != mVoxelWorkspace.tTab.Document ? "" : (aState.Scene is { } Scene ? $"{Scene.Data.Instances.Count} objects" : $"{aState.Editor.TargetBlock.GetLength(0)} vox / edge") + $"  |  {aState.ViewZoom * aState.Editor.RenderEnv.PatternScale * 100:0}%  |  {(aState.Editor.RenderEnv.Renderer == null ? "CPU" : "GPU")}";
		
		aRoot.Set(
			mUI.AddElementDraw(
				Root,
				new mUICommands.tDrawGroup(
					(0, Root.Draw.Size.Y - StatusHeight),
					(Width, StatusHeight),
					new("editor-status"),
					[
						new mUICommands.tFillRect((0, aState.WorkspaceTab == mVoxelWorkspace.tTab.Document ? 34 : 0), (Width, aState.WorkspaceTab == mVoxelWorkspace.tTab.Document ? StatusHeight - 34 : StatusHeight), new(18, 23, 29)),
						new mUICommands.tFillRect(default, (Width, 1), new(48, 61, 73)),
						new mUICommands.tDrawText((12, 34 + (StatusHeight - 34 - FontHeight) / 2), (Width - DetailWidth - 24, FontHeight), Style.Ellipsize(Message, Width - DetailWidth - 24), new(190, 205, 217), Font: Style.Font),
						new mUICommands.tDrawText((Width - DetailWidth, 34 + (StatusHeight - 34 - FontHeight) / 2), (MathF.Max(0, DetailWidth - 10), FontHeight), Style.Ellipsize(Details, MathF.Max(0, DetailWidth - 10)), new(130, 152, 171), Font: Style.Font),
					],
					mUIAutomationShared.tNode.TextNode with { Id = new("editor-status"), Text = Message + " | " + Details }
				)
			)
		);
	}
}