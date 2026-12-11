using System;
using System.IO;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using static mV2;
using static mVoxelEditorWin;

internal static class LibraryTagChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext)
	{
		var Checks = 0;
		var Folder = Path.Combine(Path.GetTempPath(), "VoxelTags-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);

		try
		{
			var Names = new[]
			{
				"a_Wood[wood][warm]",
				"b_Table[wood][cold]",
				"c_Lamp[metal][cold]",
				"d_Panel[metal][cold]",
			};
			
			foreach (var Name in Names)
			{
				mVoxelSprite.Save(Path.Combine(Folder, Name + ".van"), mVoxelSprite.Create(4));
				mVoxelEnvironment.Save(Path.Combine(Folder, Name + ".venv"), new());
			}
			
			var Data = new mVoxelLibrary.tFolder
			{
				Items = Names.SelectMany(a => new[] { Path.Combine(Folder, a + ".van"), Path.Combine(Folder, a + ".venv") }).ToArray(),
			};
			
			Check(mVoxelLibrary.TagCounts(Data).SequenceEqual(new[] { ("cold", 6), ("metal", 4), ("wood", 4), ("warm", 2) }), "Items tag counts omitted scenes.");
			Data.ItemQuery = "[wood]";
			Check(mVoxelLibrary.TagCounts(Data).SequenceEqual(new[] { ("cold", 2), ("warm", 2) }), "Selected tags are not excluded or their AND filter was ignored.");
			Data.ItemQuery = "Table [wood]";
			Check(mVoxelLibrary.TagCounts(Data).SequenceEqual(new[] { ("cold", 2) }), "The name filter did not narrow tag counts.");

			foreach (var Gpu in new[] { false, true })
			{
				using var State = new tWindowState
				{
					Editor = mVoxelEditor.Create(V2(720, 640), 1),
					UIRenderer = aContext.Renderer,
					ShowAssets = false,
				};
				
				State.File.AssetsDirectory = Folder;
				State.Editor.MousePos = V2(-1);
				
				if (Gpu)
				{
					ToggleRenderer(State);
				}
				
				void Draw() => mVoxelEditorUI.Draw(State, aContext, mUIInput.tSnapshot.Empty);
				
				void Invoke(tText aId)
				{
					aContext.QueueUIAutomationRequest(new(new(aId), mUIAutomationShared.tAction.Invoke, null));
					Draw();
					Draw();
				}
				
				void Set(tText aId, tText aValue)
				{
					aContext.QueueUIAutomationRequest(new(new(aId), mUIAutomationShared.tAction.SetValue, aValue));
					Draw();
					Draw();
				}
				
				Draw();
				Invoke("tab-plus");
				Invoke("library-item-type-Voxels");
				var Actual = State.Library.Folders[Folder];

				foreach (var Scene in new[] { false, true })
				{
					const tText Prefix = "library-item-";
					Invoke(Scene ? "library-item-type-Scenes" : "library-item-type-Voxels");
					Invoke(Prefix + "tag-add-wood");
					
					Check(
						mVoxelLibrary
						.SelectedTags(Actual.ItemQuery)
						.SequenceEqual(new[] { "wood" }),
						"Clicking a tag did not select it."
					);
					
					var Remove = aContext.State.ElementRectsPrev[new(Prefix + "tag-remove-wood")];
					var Candidate = aContext.State.ElementRectsPrev[new(Prefix + "tag-add-cold")];
					
					Check(
						Remove.Pos.X < Candidate.Pos.X && Remove.Pos.Y == Candidate.Pos.Y,
						"Selected tags do not precede suggestions in a single row."
					);
					
					Check(
						mVoxelLibrary.TagCounts(Actual).SequenceEqual(new[] { ("cold", 1), ("warm", 1) }),
						"UI tag counts ignore selected filters."
					);
					
					Set(Prefix + "filter", "Table [wood] [cold]");
					Invoke(Prefix + "tag-remove-wood");
					var Query = Actual.ItemQuery;
					
					Check(
						Query.Contains("Table") && mVoxelLibrary.SelectedTags(Query).SequenceEqual(new[] { "cold" }),
						"Removing a tag discarded name search or other selected tags."
					);
					
					Check(
						mVoxelLibrary.TagCounts(Actual).SequenceEqual(new[] { ("wood", 1) }),
						"Removing a selected tag produced incorrect counts."
					);
					
					Set(Prefix + "filter", "");
				}

				Check(
					State.Documents.Count == 1 && State.Editor.Revision == 0 && !State.History.CanUndo,
					"Tag filtering edited or opened a document."
				);

				var ScenePath = Path.Combine(Folder, Names[0] + ".venv");
				Invoke("library-item-type-Scenes");
				Check(aContext.State.ElementRectsPrev.ContainsKey(new(mVoxelLibrary.Id(ScenePath))), "The Items scene filter omitted scene files.");
				Invoke(mVoxelLibrary.Id(ScenePath) + "-select");
				Check(!aContext.State.ElementRectsPrev.ContainsKey(new("library-voxel-rotate-x-minus-select")), "A scene showed voxel-only tools.");
				Set("library-edit-name", "Scene copy");
				aContext.QueueUIAutomationRequest(new(new("library-edit-name"), mUIAutomationShared.tAction.Focus, null));
				Draw();
				mVoxelEditorUI.Draw(State, aContext, mUIInput.tSnapshot.Empty with { KeysPressed = [SDL3.SDL.Keycode.Return] });
				Draw();
				var RenamedScene = Path.Combine(Folder, "Scene copy[wood][warm].venv");
				Check(File.Exists(RenamedScene) && !File.Exists(ScenePath) && Actual.SelectedPath == RenamedScene, "Enter did not save the scene name and preserve its tags.");
				Invoke("library-edit-tag-remove-wood");
				Check(Actual.SelectedPath == Path.Combine(Folder, "Scene copy[warm].venv"), "A tag click did not remove the tag immediately.");
				Set("library-new-tag", "new");
				Invoke("library-edit-tag-add");
				RenamedScene = Path.Combine(Folder, "Scene copy[warm][new].venv");
				Check(File.Exists(RenamedScene) && Actual.SelectedPath == RenamedScene, "A tag click did not save the added tag.");
				Invoke("library-delete");
				Check(aContext.State.ElementRectsPrev.ContainsKey(new("library-delete-confirm")) && File.Exists(RenamedScene), "Deleting skipped confirmation.");
				Invoke("file-cancel");
				Check(File.Exists(RenamedScene), "Canceling delete removed the scene.");
				Invoke("library-delete");
				Invoke("library-delete-confirm");
				Check(!File.Exists(RenamedScene) && Actual.SelectedPath.Length == 0, "Confirmed deletion did not remove the scene and clear selection: " + State.File.Error);
				mVoxelEnvironment.Save(ScenePath, new());

				var VoxelPath = Path.Combine(Folder, Names[0] + ".van");
				var Clip = mVoxelAnimation.Create(mVoxelSprite.Create(4));
				Clip.FramesPerSecond = 17;
				Clip.Origin = new(mV3.V3(-1, 0, 1), false);
				Clip.Mode = mVoxelAnimation.tMode.Bouncing;
				Clip.Frames[0].Voxels[0, 0, 0] = mVoxelRenderer.RGB(4, 0, 0);
				var SecondFrame = mVoxelRenderer.CloneVoxels(Clip.Frames[0].Voxels);
				SecondFrame[1, 0, 0] = mVoxelRenderer.RGB(0, 4, 0);
				Clip.Frames.Add(new() { Voxels = SecondFrame, Reference = 1 });
				mVoxelAnimation.Save(VoxelPath, Clip);
				Invoke("library-item-type-Voxels");
				Invoke(mVoxelLibrary.Id(VoxelPath) + "-select");
				
				void WaitForPreviews()
				{
					for (var I = 0; I < 120 && State.Library.Tools?.Next != 18; I++)
					{
						Draw();
						System.Threading.Thread.Sleep(5);
					}
					
					Check(State.Library.Tools?.Images.Count(a => a is { Error: null, Texture: not 0 }) == 18, "Some dock previews did not render.");
				}

				WaitForPreviews();
				
				var Tiles = aContext.State.ElementRectsPrev.Where(a => a.Key.Value.StartsWith("library-voxel-") && a.Key.Value.EndsWith("-preview"))
				.OrderBy(a => a.Value.Pos.Y).ThenBy(a => a.Value.Pos.X).ToArray();
				
				Check(Tiles.Length == 18 && Tiles.GroupBy(a => a.Value.Pos.Y).All(a => a.Count() == 3), "The dock is not a three-column, six-row preview grid.");
				var TransformRows = new[] { "rotate-{0}-plus", "rotate-{0}-half", "rotate-{0}-minus", "mirror-{0}" };
				var Transforms = TransformRows.SelectMany(Row => "xyz".Select(Axis => "library-voxel-" + tText.Format(Row, Axis) + "-preview"));
				Check(Tiles.Take(12).Select(a => a.Key.Value).SequenceEqual(Transforms) && Tiles.Skip(12).All(a => a.Key.Value.StartsWith("library-voxel-smooth-")), "The dock ordered the rotations, mirrors or smoothing modes incorrectly.");
				Invoke("library-voxel-rotate-z-plus-select");
				var Saved = mVoxelAnimation.Load(VoxelPath);
				Check(Saved.Mode == Clip.Mode && Saved.FramesPerSecond == 17 && Saved.Frames.Count == 2 && Saved.Frames[1].Reference == 1, "A library transform changed animation metadata.");
				Check(Saved.Frames[0].Voxels[3, 0, 0] == Clip.Frames[0].Voxels[0, 0, 0] && Saved.Frames[1].Voxels[3, 1, 0] == SecondFrame[1, 0, 0], "Rotation did not transform every animation frame.");
				
				foreach (var (Axis, Red, Green) in new[] { ('x', (3, 3, 3), (3, 2, 3)), ('y', (0, 3, 0), (0, 2, 0)), ('z', (3, 0, 0), (3, 1, 0)) })
				{
					WaitForPreviews();
					Invoke($"library-voxel-rotate-{Axis}-half-select");
					Saved = mVoxelAnimation.Load(VoxelPath);
					Check(Saved.Frames[0].Voxels[Red.Item1, Red.Item2, Red.Item3] == Clip.Frames[0].Voxels[0, 0, 0] && Saved.Frames[1].Voxels[Green.Item1, Green.Item2, Green.Item3] == SecondFrame[1, 0, 0], $"180-degree rotation around {Axis} did not transform every frame.");
				}
				
				WaitForPreviews();
				Invoke("library-voxel-smooth-Expand2-select");
				var Smoothed = mVoxelAnimation.Load(VoxelPath);
				Check(Smoothed.Origin == Clip.Origin, "Library actions lost the axis origin.");
				Check(Smoothed.Frames.All(a => mVoxelRenderer.CustomColors(a.Voxels).SmoothMode == mVoxelRenderer.tSmoothingMode.Expand2), "Library smoothing was not saved on all frames.");
				Check(State.Documents.Count == 1 && State.Editor.Revision == 0 && State.WorkspaceTab == mVoxelWorkspace.tTab.Library, "A library file action opened or edited an editor tab.");
			}
		}
		finally
		{
			Directory.Delete(Folder, true);
		}

		return Checks;
		
		void Check(tBool aValue, tText aMessage)
		{
			if (!aValue)
			{
				throw new Exception(aMessage);
			}
			
			Checks++;
		}
	}
}