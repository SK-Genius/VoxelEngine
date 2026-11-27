using System;
using System.IO;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using static mVoxelEditor;
using static mVoxelEditorWin;

internal static class mVoxelTools
{
	internal const tInt32 cHeight = 78;

	internal sealed class tTools
	{
		internal tEditMode?[] Slots =
		[
			tEditMode.Build,
			tEditMode.Paint,
			tEditMode.Erase,
			tEditMode.Pick,
			null,
			null,
			null,
			null,
			null,
		];
		
		internal tText? Path;
		internal tBool AssignSlots;
	}

	internal static tText Name(tEditMode aMode) =>
	aMode switch
	{
		tEditMode.Build => "Place voxels",
		tEditMode.Paint => "Paint",
		tEditMode.Erase => "Erase",
		_ => "Eyedropper",
	};

	internal static mVoxelIcons.tIcon Icon(tEditMode aMode) => aMode switch { tEditMode.Build => mVoxelIcons.tIcon.Build, tEditMode.Paint => mVoxelIcons.tIcon.Paint, tEditMode.Erase => mVoxelIcons.tIcon.Erase, _ => mVoxelIcons.tIcon.Pipette };

	internal static tInt32 Height(tWindowState aState) => cHeight + (aState.Scene == null && aState.QuadView.Layers.Enabled ? 36 : 0);

	internal static void Slot(tWindowState aState, tInt32 aIndex, tBool aAssign)
	{
		if (aState.Scene != null)
		{
			return;
		}
		
		if (!aAssign)
		{
			if (aState.Tools.Slots[aIndex] is { } Mode)
			{
				mVoxelEditorCommands.Tool(aState, Mode);
			}
			
			return;
		}
		
		aState.Tools.Slots[aIndex] = aState.Editor.EditMode;
		
		if (aState.Tools.Path is not { } Path)
		{
			return;
		}

		try
		{
			Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
			
			File.WriteAllText(
				Path,
				tText.Join('\n', aState.Tools.Slots.Select((a, i) => $"{i + 1}={a?.ToString() ?? "Empty"}")) + "\n"
			);
		}
		catch (Exception Error) when (Error is IOException or UnauthorizedAccessException)
		{
			aState.File.Error = Error.Message;
		}
	}

	internal static void Load(tTools aTools, tText aPath)
	{
		aTools.Path = aPath;

		try
		{
			if (!File.Exists(aPath))
			{
				return;
			}
			
			var Fields = mJNI.ParseTree(mJNI.ToLines(File.ReadAllText(aPath)), aPath);

			for (var I = 0; I < 9; I++)
			{
				if (!Fields.TryGetValue((I + 1).ToString(), out var Entry))
				{
					continue;
				}
				
				var Value = mJNI.ToText(Entry.Lines);

				if (Value == "Empty")
				{
					aTools.Slots[I] = null;
				}
				else if (Enum.TryParse<tEditMode>(Value, out var Mode) && Enum.IsDefined(Mode))
				{
					aTools.Slots[I] = Mode;
				}
			}
		}
		catch (Exception Error) when (Error is IOException or UnauthorizedAccessException or ArgumentException)
		{ /* Use the defaults if settings cannot be read. */
		}
	}

