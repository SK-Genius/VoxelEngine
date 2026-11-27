using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class FloorChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext, tText? aScreenshots = null)
	{
		var Checks = 0;
		var Folder = Path.Combine(Path.GetTempPath(), "VoxelFloors-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);

		try
		{
			var Column = mVoxelSprite.Create(128);
			var Cut = mVoxelSprite.Create(128);

			for (var Z = 0; Z < 63; Z++)
			{
				for (var Y = 0; Y < 9; Y++)
				{
					for (var X = 0; X < 9; X++)
					{
						if (Z % 27 < 9)
						{
							Column[X, Y, Z] = new()
							{
								Value = (tNat8)(
									Z < 9 ? 126
									: Z < 36 ? 255
									: 127
								),
							};
						}
						
						if (Z < 9)
						{
							Cut[X, Y, Z] = Column[X, Y, Z];
						}
					}
				}
			}

			CustomColors(Column).First = RGB(4, 2, 1);
			CustomColors(Column).Second = RGB(1, 3, 3);
			ShareCustomColors(Column, Cut);
			mVoxelSprite.Save(Path.Combine(Folder, "column_Saeule.vxx"), Column);
			mVoxelSprite.Save(Path.Combine(Folder, "cut_Referenz.vxx"), Cut);
			var Floor = mVoxelSprite.Create(32);
			
			for (var Y = 0; Y < 27; Y++)
			{
				for (var X = 0; X < 27; X++)
				{
					Floor[X, Y, 26] = RGB(3, 3, 3);
				}
			}
			
			mVoxelSprite.Save(Path.Combine(Folder, "floor_Boden.vxx"), Floor);
			var SceneFile = Path.Combine(Folder, "house.venv");
			
			mVoxelEnvironment.tEnvironment Data() =>
			new()
			{
				VoxelsPerMeter = 27,
				GridStep = 9,
				RoomHeight = 81,
				StoreyHeight = 90,
				FloorHeights = [0, 90],
				Assets = ["column", "floor", "cut"],
				Instances =
				[
					new() { Position = [0, 0, 54] },
					new() { Position = [27, 0, 54], Rotation = 1 },
					new() { Position = [54, 0, 90] },
					new() { AssetIndex = 1, Position = [0, 0, -27] },
				],
			};
			
			mVoxelEnvironment.Save(SceneFile, Data());
			
			Check(
				mVoxelEnvironment.Load(SceneFile).FloorHeights!.SequenceEqual(new[] { 0, 90 }),
				"Floor heights were lost on save/load."
			);
			
			tInt16[]? ExpectedShadow = null;

			foreach (var Backend in new[] { "serial", "tiled", "GPU" })
			{
				var Native = Backend == "GPU";
				
				using var State = new tWindowState
				{
					Editor = mVoxelEditor.Create(V2(720, 640), 1),
					UIRenderer = aContext.Renderer,
					ShowAssets = false,
				};
				
				State.Editor.RenderEnv.ParallelSoftware = Backend != "serial";
				State.File.AssetsDirectory = Folder;
				mVoxelDocuments.Add(State, mVoxelSprite.Create(1), SceneFile, new() { Data = Data() });
				
				if (Native)
				{
					ToggleRenderer(State);
					
					Check(
						State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer,
						"Floor checks require the native GPU renderer."
					);
				}
				
				void Draw(mUIInput.tSnapshot? aInput = null)
				{
					mVoxelEditorUI.Draw(State, aContext, aInput ?? mUIInput.tSnapshot.Empty);
					NativeCapture.Read(State);
				}
				
				void Invoke(tText aId)
				{
					aContext.QueueUIAutomationRequest(new(new(aId), mUIAutomationShared.tAction.Invoke, null));
					Draw();
					Draw();
				}

				void Key(SDL.Keycode aKey, SDL.Keymod aMod = SDL.Keymod.None)
				{
					var E = new SDL.Event { Type = (tNat32)SDL.EventType.KeyDown };
					E.Key.Key = aKey;
					E.Key.Mod = aMod;
					State.Events.Enqueue(E);
					
					Draw(
						mUIInput.tSnapshot.Empty with
						{
							KeysPressed = ImmutableHashSet.Create(aKey),
							KeysDown =
							(aMod & SDL.Keymod.Ctrl) != 0
							? ImmutableHashSet.Create(aKey, SDL.Keycode.LCtrl)
							: ImmutableHashSet.Create(aKey),
						}
					);
				}

				Draw();
				Draw();
				var Scene = State.Scene!;
				var Original = Scene.Linked["column"].Voxels.Cast<tColor>().Select(a => a.Value).ToArray();
				
				Check(
					Scene.ShowAll
					&& Scene.FloorNumberText == "0"
					&& aContext.State.ElementRectsPrev.ContainsKey(new("scene-floor-number"))
					&& aContext.State.ElementRectsPrev.ContainsKey(new("scene-base-height")),
					"Numeric floor controls are missing or the default hides existing scenes."
				);
				
				var FullShadow = State.Editor.Shadow.Deep.Cast<tInt16>().ToArray();
				var FullShadowSize = State.Editor.Shadow.Size;
				ExpectedShadow ??= FullShadow;
				
				Check(
					ExpectedShadow.SequenceEqual(FullShadow),
					"Software and GPU disagree on the complete shadow map."
				);
				
				tInt64 ShadowBuilds() =>
				(State.Editor.RenderEnv.Renderer as mGpuResidentRenderer.tRenderer)?.Statistics.ShadowBuilds
				?? State.Editor.RenderEnv.ShadowBuffer.Count;
				
				var Builds = ShadowBuilds();
				Invoke("scene-floor-cut");
				
				Check(
					!Scene.ShowAll && !State.History.CanUndo && State.Editor.Revision == 0,
					"Changing floor visibility created a document edit."
				);
				
				Check(
					FullShadowSize == State.Editor.Shadow.Size
					&& FullShadow.SequenceEqual(State.Editor.Shadow.Deep.Cast<tInt16>())
					&& ShadowBuilds() == Builds,
					"Hiding upper floors changed the shadow map or rebuilt its casters."
				);
				
				Check(
					mVoxelSceneEditor.VisibleAsset(Scene, Scene.Data.Instances[2]) == null,
					"An instance at the floor cutoff is still visible."
				);
				
				var Clipped = mVoxelSceneEditor.VisibleAsset(Scene, Scene.Data.Instances[0])!;
				
				Check(
					Clipped.Voxels.Cast<tColor>().Count(a => !a.IsEmpty()) == 9 * 9 * 9
					&& CustomColors(Clipped.Voxels).Same(CustomColors(Scene.Linked["column"].Voxels)),
					"Partial clipping lost the cutoff, materials or custom defaults."
				);
				
				Check(
					ReferenceEquals(Clipped, mVoxelSceneEditor.VisibleAsset(Scene, Scene.Data.Instances[0])),
					"A warm floor frame recreated its voxel cut."
				);
				
				Check(
					Original.SequenceEqual(Scene.Linked["column"].Voxels.Cast<tColor>().Select(a => a.Value)),
					"Floor clipping modified the source asset."
				);
				
				var Pixels = State.Pixels.ToArray();
				var Depths = State.Editor.Canvas.Deep.Cast<tInt16>().ToArray();
				var Colors = State.Editor.Canvas.Color.Cast<tColor>().Select(a => a.Value).ToArray();
				var Count = 0;

				for (var Y = 0; Y < State.Editor.Canvas.Size.Y; Y++)
				{
					for (var X = 0; X < State.Editor.Canvas.Size.X; X++)
					{
						if (State.Editor.Canvas.Color[X, Y].IsEmpty())
						{
							continue;
						}
						
						Check(
							(State.Editor.RenderEnv.To3D(State.Editor.Canvas, V2(X, Y)) + Scene.Center).Z < 81,
							"A clipped surface survived in the screen/picking buffers."
						);
						
						Count++;
					}
				}

				Check(Count > 20, "Floor fixture rendered no visible surfaces.");
				
				if (State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer Gpu)
				{
					var Upload = Gpu.Statistics.VoxelUploadBytes;
					Draw();
					Check(Gpu.Statistics.VoxelUploadBytes == Upload, "Warm floor frames keep uploading voxel sources.");
				}
				
				Scene.Data = new()
				{
					VoxelsPerMeter = 27,
					GridStep = 9,
					RoomHeight = 81,
					StoreyHeight = 90,
					FloorHeights = [0, 90],
					Assets = ["column", "floor", "cut"],
					Instances =
					[
						new() { AssetIndex = 2, Position = [0, 0, 54] },
						new()
						{
							AssetIndex = 2,
							Position = [27, 0, 54],
							Rotation = 1,
						},
						new() { AssetIndex = 1, Position = [0, 0, -27] },
					],
				};
				
				Scene.ShowAll = true;
				Draw();
				
				Check(
					Colors.SequenceEqual(State.Editor.Canvas.Color.Cast<tColor>().Select(a => a.Value))
					&& Depths.SequenceEqual(State.Editor.Canvas.Deep.Cast<tInt16>()),
					"Clipped display/picking differs from physically removed visible geometry."
				);
				
				Check(
					!Pixels.SequenceEqual(State.Pixels),
					"Hidden upper floors have no effect on the rendered shadows."
				);
				
				Scene.Data = Data();
				Scene.ShowAll = false;
				Draw();
				Builds = ShadowBuilds();

				foreach (var Mode in new[] { tShadowMode.Hard, tShadowMode.Soft })
				{
					Scene.ShadowMode = Mode;
					Draw();
					
					Check(
						FullShadow.SequenceEqual(State.Editor.Shadow.Deep.Cast<tInt16>()) && ShadowBuilds() == Builds,
						"A floor cut changed hard/soft shadow sources."
					);
				}

				Scene.ShadowMode = tShadowMode.Off;
				Draw();
				Check(State.Editor.Shadow.Size == V2(), "Disabling shadows retained the full-scene map.");
				Scene.ShadowMode = tShadowMode.Soft;
				Draw();
				
				Check(
					FullShadow.SequenceEqual(State.Editor.Shadow.Deep.Cast<tInt16>()) && ShadowBuilds() == Builds,
					"Reenabling shadows lost the complete scene or cache."
				);
				
				for (var H = -18; H <= 18; H += 9)
				{
					mVoxelSceneEditor.SetBaseHeight(State, H);
					mVoxelSceneEditor.VisibleAsset(Scene, Scene.Data.Instances[0]);
				}
				
				Check(
					Scene.Linked["column"].HeightCuts.Count <= 2,
					"Typing arbitrary heights grows the cut cache without a bound."
				);

				foreach (var Height in new[] { -180, -90, 0, 90, 180, 270 })
				{
					mVoxelSceneEditor.SetBaseHeight(State, Height);
					Draw();
					
					Check(
						FullShadowSize == State.Editor.Shadow.Size
						&& FullShadow.SequenceEqual(State.Editor.Shadow.Deep.Cast<tInt16>())
						&& ShadowBuilds() == Builds,
						"Navigating outside existing storeys changed the shadow map."
					);
				}

				mVoxelSceneEditor.SetBaseHeight(State, 0);
				Invoke("scene-floor-up");
				
				Check(
					Scene.BaseHeight == 90 && Scene.Z == "90" && Scene.FloorNumberText == "1",
					"Floor-up ignored storey spacing or numeric labels."
				);
				
				Invoke("scene-floor-up");
				
				Check(
					Scene.BaseHeight == 180 && Scene.FloorNumberText == "2",
					"Navigation stopped above the last saved storey."
				);
				
				Invoke("scene-floor-down");
				Key(SDL.Keycode.Pagedown, SDL.Keymod.LCtrl);
				Check(Scene.BaseHeight == 0, "Ctrl+PageDown did not select the lower floor.");
				Key(SDL.Keycode.Pagedown, SDL.Keymod.LCtrl);
				
				Check(
					Scene.BaseHeight == -90 && Scene.FloorNumberText == "-1",
					"Negative floor navigation stopped at zero."
				);
				
				Key(SDL.Keycode.Pagedown, SDL.Keymod.LCtrl);
				
				Check(
					Scene.BaseHeight == -180 && Scene.FloorNumberText == "-2",
					"Basement navigation stopped at the first negative floor."
				);
				
				aContext.QueueUIAutomationRequest(
					new(new("scene-floor-number"), mUIAutomationShared.tAction.SetValue, "3")
				);
				
				Draw();
				Key(SDL.Keycode.Pageup, SDL.Keymod.LCtrl);
				Key(SDL.Keycode.Right, SDL.Keymod.LCtrl);
				
				Check(
					Scene.BaseHeight == -180 && Scene.Data.Instances.Count == 4,
					"Floor text entry invoked a global navigation/edit command."
				);
				
				Key(SDL.Keycode.Return);
				
				Check(
					Scene.BaseHeight == 270 && Scene.Z == "270",
					"Typing a floor number above the saved floors failed."
				);
				
				aContext.QueueUIAutomationRequest(
					new(new("scene-floor-number"), mUIAutomationShared.tAction.SetValue, "-5")
				);
				
				Draw();
				Key(SDL.Keycode.Escape);
				
				Check(
					Scene.BaseHeight == 270 && Scene.FloorNumberText == "3",
					"Escape did not cancel an unconfirmed floor number."
				);
				
				aContext.QueueUIAutomationRequest(
					new(new("scene-floor-number"), mUIAutomationShared.tAction.SetValue, "-1")
				);
				
				Draw();
				Key(SDL.Keycode.Return);
				
				Check(
					Scene.BaseHeight == -90 && Scene.FloorNumberText == "-1",
					"Typing a negative floor number failed."
				);
				
				if (Native && aScreenshots != null)
				{
					Capture("etage-minus1");
				}
				
				mVoxelAssetDock.Choose(State, "column");
				Check(Scene.Z == "-90", "Choosing an asset lost the basement placement plane.");
				Scene.PlaceMode = false;
				Scene.Data.FloorHeights = [-90, 0, 90];
				mVoxelSceneEditor.SetFloorNumber(State, 0);
				Check(Scene.BaseHeight == 0 && Scene.FloorNumberText == "0", "Saved basements renumbered floor zero.");
				Scene.Data.FloorHeights = [0, 90, 198];
				mVoxelSceneEditor.SetFloorNumber(State, 3);
				Check(Scene.BaseHeight == 306, "Upper navigation lost nonuniform saved storey spacing.");
				mVoxelSceneEditor.SetFloorNumber(State, -1);
				Check(Scene.BaseHeight == -90, "Lower navigation used the wrong edge interval.");
				Scene.Data.FloorHeights = null;
				mVoxelSceneEditor.SetFloorNumber(State, -2);
				
				Check(
					Scene.BaseHeight == -180 && Scene.FloorNumberText == "-2",
					"Unannotated scenes cannot navigate negative floors."
				);
				
				Scene.Data.FloorHeights = [0, 90];
				
				aContext.QueueUIAutomationRequest(
					new(new("scene-base-height"), mUIAutomationShared.tAction.SetValue, "9")
				);
				
				Draw();
				Key(SDL.Keycode.Return);
				
				Check(
					Scene.BaseHeight == 9 && !State.History.CanUndo,
					"Entering a custom base height failed or changed geometry history."
				);
				
				Key(SDL.Keycode.Pageup, SDL.Keymod.LCtrl);
				Check(Scene.BaseHeight == 90, "Ctrl+PageUp did not select the next floor from a custom height.");
				mVoxelAssetDock.Choose(State, "column");
				Check(Scene.Z == "90", "Choosing an asset reset placement to the ground floor.");
				var Tab = State.ActiveDocument;
				mVoxelDocuments.Add(State, mVoxelSprite.Create(16), null);
				mVoxelDocuments.Activate(State, Tab);
				Draw();
				Check(State.Scene!.BaseHeight == 90 && !State.Scene.ShowAll, "Switching tabs lost the floor view.");
				mVoxelSceneEditor.Select(State, 0);
				mVoxelSceneEditor.Duplicate(State);
				mVoxelHistory.Step(State);
				Check(State.Scene.Data.FloorHeights!.SequenceEqual(new[] { 0, 90 }), "Undo lost storey metadata.");

				if (Native && aScreenshots != null)
				{
					var Assets = EditorTestCommands.AssetDirectory("Wohnhaus.venv");
					
					State.File.AssetsDirectory = Assets;
					State.Dock.LastScan = -1000;
					
					mVoxelDocuments.Add(
						State,
						mVoxelSprite.Create(1),
						Path.Combine(Assets, "Wohnhaus.venv"),
						new() { Data = mVoxelEnvironment.Load(Path.Combine(Assets, "Wohnhaus.venv")) }
					);
					
					Draw();
					Capture("wohnhaus-alles");
					State.Editor.RenderEnv.Angle = 0;
					State.Editor.RenderEnv._Update();
					mVoxelSceneEditor.ToggleFloorCut(State);
					State.Scene!.NeedsFit = true;
					Draw();
					Capture("wohnhaus-eg");
					mVoxelSceneEditor.StepFloor(State, 1);
					State.Scene.NeedsFit = true;
					Draw();
					Capture("wohnhaus-og");
					
					Check(
						State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer
						&& State.RendererError.Length == 0,
						"The complete house fell back to software rendering."
					);
				}

				void Capture(tText aName)
				{
					Directory.CreateDirectory(aScreenshots!);
					SDL.GetCurrentRenderOutputSize(aContext.Renderer, out var W, out var H);
					
					var Target = SDL.CreateTexture(
						aContext.Renderer,
						SDL.PixelFormat.ARGB8888,
						SDL.TextureAccess.Target,
						W,
						H
					);

					try
					{
						SDL.SetRenderTarget(aContext.Renderer, Target);
						SDL.SetRenderScale(aContext.Renderer, aContext.Scale, aContext.Scale);
						Draw();
						var Surface = SDL.RenderReadPixels(aContext.Renderer, null);
						
						try
						{
							if (
								Surface == IntPtr.Zero
								|| !SDL.SaveBMP(Surface, Path.Combine(aScreenshots!, aName + ".bmp"))
							)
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
		finally
		{
			Directory.Delete(Folder, true);
		}

		return Checks;
		
		void Check(tBool aCondition, tText aMessage)
		{
			if (!aCondition)
			{
				throw new Exception(aMessage);
			}
			
			Checks++;
		}
	}
}