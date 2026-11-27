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
				mVoxelSprite.Save(Path.Combine(Folder, Name + ".vxx"), mVoxelSprite.Create(4));
				mVoxelEnvironment.Save(Path.Combine(Folder, Name + ".venv"), new());
			}
			
			var Data = new mVoxelLibrary.tFolder
			{
				Items = Names.Select(a => Path.Combine(Folder, a + ".vxx")).ToArray(),
				Scenes = Names.Select(a => Path.Combine(Folder, a + ".venv")).ToArray(),
			};

			foreach (var Scene in new[] { false, true })
			{
				Check(
					mVoxelLibrary
					.TagCounts(Data, Scene)
					.SequenceEqual(new[] { ("cold", 3), ("metal", 2), ("wood", 2), ("warm", 1) }),
					"Tags are not sorted by filtered frequency and then name."
				);
				
				if (Scene)
				{
					Data.SceneQuery = "[wood]";
				}
				else
				{
					Data.ItemQuery = "[wood]";
				}
				
				Check(
					mVoxelLibrary.TagCounts(Data, Scene).SequenceEqual(new[] { ("cold", 1), ("warm", 1) }),
					"Selected tags are not excluded or their AND filter was ignored."
				);
				
				if (Scene)
				{
					Data.SceneQuery = "Table [wood]";
				}
				else
				{
					Data.ItemQuery = "Table [wood]";
				}
				
				Check(
					mVoxelLibrary.TagCounts(Data, Scene).SequenceEqual(new[] { ("cold", 1) }),
					"The name filter did not narrow tag counts."
				);
				
				if (Scene)
				{
					Data.SceneQuery = "";
				}
				else
				{
					Data.ItemQuery = "";
				}
			}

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
				var Actual = State.Library.Folders[Folder];

				foreach (var Scene in new[] { false, true })
				{
					var Prefix = Scene ? "library-scene-" : "library-item-";
					Invoke(Prefix + "tag-add-wood");
					
					Check(
						mVoxelLibrary
						.SelectedTags(Scene ? Actual.SceneQuery : Actual.ItemQuery)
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
						mVoxelLibrary.TagCounts(Actual, Scene).SequenceEqual(new[] { ("cold", 1), ("warm", 1) }),
						"UI tag counts ignore selected filters."
					);
					
					Set(Prefix + "filter", "Table [wood] [cold]");
					Invoke(Prefix + "tag-remove-wood");
					var Query = Scene ? Actual.SceneQuery : Actual.ItemQuery;
					
					Check(
						Query.Contains("Table") && mVoxelLibrary.SelectedTags(Query).SequenceEqual(new[] { "cold" }),
						"Removing a tag discarded name search or other selected tags."
					);
					
					Check(
						mVoxelLibrary.TagCounts(Actual, Scene).SequenceEqual(new[] { ("wood", 1) }),
						"Removing a selected tag produced incorrect counts."
					);
					
					Set(Prefix + "filter", "");
				}

				Check(
					State.Documents.Count == 1 && State.Editor.Revision == 0 && !State.History.CanUndo,
					"Tag filtering edited or opened a document."
				);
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