	internal static void Draw(mRef.tRef<tUIPanel> aRoot, tWindowState aState)
	{
		var Root = aRoot.RequireOpenPanel();
		var Width = Root.Draw.Size.X;

		using var Panel = new mRef.tRef<tUIPanel>(
			Root with
			{
				Draw = new(
					(0, Root.Draw.Size.Y - Height(aState) - mVoxelChrome.StatusHeight),
					(Width, Height(aState)),
					new("tool-shortcuts"),
					[new mUICommands.tFillRect(default, (Width, Height(aState)), new(24, 30, 37))]
				),
				Input = aState.File.Dialog == mVoxelEditorFiles.tDialog.None ? Root.Input : mUIInput.tSnapshot.Empty,
				AutomationRequests =
				aState.File.Dialog == mVoxelEditorFiles.tDialog.None ? Root.AutomationRequests : [],
				IsRoot = false,
				Size = default,
			}
		);

		Panel.With<mUIButton.tStyle>(
			a => a with { PaddingX = 6, PaddingY = 5 },
			aP =>
			aP.AddListV(
				a => a with { Padding = tUIPadding.All(6), MinSpacing = 5 },
				aP =>
				{
					aP.AddListH(
						a => a with { MinSpacing = 6 },
						aRow =>
						{
							if (aState.Scene != null) { mVoxelMouseTools.DrawScene(aRow, aState); }
							else
							{
								foreach (var Mode in new[] { tEditMode.Pick, tEditMode.Paint, tEditMode.Build, tEditMode.Erase })
								{
									if (mVoxelChrome.Button(aRow, aState, $"edit-mode-{Mode}", Icon(Mode), Name(Mode), Name(Mode) + " | Click or drag with the left mouse button", aState.MouseTools.Mode == mVoxelMouseTools.tMode.Edit && aState.Editor.EditMode == Mode && !mVoxelSelection.IsSelecting(aState))) { mVoxelEditorCommands.Tool(aState, Mode); }
								}
							
								if (mVoxelChrome.Button(aRow, aState, "voxel-quad-view", mVoxelIcons.tIcon.Grid, "Toggle 1 / 4 views", "Toggle 1 / 4 views | Ctrl+Alt+Q", aState.Settings.QuadView)) { mVoxelQuadView.Toggle(aState); }
								if (mVoxelChrome.Button(aRow, aState, "voxel-layers", mVoxelIcons.tIcon.Layers, "Edit planes", "Edit planes | Choose planes with the plane tool", aState.QuadView.Layers.Enabled)) { if (aState.QuadView.Layers.Enabled && aState.MouseTools.Mode != mVoxelMouseTools.tMode.Edit) { mVoxelMouseTools.Select(aState, mVoxelMouseTools.tMode.Edit); } else { mVoxelLayers.Toggle(aState); } }
								if (mVoxelChrome.Button(aRow, aState, "voxel-selection", mVoxelIcons.tIcon.Select, "Selection", "Selection | Drag in an axis view | Esc cancels", mVoxelSelection.IsSelecting(aState) && aState.MouseTools.Mode == mVoxelMouseTools.tMode.Edit)) { mVoxelSelection.Tool(aState, mVoxelSelection.IsSelecting(aState) && aState.MouseTools.Mode == mVoxelMouseTools.tMode.Edit ? mVoxelSelection.tTool.None : mVoxelSelection.tTool.Select); }
								if (mVoxelChrome.Button(aRow, aState, "voxel-references", mVoxelIcons.tIcon.Folder, "Reference items", "Open / close reference items in the side panel", aState.References.ShowDock)) { if (aState.References.ShowDock) { aState.References.ShowDock = false; } else { mVoxelReferencesView.Open(aState); } }
								aRow.AddText(mVoxelMouseTools.Name(aState));
								mVoxelMouseTools.DrawBrush(aRow, aState);
							}
						}
					);

					aP.AddListH(
						a => a with { MinSpacing = 4 },
						aRow =>
						{
							if (aState.Scene == null)
							{
								for (var I = 0; I < 9; I++)
								{
									var Mode = aState.Tools.Slots[I];
									var Label = $"{I + 1} " + (Mode is { } M ? Name(M) : "Empty");
									if (mVoxelChrome.Button(aRow, aState, $"tool-slot-{I + 1}", Mode is { } Tool ? Icon(Tool) : mVoxelIcons.tIcon.Add, Label, Label + $" | {I + 1}: use | Assign slots: bind current tool", aState.MouseTools.Mode == mVoxelMouseTools.tMode.Edit && Mode == aState.Editor.EditMode && !mVoxelSelection.IsSelecting(aState), aHeight: 28, aWidth: 42, aBadge: (I + 1).ToString())) { Slot(aState, I, aState.Tools.AssignSlots); }
								}
								
								if (mVoxelChrome.Button(aRow, aState, "tool-slot-assign", mVoxelIcons.tIcon.Settings, "Assign slots", "Toggle assignment, then click a numbered slot to bind the active voxel tool", aState.Tools.AssignSlots, aHeight: 28)) { aState.Tools.AssignSlots = !aState.Tools.AssignSlots; }
							}
							
							mVoxelMouseTools.DrawNavigation(aRow, aState);
						}
					);
					
					mVoxelLayers.DrawTools(aP, aState);
				}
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
}