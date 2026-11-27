using System;
using System.IO;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class MaterialChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext, tText? aScreenshots = null)
	{
		var Checks = 0;
		var Folder = Path.Combine(Path.GetTempPath(), "VoxelMaterials-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);

		try
		{
			foreach (var Native in new[] { false, true })
			{
				var Voxels = mVoxelSprite.Create(4);
				Voxels[0, 1, 1] = new() { Value = 126 };
				Voxels[2, 1, 1] = new() { Value = 255 };
				
				using var State = new tWindowState
				{
					ShowView = true,
					ShowLighting = true,
					ShowDebug = true,
					ShowObjects = true,
					ShowColorDefaults = true,
					Editor = mVoxelEditor.Create(V2(720, 640), 1),
					UIRenderer = aContext.Renderer,
				};
				
				State.File.AssetsDirectory = Folder;
				mVoxelDocuments.Add(State, Voxels, null);
				State.Editor.MousePos = V2(-1);
				
				if (Native)
				{
					ToggleRenderer(State);
					
					Check(
						State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer,
						"GPU material controls unavailable."
					);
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

				void PlaceVoxel()
				{
					var P = CanvasInput.At(aContext, State, State.Editor.Canvas.Size / 2);
					SDL.RenderCoordinatesToWindow(aContext.Renderer, P.X, P.Y, out var WX, out var WY);
					State.ControlDown = true;

					foreach (var Type in new[] { SDL.EventType.MouseButtonDown, SDL.EventType.MouseButtonUp })
					{
						var Event = new SDL.Event { Type = (tNat32)Type };
						Event.Button.Button = 1;
						Event.Button.X = WX;
						Event.Button.Y = WY;
						State.Events.Enqueue(Event);
					}

					Draw();
					State.Editor.MousePos = V2(-1);
					Draw();
				}

				Draw();
				
				Check(
					aContext.State.ElementRectsPrev.ContainsKey(new("custom-1-0-4"))
					&& aContext.State.ElementRectsPrev.ContainsKey(new("custom-2-0-4")),
					"Used custom slots have no default color controls."
				);
				
				Click("color-custom-1");
				Check(State.Editor.SelectedColor.Value == 126, "Custom 1 cannot be selected as a voxel color.");
				Click("color-transparent");
				
				Check(
					State.Editor.SelectedColor.Value == 254,
					"The transparency bit did not preserve the custom color index."
				);
				
				Click("color-custom-2");
				Check(State.Editor.SelectedColor.Value == 255, "Custom 2 cannot be combined with transparency.");
				Click("color-transparent");
				
				Check(
					State.Editor.SelectedColor.Value == 127,
					"Disabling transparency changed the selected custom color."
				);
				
				var Bytes = Voxels.Cast<tColor>().Select(a => a.Value).ToArray();
				var Before = State.Pixels.ToArray();
				Click("custom-1-1-0");
				
				Check(
					CustomColors(State.Editor.TargetBlock).First == RGB(4, 0, 4)
					&& State.Editor.Revision != 0
					&& State.History.CanUndo,
					"Editing a custom default was not tracked as a document edit."
				);
				
				Check(
					Bytes.SequenceEqual(State.Editor.TargetBlock.Cast<tColor>().Select(a => a.Value))
					&& !Before.SequenceEqual(State.Pixels),
					"A custom edit rewrote voxels or did not recolor the rendered model."
				);
				
				mVoxelHistory.Step(State);
				Draw();
				Check(CustomColors(State.Editor.TargetBlock).First == RGB(4, 4, 4), "Undo lost custom defaults.");
				mVoxelHistory.Step(State, true);
				Draw();
				Check(CustomColors(State.Editor.TargetBlock).First == RGB(4, 0, 4), "Redo lost custom defaults.");
				CustomColors(State.Editor.TargetBlock).Second = RGB(0, 4, 0);

				if (Native && aScreenshots != null)
				{
					State.Editor.RenderEnv._SetScale(9)._Update();
					Draw();
					Capture("custom-colors-paint", Draw);
					State.SidebarScroll = Math.Min(450, State.SidebarScrollMax);
					Draw();
					Capture("custom-colors-defaults", Draw);
					State.SidebarScroll = 0;
				}

				var File = Path.Combine(Folder, Native ? "gpu.vxx" : "cpu.vxx");
				mVoxelSprite.Save(File, State.Editor.TargetBlock);
				var Saved = System.IO.File.ReadAllBytes(File);
				var Loaded = mVoxelSprite.Load(File);
				
				Check(
					Saved.Length >= 9 && Saved[0] == 4 && Saved[2] == 4 && Saved[4] == 4
					&& Saved[^2] == RGB(4, 0, 4).Value
					&& Saved[^1] == RGB(0, 4, 0).Value
					&& CustomColors(Loaded).Same(CustomColors(State.Editor.TargetBlock)),
					"The two custom defaults were not persisted as exactly two trailing bytes."
				);
				
				Check(
					Bytes.SequenceEqual(Loaded.Cast<tColor>().Select(a => a.Value)),
					"Saving changed custom voxel indices or transparency flags."
				);
				
				using var CpuPreview = new mVoxelThumbnails.tCache();
				using var GpuPreview = new mVoxelThumbnails.tCache();
				GpuPreview.UseGpu(true);
				
				Check(
					CpuPreview
					.GetFileForValidation(aContext.Renderer, File)
					.ReadPixelsForValidation()
					.SequenceEqual(
						GpuPreview.GetFileForValidation(aContext.Renderer, File).ReadPixelsForValidation()
					),
					"File previews lost custom colors or disagree on transparency."
				);
				
				var FirstTab = State.ActiveDocument;
				mVoxelDocuments.Add(State, mVoxelSprite.Create(4), null);
				Draw();
				
				Check(
					!aContext.State.ElementRectsPrev.ContainsKey(new("custom-1-0-4")),
					"Unused custom slots should not show editable defaults."
				);
				
				Click("color-custom-1");
				
				Check(
					aContext.State.ElementRectsPrev.ContainsKey(new("custom-1-0-4")),
					"Selecting an unused custom slot must expose its default before painting."
				);

				foreach (var Slot in new[] { 1, 2 })
				{
					Click($"color-custom-{Slot}");
					Click(Slot == 1 ? "color-1-0" : "color-2-4");
					var Value = (tNat8)(125 + Slot);
					
					Check(
						State.Editor.SelectedColor.Value == Value
						&& State.Editor.TargetBlock.Cast<tColor>().All(a => a.IsEmpty()),
						"Editing the RGB default switched away from the selected custom index or changed voxel geometry."
					);
					
					Check(
						(
							Slot == 1
							? CustomColors(State.Editor.TargetBlock).First
							: CustomColors(State.Editor.TargetBlock).Second
						) == (Slot == 1 ? RGB(4, 0, 4) : RGB(0, 0, 4)),
						"The main RGB controls did not edit the selected custom default."
					);
					
					PlaceVoxel();
					
					Check(
						State.Editor.TargetBlock.Cast<tColor>().Any(a => a.Value == Value)
						&& State.Editor.TargetBlock.Cast<tColor>().All(a => a.IsEmpty() || a.Value == Value),
						"Selecting a custom slot and clicking the viewport did not create voxels with byte 126/127."
					);
					
					var PlacedFile = Path.Combine(Folder, $"placed-{Native}-{Value}.vxx");
					mVoxelSprite.Save(PlacedFile, State.Editor.TargetBlock);
					
					Check(
						mVoxelSprite.Load(PlacedFile).Cast<tColor>().Any(a => a.Value == Value),
						"Saving a newly placed custom voxel replaced its index with the RGB default."
					);
					
					mVoxelHistory.Step(State);
					Draw();
					
					Check(
						State.Editor.TargetBlock.Cast<tColor>().All(a => a.IsEmpty()),
						"Undo did not remove the newly placed custom voxels."
					);
				}

				mVoxelDocuments.Activate(State, FirstTab);
				Draw();
				
				Check(
					CustomColors(State.Editor.TargetBlock).First == RGB(4, 0, 4),
					"Switching tabs changed custom defaults."
				);
				
				Click("edit-mode-Paint");
				
				if (Native && aScreenshots != null)
				{
					Capture("paint-mode", Draw);
				}

				mVoxelSprite.Save(Path.Combine(Folder, "item_Materials[test].vxx"), State.Editor.TargetBlock);
				
				var Scene = new mVoxelSceneEditor.tSceneState
				{
					Data = new()
					{
						Assets = ["item"],
						Instances =
						[
							new() { AssetIndex = 0 },
							new()
							{
								AssetIndex = 0,
								Position = [9, 0, 0],
								CustomColor1 = RGB(0, 0, 4).Value,
								CustomColor2 = RGB(4, 0, 0).Value,
							},
						],
					},
				};
				
				mVoxelDocuments.Add(State, mVoxelSprite.Create(4), null, Scene);
				mVoxelSceneEditor.Select(State, 1);
				Draw();
				
				Check(
					aContext.State.ElementRectsPrev.ContainsKey(new("item-custom-1-0-4"))
					&& aContext.State.ElementRectsPrev.ContainsKey(new("item-custom-2-0-4")),
					"Selected scene items have no custom-color controls."
				);
				
				var FrameColors = State.Editor.Canvas.Color.Cast<tColor>().Select(a => a.Value).ToHashSet();
				
				Check(
					new[]
					{
						RGB(4, 0, 4).Value,
						RGB(0, 4, 0).WithTransparency(true).Value,
						RGB(0, 0, 4).Value,
						RGB(4, 0, 0).WithTransparency(true).Value,
					}.All(a => FrameColors.Contains(a)),
					"Instances sharing an asset did not render their own opaque/transparent custom palettes."
				);
				
				Click("item-custom-1-0-2");
				Click("item-custom-2-2-2");
				
				Check(
					Scene.Data.Instances[1].CustomColor1 == RGB(2, 0, 4).Value
					&& Scene.Data.Instances[1].CustomColor2 == RGB(4, 0, 2).Value
					&& Scene.Data.Instances[0].CustomColor1 == null
					&& CustomColors(Scene.Linked["item"].Voxels).First == RGB(4, 0, 4),
					"Editing an item custom color changed another instance or the asset defaults."
				);
				
				mVoxelHistory.Step(State);
				Draw();
				
				Check(
					Scene.Data.Instances[1].CustomColor2 == RGB(4, 0, 0).Value,
					"Undo did not restore the item palette."
				);
				
				mVoxelHistory.Step(State, true);
				Draw();
				
				Check(
					Scene.Data.Instances[1].CustomColor2 == RGB(4, 0, 2).Value,
					"Redo did not restore the item palette."
				);
				
				Click("item-custom-1-reset");
				
				Check(
					Scene.Data.Instances[1].CustomColor1 == null
					&& mVoxelEnvironment.Colors(Scene.Data.Instances[1], Scene.Linked["item"].Voxels).First
					== RGB(4, 0, 4),
					"Resetting an item color did not restore inheritance."
				);
				
				mVoxelHistory.Step(State);
				Draw();
				Click("scene-apply");
				
				Check(
					Scene.Data.Instances[1].CustomColor1 == RGB(2, 0, 4).Value
					&& Scene.Data.Instances[1].CustomColor2 == RGB(4, 0, 2).Value,
					"Applying a transform discarded the item colors."
				);
				
				Click("scene-duplicate");
				
				Check(
					Scene.Data.Instances.Count == 3
					&& Scene.Data.Instances[2].CustomColor1 == Scene.Data.Instances[1].CustomColor1
					&& Scene.Data.Instances[2].CustomColor2 == Scene.Data.Instances[1].CustomColor2,
					"Duplicating an item discarded its colors."
				);
				
				mVoxelHistory.Step(State);
				Draw();
				var SceneFile = Path.Combine(Folder, Native ? "gpu.venv" : "cpu.venv");
				mVoxelEnvironment.Save(SceneFile, Scene.Data);
				var SavedScene = mVoxelEnvironment.Load(SceneFile);
				
				Check(
					SavedScene.Instances[0].CustomColor1 == null
					&& SavedScene.Instances[1].CustomColor1 == RGB(2, 0, 4).Value
					&& SavedScene.Instances[1].CustomColor2 == RGB(4, 0, 2).Value,
					"Scene round-trip lost per-item palettes or inherited defaults."
				);
				
				Check(
					CpuPreview
					.GetFileForValidation(aContext.Renderer, SceneFile)
					.ReadPixelsForValidation()
					.SequenceEqual(
						GpuPreview.GetFileForValidation(aContext.Renderer, SceneFile).ReadPixelsForValidation()
					),
					"Scene thumbnails disagree on per-item custom colors."
				);
				
				Check(
					Bytes.SequenceEqual(Scene.Linked["item"].Voxels.Cast<tColor>().Select(a => a.Value)),
					"Per-item color changes rewrote asset voxels."
				);
				
				if (Native && aScreenshots != null)
				{
					State.SidebarScroll = Math.Min(350, State.SidebarScrollMax);
					Draw();
					Capture("item-custom-colors", Draw);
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
			
			Checks += 1;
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