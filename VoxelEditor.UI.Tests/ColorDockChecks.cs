using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mV3;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class ColorDockChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext, tText? aScreenshots)
	{
		var Checks = 0;
		var Color = V3(17, 140, 240);
		var Changes = 0;
		mUICommands.tDrawGroup? Tree = null;

		void Picker(tInt32 aMaximum = 255)
		{
			mUI.CreatePanel(
				mUIInput.tSnapshot.Empty,
				aContext,
				new(24, 30, 37),
				aRoot =>
				{
					aRoot.AddListV(
						a => a with { MinSpacing = 4 },
						aP =>
						mVoxelColorPicker.Draw(
							aP,
							"picker",
							Color,
							a =>
							{
								Color = a;
								Changes++;
							},
							aMaximum
						)
					);
					
					Tree = aRoot.RequireOpenPanel().Draw;
				}
			);
		}

		foreach (var Maximum in new[] { 255, 252 })
		{
			Color = Maximum == 255 ? V3(17, 140, 240) : V3(126, 63, 189);
			Picker(Maximum);
			var Boxes = Groups(Tree!).Where(a => a.Group.Id is { } Id && Id.Value.StartsWith("picker-")).ToArray();
			
			Check(
				Boxes.Length == 15
				&& Boxes.Select(a => a.Y).Distinct().Count() == 3
				&& Boxes.GroupBy(a => a.Y).All(a => a.Count() == 5),
				"The color selector must have exactly three rows of five boxes."
			);
			
			Check(
				Boxes.All(a => a.Group.Items.OfType<mUICommands.tDrawText>().All(t => t.Text.Length == 0)),
				"Color selector boxes must not contain labels."
			);
			
			Check(
				Boxes.Count(a => a.Group.Items.OfType<mUICommands.tDrawStrokeRect>().Count() == 2) == 3,
				"Each RGB row must highlight exactly one selected box."
			);

			foreach (var Box in Boxes)
			{
				var Parts = Box.Group.Id!.Value.Value.Split('-');
				var Channel = tInt32.Parse(Parts[1]);
				var Level = tInt32.Parse(Parts[2]);
				var Values = Maximum == 255 ? new[] { 0, 64, 128, 191, 255 } : new[] { 0, 63, 126, 189, 252 };
				var Expected = new[] { Color.X, Color.Y, Color.Z };
				Expected[Channel] = Values[Level];
				var Fill = Box.Group.Items.OfType<mUICommands.tFillRect>().First().Color;
				
				Check(
					Fill.R == Expected[0] && Fill.G == Expected[1] && Fill.B == Expected[2],
					"A swatch does not preview the resulting color including the other two channels."
				);
			}
		}

		Color = V3(17, 140, 240);
		aContext.QueueUIAutomationRequest(new(new("picker-1-4"), mUIAutomationShared.tAction.Invoke, null));
		Picker();
		
		Check(
			Color == V3(17, 255, 240) && Changes == 1,
			"A color click must change only its row and invoke the change once."
		);
		
		var Folder = Path.Combine(Path.GetTempPath(), "VoxelColorDock-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);

		try
		{
			foreach (var Native in new[] { false, true })
			{
				var Voxels = mVoxelSprite.Create(4);
				Voxels[0, 1, 1] = new() { Value = 126 };
				Voxels[2, 1, 1] = new() { Value = 127 };
				CustomColors(Voxels).First = RGB(1, 2, 3);
				CustomColors(Voxels).Second = RGB(4, 2, 1);
				
				using var State = new tWindowState
				{
					Editor = mVoxelEditor.Create(V2(720, 640), 1),
					UIRenderer = aContext.Renderer,
					ShowAssets = false,
					ShowDebug = true,
					ShowView = true,
					ShowColorDefaults = true,
				};
				
				State.File.AssetsDirectory = Folder;
				mVoxelDocuments.Add(State, Voxels, null);
				State.Editor.MousePos = V2(-1);
				
				if (Native)
				{
					ToggleRenderer(State);
					
					Check(
						State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer,
						"Color dock checks require native GPU rendering."
					);
				}
				
				void Draw()
				{
					mVoxelEditorUI.Draw(State, aContext, mUIInput.tSnapshot.Empty);
					NativeCapture.Read(State);
				}
				
				void Invoke(tText aId)
				{
					aContext.QueueUIAutomationRequest(new(new(aId), mUIAutomationShared.tAction.Invoke, null));
					Draw();
					Draw();
				}
				
				void HasPicker(tText aId)
				{
					Check(
						Enumerable
						.Range(0, 3)
						.All(
							c =>
							Enumerable
							.Range(0, 5)
							.All(v => aContext.State.ElementRectsPrev.ContainsKey(new($"{aId}-{c}-{v}")))
						),
						"Missing shared color selector: " + aId
					);
				}

				void Wheel(tReal32 aY, tReal32 aX, tReal32 aAtY)
				{
					var E = new SDL.Event { Type = (tNat32)SDL.EventType.MouseWheel };
					SDL.RenderCoordinatesToWindow(aContext.Renderer, aX, aAtY, out E.Wheel.MouseX, out E.Wheel.MouseY);
					E.Wheel.Y = aY;
					State.Events.Enqueue(E);
					Draw();
					Draw();
				}

				Draw();
				HasPicker("color");
				HasPicker("custom-1");
				HasPicker("custom-2");
				
				Check(
					!aContext.State.ElementRectsPrev.Keys.Any(a => a.Value.StartsWith("palette-")),
					"The previous palette must be replaced by the shared RGB selector."
				);
				
				State.Editor.SelectedColor = RGB(1, 2, 3).WithTransparency(true);
				var Revision = State.Editor.Revision;
				Invoke("color-0-4");
				
				Check(
					State.Editor.SelectedColor == RGB(4, 2, 3).WithTransparency(true)
					&& State.Editor.Revision == Revision,
					"Choosing a voxel color changed geometry/history, lost transparency or reset other channels."
				);
				
				Invoke("color-custom-1");
				Invoke("color-1-4");
				
				Check(
					(State.Editor.SelectedColor.Value & 127) == 126
					&& CustomColors(State.Editor.TargetBlock).First == RGB(1, 4, 3)
					&& State.History.CanUndo,
					"The shared selector did not edit the selected custom default."
				);
				
				mVoxelHistory.Step(State);
				Draw();
				
				Check(
					CustomColors(State.Editor.TargetBlock).First == RGB(1, 2, 3),
					"Undo lost the custom color selected by the shared widget."
				);
				
				if (Native)
				{
					Capture("color-picker-model");
				}
				
				mVoxelSprite.Save(Path.Combine(Folder, "fixture_Farben.vxx"), State.Editor.TargetBlock);
				
				var Scene = new mVoxelSceneEditor.tSceneState
				{
					Data = new()
					{
						Assets = ["fixture"],
						Instances =
						[
							new() { AssetIndex = 0 },
							new()
							{
								AssetIndex = -1,
								Position = [9, 0, 4],
								Light = new() { Color = [17, 140, 240], Shadows = mPointLighting.tShadowMode.None },
							},
						],
					},
				};
				
				mVoxelDocuments.Add(State, mVoxelSprite.Create(1), null, Scene);
				mVoxelSceneEditor.Select(State, 0);
				Draw();
				Draw();
				HasPicker("item-custom-1");
				HasPicker("item-custom-2");
				var Panel = aContext.State.ElementRectsPrev[new("selected-object")];
				SDL.GetCurrentRenderOutputSize(aContext.Renderer, out _, out var OutputHeight);
				
				Check(
					Panel.Pos.X >= cSidebarWidth
					&& Math.Abs(Panel.Pos.Y + Panel.Size.Y - (OutputHeight / aContext.Scale - mVoxelChrome.StatusHeight - mVoxelTools.Height(State) - 12)) < .01f
					&& Panel.Pos.Y > 0,
					$"Selected-object controls must be pinned to the right dock: position={Panel.Pos}, size={Panel.Size}, height={OutputHeight / aContext.Scale}."
				);
				
				var FieldY = aContext.State.ElementRectsPrev[new("scene-x")].Pos.Y;
				var History = State.History.Index;
				Wheel(-1, 10, 100);
				
				Check(
					State.SidebarScroll > 0
					&& State.InspectorScroll == 0
					&& aContext.State.ElementRectsPrev[new("scene-x")].Pos.Y == FieldY,
					"Scrolling general settings must not move the pinned object inspector."
				);
				
				var GeneralY = aContext.State.ElementRectsPrev[new("scene-grid-" + Scene.Metrics.Meter)].Pos.Y;
				Wheel(-1, Panel.Pos.X + 10, Panel.Pos.Y + 20);
				
				Check(
					State.InspectorScroll > 0
					&& aContext.State.ElementRectsPrev[new("scene-x")].Pos.Y < FieldY
					&& aContext.State.ElementRectsPrev[new("scene-grid-" + Scene.Metrics.Meter)].Pos.Y == GeneralY
					&& State.History.Index == History,
					"The object inspector must scroll independently without editing the document."
				);
				
				Invoke("item-custom-1-2-0");
				
				Check(
					Scene.Data.Instances[0].CustomColor1 == RGB(1, 2, 0).Value,
					"The object inspector did not use the shared instance-color selector."
				);
				
				if (Native)
				{
					State.SidebarScroll = 0;
					State.InspectorScroll = Math.Min(180, State.InspectorScrollMax);
					Draw();
					Capture("color-dock-object");
				}
				
				mVoxelSceneEditor.Select(State, 1);
				Draw();
				Draw();
				HasPicker("light-color");
				
				Check(
					State.InspectorScroll == 0
					&& !aContext.State.ElementRectsPrev.ContainsKey(new("light-red"))
					&& !aContext.State.ElementRectsPrev.ContainsKey(new("scene-rotate")),
					"A light must use the shared picker and show controls appropriate to its context."
				);
				
				var BeforeLight = (tInt32[])Scene.Data.Instances[1].Light!.Color.Clone();
				Revision = State.Editor.Revision;
				Draw();
				
				Check(
					Scene.Data.Instances[1].Light!.Color.SequenceEqual(BeforeLight)
					&& State.Editor.Revision == Revision,
					"Drawing a light color picker must preserve colors between its five selectable levels."
				);
				
				Invoke("light-color-0-3");
				
				Check(
					Scene.Data.Instances[1].Light!.Color.SequenceEqual(new[] { 191, 140, 240 }),
					"Light-color selection reset the other two RGB channels."
				);
				
				Revision = State.Editor.Revision;
				Invoke("debug-Lightmap");
				
				Check(
					State.Editor.DebugRenderMode == tDebugRenderMode.Lightmap
					&& State.Editor.RenderEnv.PointLighting!.ShowMap
					&& State.Editor.Revision == Revision,
					"Lightmap must be a regular view without changing document history."
				);
				
				if (Native)
				{
					State.SidebarScroll = 0;
					Draw();
					Capture("color-dock-lightmap");
				}
				
				Invoke("debug-Normal");
				
				Check(
					State.Editor.DebugRenderMode == tDebugRenderMode.Normal,
					"Normal view did not replace lightmap view."
				);
				
				Invoke("debug-None");
				
				Check(
					!State.Editor.RenderEnv.PointLighting!.ShowMap,
					"Returning to the image view left lightmap enabled."
				);
				
				var Key = new SDL.Event { Type = (tNat32)SDL.EventType.KeyDown };
				Key.Key.Key = SDL.Keycode.F8;
				State.Events.Enqueue(Key);
				Draw();
				
				Check(
					State.Editor.DebugRenderMode == tDebugRenderMode.Lightmap && State.Editor.Revision == Revision,
					"F8 must select lightmap without editing content."
				);
				
				Invoke("debug-None");
				
				if (Native)
				{
					Capture("color-dock-light");
				}
				
				mVoxelDocuments.Add(State, mVoxelSprite.Create(4), null);
				State.Editor.TargetBlock[1, 1, 1] = RGB(4, 1, 0);
				Draw();
				Invoke("debug-Lightmap");
				
				Check(
					State.Editor.Canvas.Color.Cast<tColor>().Any(a => !a.IsEmpty())
					&& State
					.Pixels.Where(a => a != -1)
					.All(a => ((a >> 16) & 255) == ((a >> 8) & 255) && ((a >> 8) & 255) == (a & 255)),
					"Lightmap view of a voxel model must display illumination without material color."
				);

				void Capture(tText aName)
				{
					if (aScreenshots == null)
					{
						return;
					}
					
					Directory.CreateDirectory(aScreenshots);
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
								|| !SDL.SaveBMP(Surface, Path.Combine(aScreenshots, aName + ".bmp"))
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
			foreach (var File in Directory.GetFiles(Folder))
			{
				System.IO.File.Delete(File);
			}
			
			Directory.Delete(Folder);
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

	private static IEnumerable<(mUICommands.tDrawGroup Group, tReal32 X, tReal32 Y)> Groups(
		mUICommands.tDrawGroup aGroup,
		tReal32 aX = 0,
		tReal32 aY = 0
	)
	{
		aX += aGroup.Pos.X;
		aY += aGroup.Pos.Y;
		yield return (aGroup, aX, aY);
		
		foreach (var Group in aGroup.Items.OfType<mUICommands.tDrawGroup>())
		{
			foreach (var Item in Groups(Group, aX, aY))
			{
				yield return Item;
			}
		}
	}
}