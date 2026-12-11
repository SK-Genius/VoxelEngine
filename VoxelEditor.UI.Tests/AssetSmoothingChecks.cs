using System;
using System.IO;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mV3;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class AssetSmoothingChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext)
	{
		var Checks = 0;
		
		void Check(tBool aValue, tText aMessage)
		{
			if (!aValue)
			{
				throw new Exception(aMessage);
			}
			
			Checks++;
		}
		
		var Folder = Path.Combine(Path.GetTempPath(), "AssetSmoothingUI-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);
		tInt32[]? SoftwarePixels = null;
		tInt32[]? SoftwareScene = null;
		tSprite? SoftwareCanvas = null;

		try
		{
			foreach (var Native in new[] { false, true })
			{
				Console.WriteLine("Asset smoothing SDL: " + (Native ? "GPU" : "Software"));
				var Source = mVoxelSprite.Create(8);
				
				for (var Z = 2; Z <= 6; Z++)
				{
					for (var Y = 2; Y <= 6; Y++)
					{
						for (var X = 2; X <= 6; X++)
						{
							if (X < 4 || Y < 4 || Z < 4)
							{
								Source[X, Y, Z] = new tColor
								{
									Value = X % 2 == 0 ? cCustomColor1 : cCustomColor2,
								}.WithTransparency(Y == 2);
							}
						}
					}
				}
				
				CustomColors(Source).First = RGB(4, 0, 0);
				CustomColors(Source).Second = RGB(0, 0, 4);
				var Original = Source.Cast<tColor>().Select(a => a.Value).ToArray();
				var PathName = Path.Combine(Folder, Native ? "gpu_Test.van" : "cpu_Test.van");
				mVoxelSprite.Save(PathName, Source);
				
				using var State = new tWindowState
				{
					Editor = mVoxelEditor.Create(V2(720, 640), 1),
					UIRenderer = aContext.Renderer,
					ShowAssets = false,
					ShowView = true,
				};
				
				State.Settings.Voxel.DepthOutlines = State.Settings.VoxelSpace.DepthOutlines;
				State.File.AssetsDirectory = Folder;
				mVoxelDocuments.Add(State, Source, PathName);
				State.Editor.MousePos = V2(-1);
				State.Editor.RenderEnv._SetScale(1)._Update();
				
				if (Native)
				{
					ToggleRenderer(State);
				}
				
				void Draw()
				{
					mVoxelEditorUI.Draw(State, aContext, mUIInput.tSnapshot.Empty);
					NativeCapture.Read(State);
				}
				
				void Click(tText aId)
				{
					aContext.QueueUIAutomationRequest(new(new(aId), mUIAutomationShared.tAction.Invoke, null));
					Draw();
					Draw();
				}
				
				void Space(tBool aDown)
				{
					var E = new SDL.Event { Type = (tNat32)(aDown ? SDL.EventType.KeyDown : SDL.EventType.KeyUp) };
					E.Key.Key = SDL.Keycode.Space;
					State.Events.Enqueue(E);
					Draw();
				}
				
				Draw();
				var Before = State.Pixels.ToArray();
				var Shadow = State.Editor.Shadow.Deep.Cast<tInt16>().ToArray();
				
				var PlainPreview = State.Thumbnails.GetCurrent(aContext.Renderer, Source, State.Editor.Revision)
				.ReadPixelsForValidation().ToArray();
				
				Space(true);
				Check(Before.SequenceEqual(State.Pixels), "Holding Space must not smooth an asset with smoothing disabled.");
				Space(false);
				Click("model-smoothing");
				
				Check(
					Before.SequenceEqual(State.Pixels) && State.Editor.Canvas.Rgb.Cast<tInt32>().All(a => a == 0),
					"Editing must show original voxels even when the asset's smoothing option is enabled."
				);
				
				var Preview = State.Thumbnails.GetCurrent(aContext.Renderer, Source, State.Editor.Revision);
				var SmoothPreview = Preview.ReadPixelsForValidation().ToArray();
				Check(!PlainPreview.SequenceEqual(SmoothPreview), "The preview must show enabled smoothing without Space.");
				Space(true);
				
				Check(
					CustomColors(State.Editor.TargetBlock).Smoothing
					&& State.History.Changes.Count == 1
					&& mVoxelEditorFiles.IsDirty(State),
					"Smoothing toggle was not one undoable asset edit."
				);
				
				Check(
					ReferenceEquals(Source, State.Editor.TargetBlock)
					&& Original.SequenceEqual(Source.Cast<tColor>().Select(a => a.Value)),
					"Smoothing changed the original voxel geometry."
				);
				
				Check(
					Shadow.SequenceEqual(State.Editor.Shadow.Deep.Cast<tInt16>()),
					"Smoothing changed the shadowmap; shadows must keep the original voxels."
				);
				
				Check(
					!Before.SequenceEqual(State.Pixels) && State.Editor.Canvas.Rgb.Cast<tInt32>().All(a => a == 0),
					"Holding Space must smooth the geometry and keep palette colors."
				);
				
				Check(
					!Native
					|| State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer
					&& State.RendererError.Length == 0,
					"Smoothing fell back from the native GPU renderer."
				);

				for (var X = 0; X < State.Editor.Canvas.Size.X; X++)
				{
					for (var Y = 0; Y < State.Editor.Canvas.Size.Y; Y++)
					{
						if (State.Editor.Canvas.Color[X, Y].IsEmpty())
						{
							continue;
						}
						
						var P = State.Editor.Pick(V2(X, Y)) + V3(4);
						
						Check(
							P.IsInRange(V3(), V3(8)) && !Source[P.X, P.Y, P.Z].IsEmpty(),
							"Smoothing picking left the original voxel geometry."
						);
					}
				}

				var Smoothed = State.Pixels.ToArray();
				Click("edit-undo");

				if (Native)
				{
					Check(
						SoftwarePixels!.SequenceEqual(Smoothed),
						$"Software and GPU disagree on smoothed pixels: {SoftwarePixels!.Zip(Smoothed).Count(a => a.First != a.Second)} differences."
					);
				}
				else
				{
					SoftwarePixels = Smoothed;
				}

				Check(
					!CustomColors(State.Editor.TargetBlock).Smoothing
					&& Before.SequenceEqual(State.Pixels)
					&& !mVoxelEditorFiles.IsDirty(State),
					"Undo did not restore the original rendering and clean state."
				);
				
				Click("edit-redo");
				
				Check(
					CustomColors(State.Editor.TargetBlock).Smoothing && Before.SequenceEqual(State.Pixels),
					"Redo must restore the smoothing flag while retaining the original editing view."
				);
				
				Space(true);
				Check(Smoothed.SequenceEqual(State.Pixels), "Holding Space after Redo must restore the smoothed view.");
				var Revision = State.Editor.Revision;
				var History = State.History.Index;
				Space(false);
				
				Check(
					Before.SequenceEqual(State.Pixels) && !State.Editor.ShowSmoothing
					&& CustomColors(State.Editor.TargetBlock).Smoothing
					&& State.Editor.Revision == Revision && State.History.Index == History
					&& State.Thumbnails.GetCurrent(aContext.Renderer, State.Editor.TargetBlock, State.Editor.Revision)
					.ReadPixelsForValidation().SequenceEqual(SmoothPreview),
					"Releasing Space must restore the editing view without changing the asset flag, history or preview."
				);
				
				Space(true);
				State.Events.Enqueue(new SDL.Event { Type = (tNat32)SDL.EventType.WindowFocusLost });
				Draw();
				Check(Before.SequenceEqual(State.Pixels) && !State.Editor.ShowSmoothing, "Focus loss left smoothing active.");
				Space(false);
				
				Click("file-save");
				var Loaded = mVoxelSprite.Load(PathName);
				
				Check(
					CustomColors(Loaded).Smoothing
					&& Original.SequenceEqual(Loaded.Cast<tColor>().Select(a => a.Value))
					&& !mVoxelEditorFiles.IsDirty(State),
					"Saving smoothing changed voxel data or lost the flag."
				);
				
				mVoxelZoomUI.Toggle(State);
				Draw();
				mVoxelZoomUI.StepScene(State, -8);
				Draw();
				
				Check(
					State.Editor.Revision == State.File.SavedRevision
					&& CustomColors(State.Editor.TargetBlock).Smoothing,
					"Zoom changed the asset flag or document history."
				);
				
				var Id = Native ? "gpu" : "cpu";
				var Raw = CloneVoxels(Loaded);
				CustomColors(Raw).Smoothing = false;
				var RawId = Id + "raw";
				mVoxelSprite.Save(Path.Combine(Folder, RawId + "_Raw.van"), Raw);
				Space(true);
				
				mVoxelDocuments.Add(
					State,
					mVoxelSprite.Create(1),
					null,
					new()
					{
						NeedsFit = false,
						Zoom = 2,
						Data = new()
						{
							Assets = [Id],
							Instances =
							[
								new() { AssetIndex = 0 },
								new()
								{
									AssetIndex = 0,
									Position = [12, 0, 0],
									Rotation = 1,
									MirrorX = true,
									CustomColor1 = RGB(0, 4, 0).Value,
								},
							],
						},
					}
				);
				
				Draw();
				Draw();
				Check(!State.Editor.ShowSmoothing && State.HeldScaling == null, "Switching documents left smoothing active.");
				var SmoothedScene = State.Pixels.ToArray();
				Revision = State.Editor.Revision;
				History = State.History.Index;
				
				Check(State.Editor.Canvas.Rgb.Cast<tInt32>().All(a => a == 0), "Scene smoothing introduced mixed material colors.");
				
				Space(true);
				
				Check(
					SmoothedScene.SequenceEqual(State.Pixels) && !State.Editor.ShowSmoothing && State.HeldScaling == null,
					"Space must leave scene smoothing and scaling unchanged."
				);
				
				Check(
					State.Scene!.Error.Length == 0
					&& CustomColors(State.Scene.Linked[Id].Voxels).Smoothing
					&& Original.SequenceEqual(State.Scene.Linked[Id].Voxels.Cast<tColor>().Select(a => a.Value)),
					"Scene loading lost smoothing or replaced original geometry."
				);

				if (Native)
				{
					var Canvas = SoftwareCanvas!.Value;
					
					Check(
						Canvas.Size == State.Editor.Canvas.Size
						&& Canvas.Color.Cast<tColor>().SequenceEqual(State.Editor.Canvas.Color.Cast<tColor>())
						&& Canvas.Deep.Cast<tInt16>().SequenceEqual(State.Editor.Canvas.Deep.Cast<tInt16>())
						&& Canvas.Rgb.Cast<tInt32>().SequenceEqual(State.Editor.Canvas.Rgb.Cast<tInt32>()),
						"Software and GPU disagree on reduced scene geometry or RGB values."
					);

					for (var X = 0; X < Canvas.Size.X; X++)
					{
						for (var Y = 0; Y < Canvas.Size.Y; Y++)
						{
							if (Canvas.Color[X, Y].IsEmpty())
							{
								continue;
							}
							
							Check(
								Canvas.Normal[X, Y] == State.Editor.Canvas.Normal[X, Y]
								&& Canvas.PosBits[X, Y] == State.Editor.Canvas.PosBits[X, Y],
								"Software and GPU disagree on reduced scene normals or picking."
							);
						}
					}

					var OccupiedDifferences = Enumerable
					.Range(0, State.Pixels.Length)
					.Count(
						a =>
						!State
						.Editor.Canvas.Color[a % State.Editor.Canvas.Size.X, a / State.Editor.Canvas.Size.X]
						.IsEmpty()
						&& SoftwareScene![a] != State.Pixels[a]
					);
					
					Check(
						OccupiedDifferences == 0,
						"Software and GPU disagree on smoothed scene rotations or instance colors."
					);
					
					var Renderer = (mGpuResidentRenderer.tRenderer)State.Editor.RenderEnv.Renderer!;
					var Builds = Renderer.Statistics.SpriteBuilds;
					Draw();
					
					Check(
						Renderer.Statistics.SpriteBuilds == Builds,
						"An unchanged smoothing frame rebuilt temporary sprites."
					);
				}
				else
				{
					SoftwareScene = State.Pixels.ToArray();
					var Canvas = State.Editor.Canvas;
					
					SoftwareCanvas = new tSprite
					{
						Size = Canvas.Size,
						Color = (tColor[,])Canvas.Color.Clone(),
						Deep = (tInt16[,])Canvas.Deep.Clone(),
						Normal = ((tInt8 U, tInt8 V)[,])Canvas.Normal.Clone(),
						PosBits = (tNat8[,])Canvas.PosBits.Clone(),
						Rgb = (tInt32[,])Canvas.Rgb.Clone(),
					};
				}
				
				Space(false);
				
				Check(
					SmoothedScene.SequenceEqual(State.Pixels) && State.Editor.Revision == Revision && State.History.Index == History
					&& CustomColors(State.Scene!.Linked[Id].Voxels).Smoothing,
					"Releasing Space in a scene must retain smoothing without changing linked assets or history."
				);
				
				State.Scene!.Data.Assets[0] = RawId;
				mVoxelSceneEditor.Reload(State);
				Draw();
				
				Check(
					!SmoothedScene.SequenceEqual(State.Pixels) && State.Editor.Canvas.Rgb.Cast<tInt32>().All(a => a == 0),
					"Scene items with smoothing disabled must keep their original voxel rendering."
				);
				
				State.Scene.Data.Assets[0] = Id;
				mVoxelSceneEditor.Reload(State);
				Draw();
				Check(SmoothedScene.SequenceEqual(State.Pixels), "Restoring the smoothing-enabled scene item changed its rendering.");
				
				foreach (var Lit in new[] { false, true })
				{
					var Data = new mVoxelEnvironment.tEnvironment { Assets = [Id], Instances = [new()] };
					
					if (Lit)
					{
						Data.Instances.Add(new() { AssetIndex = -1, Position = [9, 9, 9], Light = new() });
					}
					
					var ScenePath = Path.Combine(Folder, Id + "preview" + Lit + ".venv");
					mVoxelEnvironment.Save(ScenePath, Data);
					
					var SmoothImage = State.Thumbnails.GetFileForValidation(aContext.Renderer, ScenePath)
					.ReadPixelsForValidation().ToArray();
					
					Data.Assets[0] = RawId;
					var RawPath = Path.Combine(Folder, Id + "rawpreview" + Lit + ".venv");
					mVoxelEnvironment.Save(RawPath, Data);
					
					var RawImage = State.Thumbnails.GetFileForValidation(aContext.Renderer, RawPath)
					.ReadPixelsForValidation();
					
					Check(
						!State.Editor.ShowSmoothing && !SmoothImage.SequenceEqual(RawImage),
						$"Scene previews must show enabled smoothing without Space, including point lights: lit={Lit}, native={Native}."
					);
				}
				
				var GroupId = Id + "group";
				var GroupPath = Path.Combine(Folder, GroupId + "_Mixed.vgrp");
				
				mVoxelEnvironment.Save(
					GroupPath,
					new()
					{
						Assets = [Id, RawId],
						Instances = [new() { Position = [-6, 0, 0] }, new() { AssetIndex = 1, Position = [6, 0, 0] }],
					}
				);
				
				var NestedPath = Path.Combine(Folder, Id + "nested_Nested.vgrp");
				mVoxelEnvironment.Save(NestedPath, new() { Assets = [GroupId], Instances = [new()] });
				mVoxelEditorFiles.OpenPath(State, NestedPath);
				State.Scene!.NeedsFit = false;
				State.Scene.Zoom = 2;
				Draw();
				Draw();
				var GroupFrame = State.Pixels.ToArray();
				Revision = State.Editor.Revision;
				History = State.History.Index;
				
				Check(
					State.Scene.Error.Length == 0 && mVoxelSceneEditor.RenderInstances(State.Scene).Count == 2
					&& State.Editor.Canvas.Rgb.Cast<tInt32>().All(a => a == 0)
					&& !CustomColors(State.Scene.Linked[RawId].Voxels).Smoothing && !State.Editor.ShowSmoothing,
					"Opening a nested group must immediately smooth enabled leaves and retain disabled leaf settings."
				);

				State.Settings.Scene.Smoothing = false;
				Draw();
				Check(!GroupFrame.SequenceEqual(State.Pixels), "The group did not apply smoothing to its enabled leaves.");
				State.Settings.Scene.Smoothing = true;
				Draw();
				
				Space(true);
				Space(false);
				State.Events.Enqueue(new SDL.Event { Type = (tNat32)SDL.EventType.WindowFocusLost });
				Draw();
				
				Check(
					GroupFrame.SequenceEqual(State.Pixels) && State.HeldScaling == null && !State.Editor.ShowSmoothing
					&& State.Editor.Revision == Revision && State.History.Index == History,
					"Space and focus loss must leave group smoothing, scaling and history unchanged."
				);
			}
		}
		finally
		{
			Directory.Delete(Folder, true);
		}

		return Checks;
	}
}