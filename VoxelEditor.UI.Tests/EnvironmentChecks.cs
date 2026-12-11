using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mVoxelEditorFiles;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class EnvironmentChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext, tText? aScreenshots)
	{
		var Checks = 0;
		var Scratch = Path.Combine(Path.GetTempPath(), "VoxelScenes-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Scratch);

		try
		{
			Check(
				mVoxelAssets.TryParse("abc12_Sofa_soft[Wohnen][Stoff].van", out var Parsed)
				&& Parsed.Id == "abc12"
				&& Parsed.Name == "Sofa_soft"
				&& Parsed.Tags.SequenceEqual(new[] { "wohnen", "stoff" }),
				"ID/name/tag parsing failed."
			);
			
			Check(
				!mVoxelAssets.TryParse("Sofa.van", out _) && !mVoxelAssets.TryParse("abc_Sofa[tag].venv", out _),
				"Non-assets were accepted as stable IDs."
			);
			
			Check(
				mVoxelAssets.Matches(Parsed, "sofa [WOHNEN] [stoff]")
				&& !mVoxelAssets.Matches(Parsed, "[wohn]")
				&& !mVoxelAssets.Matches(Parsed, "[holz]"),
				"Tag filters must combine exact tags and case-insensitive text."
			);
			
			Check(
				mVoxelAssets.SuggestTags([Parsed], "[wohnen] [st").SequenceEqual(new[] { "stoff" })
				&& mVoxelAssets.CompleteTag("[wohnen] [st", "stoff") == "[wohnen] [stoff] ",
				"Tag completion damaged existing filters."
			);
			
			var Manual = Path.Combine(Scratch, "manual.venv");
			
			File.WriteAllText(
				Manual,
				"assets:\n|0=first\n|1=second\ninstances:\n|0:\n||assetIndex=1\n||position=-4,27,2\n||rotation=3\n"
			);
			
			var Data = mVoxelEnvironment.Load(Manual);
			
			Check(
				Data.Assets[1] == "second"
				&& Data.Instances[0].AssetIndex == 1
				&& Data.Instances[0].Position.SequenceEqual(new[] { -4, 27, 2 })
				&& Data.Instances[0].Rotation == 3,
				"The manual scene fixture was decoded incorrectly."
			);
			
			mVoxelEnvironment.Save(Manual, Data);
			
			Check(
				mVoxelEnvironment.Load(Manual).Instances[0].Position[0] == -4,
				"Scene round trip lost negative positions."
			);

			foreach (
				var Text in new[]
				{
					"{}",
					"version=2\nassets:\ninstances:\n",
					"assets:\n|0=x.van\ninstances:\n",
					"assets:\n|0=x\n|1=X\ninstances:\n",
					"assets:\n|0=x\ninstances:\n|0:\n||assetIndex=1\n||position=0,0,0\n",
					"assets:\n|0=x\ninstances:\n|0:\n||assetIndex=0\n||position=0,0\n",
					"assets:\n|0=x\ninstances:\n|0:\n||assetIndex=0\n||position=0,0,0\n||rotation=4\n",
				}
			)
			{
				File.WriteAllText(Manual, Text);
				Reject(() => mVoxelEnvironment.Load(Manual));
			}

			foreach (var Gpu in new[] { false, true })
			{
				var DirectoryName = Path.Combine(Scratch, Gpu ? "GPU" : "CPU");
				Directory.CreateDirectory(DirectoryName);
				var Voxels = mVoxelSprite.Create(32);

				for (var Z = 0; Z < 7; Z += 1)
				{
					for (var Y = 10; Y < 17; Y += 1)
					{
						for (var X = 10; X < 17; X += 1)
						{
							Voxels[X, Y, Z] = Z == 6 ? RGB(0, 4, 0) : RGB(4, 1, 0);
						}
					}
				}

				var Names = Enumerable
				.Range(0, 40)
				.Select(a => $"a{a:00}_Cube{a}[haus][test][{(a % 2 == 0 ? "holz" : "stein")}].van")
				.ToArray();
				
				foreach (var Name in Names)
				{
					mVoxelSprite.Save(Path.Combine(DirectoryName, Name), Voxels);
				}
				
				var ScenePath = Path.Combine(DirectoryName, "fixture.venv");
				
				mVoxelEnvironment.Save(
					ScenePath,
					new()
					{
						Assets = ["a00", "a01"],
						Instances =
						[
							new() { AssetIndex = 0, Position = [0, 0, 0] },
							new()
							{
								AssetIndex = 1,
								Position = [27, 0, 0],
								Rotation = 1,
							},
						],
					}
				);
				
				using var State = new tWindowState
				{
					ShowView = true,
					ShowLighting = true,
					ShowDebug = true,
					ShowObjects = true,
					ShowColorDefaults = true,
					Editor = mVoxelEditor.Create(V2(976, 768), 1),
				};
				
				State.File.AssetsDirectory = DirectoryName;
				SetIsometricView(State);
				State.Editor.MousePos = V2(-1);
				
				void Draw(mUIInput.tSnapshot? aInput = null)
				{
					mVoxelEditorUI.Draw(State, aContext, aInput ?? mUIInput.tSnapshot.Empty);
					NativeCapture.Read(State);
				}
				
				void Invoke(tText aId)
				{
					if (EditorTestCommands.TryInvoke(State, aContext, aId, () => Draw())) { return; }
					aContext.QueueUIAutomationRequest(new(new(aId), mUIAutomationShared.tAction.Invoke, null));
					Draw();
				}
				
				void Set(tText aId, tText aValue)
				{
					aContext.QueueUIAutomationRequest(new(new(aId), mUIAutomationShared.tAction.SetValue, aValue));
					Draw();
				}
				
				void OpenFile(tText aName)
				{
					Request(State, aContext, tAction.Open);
					Draw();
					Set("file-name", aName);
					Invoke("file-open-confirm");
					Draw();
				}

				void Click(tV2 aPixel, tNat8 aButton = 1)
				{
					var P = CanvasInput.At(aContext, State, aPixel);
					SDL.RenderCoordinatesToWindow(aContext.Renderer, P.X, P.Y, out var X, out var Y);

					foreach (var Type in new[] { SDL.EventType.MouseButtonDown, SDL.EventType.MouseButtonUp })
					{
						var Event = new SDL.Event { Type = (tNat32)Type };
						Event.Button.Button = aButton;
						Event.Button.X = X;
						Event.Button.Y = Y;
						State.Events.Enqueue(Event);
					}

					Draw();
				}

				void Drag(tV2 aPixel, tV2 aDelta, tNat8 aButton, tBool aControl = true)
				{
					State.ControlDown = aButton == 1 && aControl;
					
					void Position(tV2 aPoint, out tReal32 aX, out tReal32 aY)
					{
						var P = CanvasInput.At(aContext, State, aPoint);
						SDL.RenderCoordinatesToWindow(aContext.Renderer, P.X, P.Y, out aX, out aY);
					}
					
					Position(aPixel, out var X, out var Y);
					var Down = new SDL.Event { Type = (tNat32)SDL.EventType.MouseButtonDown };
					Down.Button.Button = aButton;
					Down.Button.X = X;
					Down.Button.Y = Y;
					State.Events.Enqueue(Down);
					Position(aPixel + aDelta, out X, out Y);
					var Motion = new SDL.Event { Type = (tNat32)SDL.EventType.MouseMotion };
					Motion.Motion.X = X;
					Motion.Motion.Y = Y;
					State.Events.Enqueue(Motion);
					var Up = new SDL.Event { Type = (tNat32)SDL.EventType.MouseButtonUp };
					Up.Button.Button = aButton;
					Up.Button.X = X;
					Up.Button.Y = Y;
					State.Events.Enqueue(Up);
					Draw();
				}

				Draw();
				
				if (Gpu)
				{
					Invoke("renderer-toggle");
					Check(State.Editor.RenderEnv.Renderer != null, "Scene checks require OpenGL.");
				}
				
				var Original = State.Editor.TargetBlock;
				Original[0, 0, 0] = RGB(4, 4, 4);
				State.Editor.Revision += 1;
				OpenFile("fixture.venv");
				
				Check(
					State.Scene != null
					&& State.Documents.Count == 2
					&& ReferenceEquals(State.Documents[0].Editor.TargetBlock, Original)
					&& State.Documents[0].Editor.Revision != State.Documents[0].SavedRevision,
					"Opening a scene lost the previous dirty tab."
				);
				
				Check(
					State.Scene!.Data.Instances.Count == 2 && State.Scene.Linked.Count == 2 && State.Scene.Error == "",
					"Scene links were not resolved by ID."
				);
				
				var PixelIndex = Enumerable
				.Range(0, State.Pixels.Length)
				.Where(
					a =>
					State.Editor.Canvas.Color[a % State.Editor.Canvas.Size.X, a / State.Editor.Canvas.Size.X].Value
					!= 0
				)
				.MinBy(I => Math.Abs(I % State.Editor.Canvas.Size.X - State.Editor.Canvas.Size.X / 2) + Math.Abs(I / State.Editor.Canvas.Size.X - State.Editor.Canvas.Size.Y / 2));
				
				var Point = V2(PixelIndex % State.Editor.Canvas.Size.X, PixelIndex / State.Editor.Canvas.Size.X);
				var Expected = mVoxelSceneEditor.Pick(State, Point);
				Check(Expected >= 0, "The rendered scene did not pick an instance.");
				Click(Point);
				
				Check(
					State.Scene.Selected == Expected && State.Scene.Data.Instances.Count == 2,
					$"Scene selection failed: GPU={Gpu}, selected={State.Scene.Selected}, expected={Expected}, count={State.Scene.Data.Instances.Count}, pointerHit={State.Pointer.Hit}, mouse={State.Editor.MousePos}, point={Point}, dialog={State.File.Dialog}."
				);
				
				State.Scene.Zoom = 1;
				State.Scene.NeedsFit = false;
				Draw();
				
				Point = (
					from Y in Enumerable.Range(0, State.Editor.Canvas.Size.Y)
					from X in Enumerable.Range(0, State.Editor.Canvas.Size.X)
					let P = V2(X, Y)
					where !State.Editor.Canvas.Color[X, Y].IsEmpty() && mVoxelSceneEditor.Pick(State, P) == Expected
					select P
				).First();
				
				var BeforeDrag = State.Scene.Data.Instances[Expected].Position.ToArray();
				mVoxelMouseTools.Select(State, mVoxelMouseTools.tMode.Move);
				State.Scene.GridStep = 1;
				Drag(Point, (mV3.V3(3, 0, 0) * State.Editor.RenderEnv.Camera.M).XY(), 1);
				
				Check(
					State
					.Scene.Data.Instances[Expected]
					.Position.SequenceEqual(new[] { BeforeDrag[0] + 3, BeforeDrag[1], BeforeDrag[2] }),
					$"Dragging an instance did not follow the world grid: before={tText.Join(',', BeforeDrag)}, after={tText.Join(',', State.Scene.Data.Instances[Expected].Position)}, selected={State.Scene.Selected}, expected={Expected}."
				);
				
				mVoxelMouseTools.Select(State, mVoxelMouseTools.tMode.Pan);
				var CenterBeforePan = State.Scene.Center;
				var RevisionBeforePan = State.Editor.Revision;
				Drag(State.Editor.Canvas.Size / 2, (mV3.V3(9, 0, 0) * State.Editor.RenderEnv.Camera.M).XY(), 1, false);
				
				Check(
					State.Scene.Center == CenterBeforePan - mV3.V3(9, 0, 0)
					&& State.Editor.Revision == RevisionBeforePan,
					"Left-drag panning changed scene contents or used the wrong projection."
				);
				
				Set("scene-x", "-11");
				Set("scene-y", "8");
				Set("scene-z", "2");
				Invoke("scene-rotate");
				Invoke("scene-apply");
				
				Check(
					State.Scene.Data.Instances[Expected].Position.SequenceEqual(new[] { -11, 8, 2 }) && IsDirty(State),
					"Instance placement fields did not update the scene."
				);
				
				Invoke("scene-duplicate");
				
				Check(
					State.Scene.Data.Instances.Count == 3 && State.Scene.Data.Instances[^1].Position[0] == -10,
					"Duplicating an instance lost its placement or grid offset."
				);
				
				State.AltDown = false;
				Invoke("scene-remove");
				Check(State.Scene.Data.Instances.Count == 2, "Removing an instance failed.");
				Invoke("file-save");
				
				Check(
					!IsDirty(State) && mVoxelEnvironment.Load(ScenePath).Instances.Count == 2,
					"Saving a scene wrote the wrong file format."
				);
				
				Invoke("scene-asset");
				
				Check(
					Names.Count(a => aContext.State.ElementRectsPrev.ContainsKey(new("asset-" + a))) >= 8,
					$"The enlarged asset browser still shows too few assets. dialog={State.File.Dialog}, selecting={State.File.SelectingAsset}, entries={State.File.Entries.Length}, count={Names.Count(a => aContext.State.ElementRectsPrev.ContainsKey(new("asset-" + a)))}"
				);
				
				Set("file-filter", "[ho");
				Draw(mUIInput.tSnapshot.Empty with { KeysPressed = ImmutableHashSet.Create(SDL.Keycode.Tab) });
				
				Check(
					State.File.Query == "[holz] " && Filtered(State).Length == 20,
					"Keyboard tag completion failed to filter the asset browser."
				);
				
				Invoke("file-filter-clear");
				
				Check(
					State.File.Query == "" && Filtered(State).Length == 40,
					"Clearing the tag filter did not restore all assets."
				);
				
				Set("file-filter", "[holz] ");
				Invoke("asset-" + Names[2]);
				Invoke("file-open-confirm");
				
				Check(
					State.Documents.Count == 2 && State.Scene.AssetId == "a02" && !State.Scene.PlaceMode,
					"Choosing a linked asset opened an unwanted document tab."
				);
				
				Click(State.Editor.Canvas.Size / 2);
				Check(State.Scene.Data.Instances.Count == 2, "A viewport click placed the selected library asset.");
				DockInput.Drag(State, aContext, "a02", () => Draw());
				
				Check(
					State.Scene.Data.Instances.Count == 3 && State.Scene.Data.Assets.Contains("a02"),
					"Placing a linked asset on the scene grid failed."
				);
				
				Invoke("file-save-as");
				Set("file-name", "SceneCopy");
				Invoke("file-save-confirm");
				var CopyPath = Path.Combine(DirectoryName, "SceneCopy.venv");
				
				Check(
					State.File.Path == CopyPath && mVoxelEnvironment.Load(CopyPath).Assets.All(mVoxelAssets.IsId),
					"Save As stored file names instead of stable IDs."
				);
				
				OpenFile(Names[0]);
				
				Check(
					State.Documents.Count == 3 && State.Scene == null,
					"Opening a sprite did not create a voxel-editor tab."
				);
				
				Invoke("tabs-prev");
				Invoke("tab-" + State.Documents[1].Id);
				
				Check(
					State.Scene != null && State.File.Path == CopyPath,
					"Clicking a scene tab did not restore its document."
				);
				
				Invoke("tabs-next");
				Invoke("tab-" + State.Documents[2].Id);
				
				Check(
					State.Scene == null && State.File.Path!.EndsWith(Names[0]),
					"Clicking an asset tab did not restore voxel mode."
				);
				
				Check(
					State.TextureSize == State.Editor.Canvas.Size
					&& State.Pixels.Length == State.Editor.Canvas.Size.X * State.Editor.Canvas.Size.Y,
					"Switching between scene and sprite tabs retained the other document's output buffer."
				);
				
				Invoke("file-save-as");
				State.File.SaveId = "a01";
				Set("file-name", "Collision");
				Invoke("file-save-confirm");
				
				Check(
					State.File.Error.Length > 0
					&& State.File.Path!.EndsWith(Names[0])
					&& mVoxelAssets.Index(DirectoryName).Count == 40,
					"Save As redirected an existing ID to another asset file."
				);
				
				Invoke("file-cancel");
				Invoke("file-save-as");
				Set("file-name", "AssetCopy");
				Set("file-tags", "test, holz");
				Invoke("file-save-confirm");
				
				Check(
					mVoxelAssets.TryParse(State.File.Path!, out var CopyAsset)
					&& CopyAsset.Id != "a00"
					&& mVoxelAssets.Index(DirectoryName).Count == 41,
					"Copying a .van reused the original stable ID."
				);
				
				State.Editor.TargetBlock[0, 0, 0] = RGB(4, 0, 4);
				State.Editor.Revision += 1;
				var CopyId = CopyAsset.Id;
				Invoke("file-rename");
				Set("file-name", "EditedName");
				Set("file-tags", "neu, holz");
				Invoke("file-rename-confirm");
				
				Check(
					mVoxelAssets.Index(DirectoryName)[CopyId].Name == "EditedName" && IsDirty(State),
					"Renaming changed the ID or discarded unsaved voxel edits."
				);
				
				OpenFile(Names[0]);
				Invoke("file-rename");
				Set("file-name", "RenamedSource");
				Set("file-tags", "neu, holz");
				Invoke("file-rename-confirm");
				var Renamed = State.File.Path!;
				mVoxelDocuments.Activate(State, 1);
				Draw();
				
				Check(
					State.Scene!.Linked["a00"].Asset.Name == "RenamedSource"
					&& State.Scene.Error.Length == 0
					&& mVoxelEnvironment.Load(CopyPath).Assets.Contains("a00"),
					"Renaming an asset broke its scene references."
				);
				
				File.Move(Renamed, Path.Combine(DirectoryName, "a00_ExternalRename[holz].van"));
				mVoxelDocuments.Activate(State, 3);
				Draw();
				Invoke("file-save");
				
				Check(
					!File.Exists(Renamed) && State.File.Path!.EndsWith("a00_ExternalRename[holz].van"),
					"Saving after an external rename recreated the old filename and duplicated its ID."
				);
				
				var Count = State.Documents.Count;
				OpenFile("a00_ExternalRename[holz].van");
				
				Check(
					State.Documents.Count == Count && State.File.Path!.EndsWith("a00_ExternalRename[holz].van"),
					"External renaming duplicated the existing asset tab."
				);
				
				mVoxelDocuments.Activate(State, 1);
				Draw();
				var Missing = Path.Combine(DirectoryName, Names[1]);
				File.Move(Missing, Missing + ".off");
				mVoxelSceneEditor.Reload(State);
				Draw();
				
				Check(
					State.Scene!.Error.Contains("a01") && State.Scene.Data.Instances.Count == 3,
					"A missing asset silently removed scene instances."
				);
				
				File.Move(Missing + ".off", Missing);
				mVoxelSceneEditor.Reload(State);
				Draw();
				Check(State.Scene.Error.Length == 0, "Restoring a missing asset did not repair the scene.");
				var Duplicated = Path.Combine(DirectoryName, "a01_Duplicate[test].van");
				File.Copy(Missing, Duplicated);
				Reject(() => mVoxelAssets.Index(DirectoryName));
				File.Delete(Duplicated);
				var BeforeNew = State.Documents.Count;
				Invoke("file-new");
				Invoke("file-new-scene");
				Invoke("file-create");
				
				Check(
					State.Documents.Count == BeforeNew + 1
					&& State.Scene != null
					&& State.Scene.Data.Instances.Count == 0
					&& State.Scene.Data.Assets.Count == 0,
					"New did not create an empty environment tab."
				);
				
				Invoke("panel-Properties");
				Invoke("scene-apply");
				
				Check(
					State.Scene!.Data.Instances.Count == 0 && State.Scene.Error.Length > 0,
					"Applying with no selection created an unwanted instance."
				);
				
				Invoke("file-save");
				Set("file-name", "SceneCopy");
				Invoke("file-save-confirm");
				Invoke("file-overwrite");
				
				Check(
					State.File.Error.Length > 0
					&& State.File.Path == null
					&& mVoxelEnvironment.Load(CopyPath).Instances.Count == 3,
					"Save As overwrote a scene open in another tab."
				);
				
				Invoke("file-cancel");
				Invoke("file-save");
				Set("file-name", "EmptyScene");
				Invoke("file-save-confirm");
				
				Check(
					mVoxelEnvironment.Load(Path.Combine(DirectoryName, "EmptyScene.venv")).Instances.Count == 0,
					"Saving an empty environment failed."
				);
				
				Invoke("tab-close-" + State.Documents[State.ActiveDocument].Id);
				Check(State.Documents.Count == BeforeNew, "Closing a clean tab affected other documents.");
				Request(State, aContext, tAction.Close);
				Draw();
				Check(State.File.Dialog == tDialog.Unsaved, "Closing the window ignored dirty background tabs.");
				var ModalIndex = State.ActiveDocument;
				Invoke("tab-" + State.Documents[1].Id);
				
				Check(
					State.ActiveDocument == ModalIndex && State.File.Dialog == tDialog.Unsaved,
					"A modal dialog allowed a tab switch underneath it."
				);
				
				Invoke("file-cancel");
				
				Check(
					State.Documents.Any(a => ReferenceEquals(a.Editor.TargetBlock, Original)),
					"Cancelling Close lost a background tab."
				);

				for (var I = 0; I < 10 && aContext.Running; I += 1)
				{
					Request(State, aContext, tAction.Close);
					Draw();
					
					if (State.File.Dialog == tDialog.Unsaved)
					{
						Invoke("file-unsaved-discard");
					}
				}

				Check(!aContext.Running, "Discarding changes did not finish closing all tabs.");
				aContext.Running = true;
			}

			if (aScreenshots != null)
			{
				SDL.SetWindowSize(aContext.Window, 1600, 1000);
				
				using var State = new tWindowState
				{
					ShowView = true,
					ShowLighting = true,
					ShowDebug = true,
					ShowObjects = true,
					ShowColorDefaults = true,
					Editor = mVoxelEditor.Create(V2(976, 768), 1),
				};
				
				State.Editor.MousePos = V2(-1);
				SetIsometricView(State);
				
				void Draw()
				{
					mVoxelEditorUI.Draw(State, aContext, mUIInput.tSnapshot.Empty);
					NativeCapture.Read(State);
				}
				
				void Invoke(tText aId)
				{
					if (EditorTestCommands.TryInvoke(State, aContext, aId, () => Draw())) { return; }
					aContext.QueueUIAutomationRequest(new(new(aId), mUIAutomationShared.tAction.Invoke, null));
					Draw();
				}
				
				void Set(tText aId, tText aValue)
				{
					aContext.QueueUIAutomationRequest(new(new(aId), mUIAutomationShared.tAction.SetValue, aValue));
					Draw();
				}
				
				Request(State, aContext, tAction.OpenScene);
				Draw();
				Invoke("file-set-" + Path.GetFileName(EditorTestCommands.AssetDirectory("Wohnhaus.venv")));
				Set("file-name", "Wohnhaus.venv");
				Invoke("file-open-confirm");
				Draw();
				
				Check(
					State.Scene != null && State.Scene.Error.Length == 0 && State.Scene.Data.Instances.Count >= 60,
					"The shipped example does not resolve its linked assets."
				);
				
				Capture("environment", Draw);
				Invoke("scene-asset");
				Set("file-filter", "[haus] ");
				State.File.Scroll = 160;
				Draw();
				Capture("asset-browser", Draw);
				Invoke("file-cancel");
			}
		}
		finally
		{
			Directory.Delete(Scratch, true);
		}

		return Checks;

		void Check(tBool aCondition, tText aMessage)
		{
			if (!aCondition)
			{
				throw new Exception(aMessage);
			}
			
			Checks += 1;
		}
		
		void Reject(Action aAction)
		{
			try
			{
				aAction();
			}
			catch (InvalidDataException)
			{
				Checks += 1;
				return;
			}
			
			throw new Exception("Invalid scene data was accepted.");
		}

		void Capture(tText aName, Action aDraw)
		{
			Directory.CreateDirectory(aScreenshots!);
			SDL.GetCurrentRenderOutputSize(aContext.Renderer, out var W, out var H);
			var Target = SDL.CreateTexture(aContext.Renderer, SDL.PixelFormat.ARGB8888, SDL.TextureAccess.Target, W, H);

			try
			{
				if (Target == IntPtr.Zero || !SDL.SetRenderTarget(aContext.Renderer, Target))
				{
					throw new Exception(SDL.GetError());
				}
				
				SDL.SetRenderScale(aContext.Renderer, aContext.Scale, aContext.Scale);
				aDraw();
				var Surface = SDL.RenderReadPixels(aContext.Renderer, null);

				try
				{
					if (Surface == IntPtr.Zero || !SDL.SaveBMP(Surface, Path.Combine(aScreenshots!, aName + ".bmp")))
					{
						throw new Exception(SDL.GetError());
					}
				}
				finally
				{
					if (Surface != IntPtr.Zero)
					{
						SDL.DestroySurface(Surface);
					}
				}
			}
			finally
			{
				SDL.SetRenderTarget(aContext.Renderer, IntPtr.Zero);
				SDL.DestroyTexture(Target);
			}
		}
	}
}