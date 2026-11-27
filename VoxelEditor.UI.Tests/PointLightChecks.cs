using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mV3;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class PointLightChecks
{
	private static void ShadowCacheChecks(Action<tBool, tText> aCheck)
	{
		var Scene = new mVoxelSceneEditor.tSceneState { Data = new() { Assets = ["block"], VoxelsPerMeter = 1 } };
		Scene.ViewEnvironment.Camera.M = mM3x3.M3x3(V3(1, 0, 0), V3(0, 1, 0), V3(0, 0, 1));
		var Voxels = new tColor[1, 1, 1];
		Voxels[0, 0, 0] = RGB(4, 4, 4);
		Scene.Linked.Add("block", new() { Asset = new("block", "Block", [], "", 1), Voxels = Voxels });
		var Near = new mVoxelEnvironment.tInstance { AssetIndex = -1, Position = [0, 0, 0], Light = new() { Brightness = 9 } };
		var Overlap = new mVoxelEnvironment.tInstance { AssetIndex = -1, Position = [8, 0, 0], Light = new() { Brightness = 9 } };
		var Edge = new mVoxelEnvironment.tInstance { AssetIndex = -1, Position = [62, 0, 0], Light = new() { Brightness = 20 } };
		var Offscreen = new mVoxelEnvironment.tInstance { AssetIndex = -1, Position = [200, 0, 0], Light = new() { Brightness = 4 } };
		var Caster = new mVoxelEnvironment.tInstance { Position = [1, 0, 0] };
		var Unlit = new mVoxelEnvironment.tInstance { Position = [125, 0, 0] };
		Scene.Data.Instances = [Near, Overlap, Edge, Offscreen, Caster, Unlit, new() { Position = [48, 0, 0] }, new() { Position = [201, 0, 0] }];

		var Cache = new mVoxelSceneEditor.tPointLightCache();
		var Frame = new mPointLighting.tFrame { Lights = [], Voxels = new() };

		void Apply()
		{
			Cache.Update(Scene, Scene.Data.Instances);
			Cache.Apply(Scene, Frame, V2(100));
		}

		Apply();
		aCheck(Frame.Lights.Select(L => L.Position.X).SequenceEqual(new[] { 0, 8, 62 }), "Lights must be culled by projected radius, including an offscreen emitter that reaches the viewport.");
		aCheck(Frame.Voxels.Count == 2 && Frame.Voxels.Contains(V3(48, 0, 0)), "An entirely offscreen shadow field was built, or an edge light lost a caster.");
		var Original = Frame.Voxels.Pack();
		Unlit.Position[0] += 1;
		Near.Light!.Color[0] = 123;
		Apply();
		aCheck(ReferenceEquals(Frame.Voxels.Pack(), Original) && Frame.Lights[0].Color.X == 123, "An unlit edit or a color change invalidated shadow voxels.");

		Scene.Data.Instances.Remove(Near);
		Apply();
		aCheck(ReferenceEquals(Frame.Voxels.Pack(), Original) && Frame.Voxels.Contains(V3(1, 0, 0)), "Removing one light lost a caster shared by another light or caused a redundant upload.");
		Caster.Position[0] = 21;
		Apply();
		aCheck(Frame.Voxels.Count == 1 && Frame.Voxels.Contains(V3(48, 0, 0)), "A caster that left a light's radius persisted in the voxel field.");
		Caster.Position[0] = 7;
		Apply();
		aCheck(Frame.Voxels.Contains(V3(7, 0, 0)), "A caster that entered a light's radius was not added.");

		Scene.Center = V3(200, 0, 0);
		Cache.Apply(Scene, Frame, V2(100));
		aCheck(Frame.Lights.Length == 1 && Frame.Voxels.Contains(V3(201, 0, 0)), "Panning did not make the newly visible light's shadows available.");
		var Revealed = Frame.Voxels.Pack();
		Scene.Center = V3();
		Cache.Apply(Scene, Frame, V2(100));
		aCheck(ReferenceEquals(Frame.Voxels.Pack(), Revealed), "Panning discarded previously built world-space shadow fields.");
	}

	internal static tInt32 Run(mUIContext.tUIContext aContext, tText? aScreenshots = null)
	{
		var Checks = 0;
		ShadowCacheChecks(Check);
		var Field = new mPointLighting.tVoxelField();
		Field.Add(V3(-3, 2, 1));
		Field.Add(V3(3, 0, 0));
		
		Check(
			Field.Contains(V3(-3, 2, 1)) && !Field.Contains(V3(-2, 2, 1)) && Field.Pack().Length > 0,
			"Sparse light voxels lost negative coordinates or occupied neighbours."
		);
		
		Check(
			Field.Blocked(Vector3.Zero, new(6, 0, 0), V3()) && !Field.Blocked(Vector3.Zero, new(0, 6, 0), V3()),
			"Voxel DDA must block a wall and preserve a clear ray."
		);
		
		Check(
			!Field.Blocked(new(3, 0, 0), new(6, 0, 0), V3(3, 0, 0)) && !Field.Blocked(Vector3.Zero, new(3, 0, 0), V3()),
			"The receiving voxel and emitter cell must not self-shadow."
		);
		
		var Pure = new mPointLighting.tFrame
		{
			Lights = [new(V3(0, 0, 10), V3(255, 0, 0), 2, 20, mPointLighting.tShadowMode.None)],
			Voxels = Field,
		};
		
		var Empty = CreateSprite(V2(1));
		var Camera = CreateEnv().Camera;
		var Near = Pure.Irradiance(Camera, Empty, V3(0, 0, 5), V3(0, 0, 127));
		var Far = Pure.Irradiance(Camera, Empty, V3(), V3(0, 0, 127));
		
		Check(
			Near.X > Far.X && Far.X > 0 && Near.Y == 0 && Near.Z == 0,
			"Distance attenuation or RGB lighting is incorrect."
		);
		
		Check(
			Pure.Irradiance(Camera, Empty, V3(0, 0, -10), V3(0, 0, 127)) == Vector3.Zero
			&& Pure.Irradiance(Camera, Empty, V3(), V3(0, 0, -127)) == Vector3.Zero,
			"The radius and back-face tests must reject light before tracing shadows."
		);
		
		Pure.Lights =
		[
			new(V3(0, 0, 10), V3(255, 0, 0), 1, 20, mPointLighting.tShadowMode.None),
			new(V3(0, 0, 10), V3(0, 0, 255), 1, 20, mPointLighting.tShadowMode.None),
		];
		
		var Mixed = Pure.Irradiance(Camera, Empty, V3(), V3(0, 0, 127));
		Check(Mixed.X > 0 && Mixed.X == Mixed.Z && Mixed.Y == 0, "Multiple lights must add their RGB irradiance.");
		var Hidden = new mPointLighting.tVoxelField();
		Hidden.Add(V3(0, 0, 5));
		Pure.Voxels = Hidden;
		Pure.Lights = [new(V3(0, 0, 10), V3(255), 1, 20, mPointLighting.tShadowMode.VoxelSpace)];
		
		Check(
			Pure.Irradiance(Camera, Empty, V3(), V3(0, 0, 127)) == Vector3.Zero,
			"Voxel-space shadows must include occluders absent from the screen buffer."
		);
		
		Pure.Lights[0] = Pure.Lights[0] with { Shadows = mPointLighting.tShadowMode.ScreenSpace };
		
		Check(
			Pure.Irradiance(Camera, Empty, V3(), V3(0, 0, 127)).X > 0,
			"Screenspace shadows must only use visible depth-buffer geometry."
		);
		
		Pure.Lights[0] = Pure.Lights[0] with { Brightness = 0 };
		
		Check(
			Pure.Irradiance(Camera, Empty, V3(), V3(0, 0, 127)) == Vector3.Zero,
			"Zero-brightness lights must be off."
		);
		
		var Folder = Path.Combine(Path.GetTempPath(), "VoxelPointLights-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);

		try
		{
			var Source = mVoxelSprite.Create(32);
			
			for (var X = 0; X < 27; X++)
			{
				for (var Y = 0; Y < 27; Y++)
				{
					Source[X, Y, 0] = RGB(4, 4, 4);
				}
			}
			
			for (var Z = 1; Z <= 10; Z++)
			{
				for (var Y = 4; Y <= 22; Y++)
				{
					Source[13, Y, Z] = RGB(4, 4, 4);
				}
			}
			
			mVoxelSprite.Save(Path.Combine(Folder, "fixture_Lichttest.vxx"), Source);
			var CpuMaps = new Dictionary<mPointLighting.tShadowMode, Vector3[]>();
			var SunMaps = new Dictionary<tShadowMode, Vector3[]>();

			foreach (var Native in new[] { false, true })
			{
				using var State = new tWindowState
				{
					Editor = mVoxelEditor.Create(V2(720, 640), 1),
					UIRenderer = aContext.Renderer,
					ShowAssets = false,
				};
				
				State.File.AssetsDirectory = Folder;
				
				var Scene = new mVoxelSceneEditor.tSceneState
				{
					NeedsFit = false,
					Center = V3(0, 0, 4),
					Zoom = 2,
					ShadowMode = tShadowMode.Off,
					Data = new()
					{
						VoxelsPerMeter = 27,
						GridStep = 9,
						Assets = ["fixture"],
						Instances =
						[
							new() { AssetIndex = 0, Position = [-13, -13, 0] },
							new()
							{
								AssetIndex = -1,
								Position = [8, 0, 7],
								Light = new()
								{
									Color = [255, 60, 15],
									Brightness = 1,
									Shadows = mPointLighting.tShadowMode.None,
								},
							},
						],
					},
				};
				
				mVoxelDocuments.Add(State, mVoxelSprite.Create(1), null, Scene);
				State.Editor.MousePos = V2(-1);
				State.Editor.RenderEnv._SetScale(1)._SetLightDirection(V3())._Update();
				
				if (Native)
				{
					ToggleRenderer(State);
					
					Check(
						State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer,
						"Point light checks require the resident GPU renderer."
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
				}
				
				void Set(tText aId, tText aValue)
				{
					aContext.QueueUIAutomationRequest(new(new(aId), mUIAutomationShared.tAction.SetValue, aValue));
					Draw();
				}

				void Button(tBool aDown, tV2 aPixel)
				{
					State.ControlDown = true;
					var P = CanvasInput.At(aContext, State, aPixel);
					SDL.RenderCoordinatesToWindow(aContext.Renderer, P.X, P.Y, out var X, out var Y);
					
					var E = new SDL.Event
					{
						Type = (tNat32)(aDown ? SDL.EventType.MouseButtonDown : SDL.EventType.MouseButtonUp),
					};
					
					E.Button.Button = 1;
					E.Button.X = X;
					E.Button.Y = Y;
					State.Events.Enqueue(E);
				}

				foreach (var Mode in Enum.GetValues<mPointLighting.tShadowMode>())
				{
					Scene.Data.Instances[1].Light!.Shadows = Mode;
					Draw();
					var Lighting = State.Editor.RenderEnv.PointLighting!;
					
					var Map = Native
					? ((mGpuResidentRenderer.tRenderer)State.Editor.RenderEnv.Renderer!).ReadLightMapForValidation()
					: (Vector3[])Lighting.Map.Clone();
					
					Check(
						Map.Length == State.Editor.Canvas.Size.X * State.Editor.Canvas.Size.Y
						&& Map.All(a => tReal32.IsFinite(a.X) && tReal32.IsFinite(a.Y) && tReal32.IsFinite(a.Z)),
						"The lightmap must cover the viewport with finite RGB values."
					);
					
					Check(
						Map.Count(a => a.X > a.Y + .01f) > 100,
						"The colored point light did not reach the world surfaces."
					);

					if (!Native)
					{
						CpuMaps[Mode] = Map;
					}
					else
					{
						var Reference = CpuMaps[Mode];
						var Mismatches = Map.Zip(Reference).Count(a => Vector3.Distance(a.First, a.Second) > .003f);
						
						Check(
							Mismatches == 0,
							$"CPU/GPU lightmaps disagree: mode={Mode}, pixels={Mismatches}, max={Map.Zip(Reference).Max(a => Vector3.Distance(a.First, a.Second))}."
						);
					}

					if (Mode == mPointLighting.tShadowMode.VoxelSpace)
					{
						Check(
							Lighting.Voxels.Contains(V3(0, 0, 5)),
							"The nearby voxel environment did not collect the wall."
						);
						
						Check(
							Lighting.Irradiance(
								State.Editor.RenderEnv.Camera,
								State.Editor.Canvas,
								V3(-6, 0, 0),
								V3(0, 0, 127)
							) == Vector3.Zero,
							"The wall did not cast a voxel-space shadow."
						);
					}

					if (aScreenshots != null)
					{
						Capture("point-light-" + Mode + (Native ? "-gpu" : "-cpu"));
					}
					
					var Offset = V3(500000, -500000, 500000);
					
					foreach (var Item in Scene.Data.Instances)
					{
						Item.Position =
						[
							Item.Position[0] + Offset.X,
							Item.Position[1] + Offset.Y,
							Item.Position[2] + Offset.Z,
						];
					}
					
					Scene.Center += Offset;
					Draw();
					
					var ShiftedMap = Native
					? ((mGpuResidentRenderer.tRenderer)State.Editor.RenderEnv.Renderer!).ReadLightMapForValidation()
					: State.Editor.RenderEnv.PointLighting!.Map;
					
					var Changed = 0;

					for (var X = 0; X < State.Editor.Canvas.Size.X; X++)
					{
						for (var Y = 0; Y < State.Editor.Canvas.Size.Y; Y++)
						{
							var I = Y * State.Editor.Canvas.Size.X + X;
							
							if (
								!State.Editor.Canvas.Color[X, Y].IsEmpty()
								&& Vector3.Distance(ShiftedMap[I], Map[I]) > .003f
							)
							{
								Changed++;
							}
						}
					}

					Check(
						Changed == 0,
						$"Point light rays lost precision after a large world translation: native={Native}, mode={Mode}, pixels={Changed}."
					);
					
					foreach (var Item in Scene.Data.Instances)
					{
						Item.Position =
						[
							Item.Position[0] - Offset.X,
							Item.Position[1] - Offset.Y,
							Item.Position[2] - Offset.Z,
						];
					}
					
					Scene.Center -= Offset;
					Draw();
				}

				Check(
					!CpuMaps[mPointLighting.tShadowMode.None]
					.SequenceEqual(CpuMaps[mPointLighting.tShadowMode.VoxelSpace]),
					"Voxel-space shadows did not change the lightmap."
				);
				
				Check(
					!CpuMaps[mPointLighting.tShadowMode.None]
					.SequenceEqual(CpuMaps[mPointLighting.tShadowMode.ScreenSpace]),
					"Screen-space shadows did not change the lightmap."
				);
				
				Scene.Data.Instances[1].Light!.Brightness = 0;
				State.Editor.RenderEnv._SetLightDirection(V3(5, -3, -9));

				foreach (var SunMode in Enum.GetValues<tShadowMode>())
				{
					Scene.ShadowMode = SunMode;
					Draw();
					
					var SunMap = Native
					? ((mGpuResidentRenderer.tRenderer)State.Editor.RenderEnv.Renderer!).ReadLightMapForValidation()
					: (Vector3[])State.Editor.RenderEnv.PointLighting!.Map.Clone();
					
					Check(
						SunMap.Any(a => a.X > .25f) && SunMap.All(a => a.X == a.Y && a.Y == a.Z),
						"Directional lighting must be rendered into the RGB lightmap."
					);

					if (!Native)
					{
						SunMaps[SunMode] = SunMap;
					}
					else
					{
						Check(
							SunMap.Zip(SunMaps[SunMode]).All(a => Vector3.Distance(a.First, a.Second) <= .003f),
							"CPU/GPU lightmaps disagree on existing directional shadows: " + SunMode
						);
					}
				}

				Check(
					!SunMaps[tShadowMode.Off].SequenceEqual(SunMaps[tShadowMode.Hard])
					&& !SunMaps[tShadowMode.Hard].SequenceEqual(SunMaps[tShadowMode.Soft]),
					"Existing hard and soft shadows must remain visible in the lightmap."
				);
				
				Scene.Data.Instances[1].Light!.Brightness = 1;
				State.Editor.RenderEnv._SetLightDirection(V3());
				Scene.ShadowMode = tShadowMode.Off;
				Scene.ShowAll = false;
				Scene.Data.RoomHeight = 5;
				Scene.Data.StoreyHeight = 9;
				Draw();
				
				Check(
					mVoxelSceneEditor.VisibleAsset(Scene, Scene.Data.Instances[1]) == null
					&& State.Editor.RenderEnv.PointLighting!.Voxels.Contains(V3(0, 0, 8)),
					"Floor cuts must hide the light voxel while retaining complete voxel-shadow geometry."
				);
				
				Scene.ShowAll = true;
				Scene.Data.RoomHeight = null;
				Scene.Data.StoreyHeight = null;
				mVoxelSceneEditor.Select(State, 1);
				Draw();
				var Steps = State.History.Index;
				Set("light-brightness", "2.5");
				Invoke("light-color-0-1");
				Invoke("light-color-1-2");
				Invoke("light-color-2-4");
				Invoke("scene-light-apply");
				
				Check(
					Scene.Data.Instances[1].Light!.Brightness == 2.5f
					&& Scene.Data.Instances[1].Light!.Color.SequenceEqual(new[] { 64, 128, 255 })
					&& State.Editor.RenderEnv.PointLighting!.Lights[0].Radius == 2.5f * Scene.Metrics.Meter
					&& State.History.Index == Steps + 4,
					"Editing light color/brightness did not update radius and record each swatch click."
				);
				
				var ValidRevision = State.Editor.Revision;
				Set("light-brightness", "NaN");
				Invoke("scene-light-apply");
				
				Check(
					State.Editor.Revision == ValidRevision
					&& Scene.Data.Instances[1].Light!.Brightness == 2.5f
					&& Scene.Error.Length > 0,
					$"Invalid light input must preserve the current light and document history: revision={State.Editor.Revision}/{ValidRevision}, brightness={Scene.Data.Instances[1].Light!.Brightness}, errorLength={Scene.Error.Length}."
				);
				
				Set("light-brightness", "2.5");
				Invoke("scene-light-apply");
				Invoke("edit-undo");
				Check(Scene.Data.Instances[1].Light!.Brightness == 1, "Undo lost the original light settings.");
				Invoke("edit-redo");
				
				Check(
					Scene.Data.Instances[1].Light!.Color[2] == 255 && Scene.Data.Instances[1].Light!.Brightness == 2.5f,
					"Redo lost light color or brightness."
				);
				
				if (aScreenshots != null)
				{
					Capture("point-light-controls" + (Native ? "-gpu" : "-cpu"));
				}
				
				mVoxelSceneEditor.Select(State, 1);
				var Revision = State.Editor.Revision;
				State.ShowDebug = true;
				Draw();
				Invoke("debug-Lightmap");
				
				Check(
					State.Editor.DebugRenderMode == tDebugRenderMode.Lightmap && State.Editor.Revision == Revision,
					"Lightmap inspection must not modify scene history."
				);
				
				Invoke("debug-None");
				Set("scene-x", "9");
				Set("scene-y", "3");
				Set("scene-z", "8");
				Invoke("scene-apply");
				
				Check(
					Scene.Data.Instances[1].Position.SequenceEqual(new[] { 9, 3, 8 }),
					"Light XYZ editing did not preserve exact positions."
				);
				
				mVoxelSceneEditor.Duplicate(State);
				
				Check(
					Scene.Data.Instances.Count == 3
					&& !ReferenceEquals(Scene.Data.Instances[1].Light, Scene.Data.Instances[2].Light),
					"Duplicated lights share mutable settings."
				);
				
				mVoxelHistory.Step(State);
				Draw();
				var PathName = Path.Combine(Folder, Native ? "light-gpu.venv" : "light-cpu.venv");
				mVoxelEnvironment.Save(PathName, Scene.Data);
				var Saved = mVoxelEnvironment.Load(PathName);
				
				Check(
					Saved.Instances[1].Light!.Same(Scene.Data.Instances[1].Light)
					&& Saved.Instances[1].Position.SequenceEqual(Scene.Data.Instances[1].Position),
					"Scene persistence lost point lights."
				);

				using (var Cache = new mVoxelThumbnails.tCache())
				{
					Cache.UseGpu(Native);
					var Preview = Cache.GetFileForValidation(aContext.Renderer, PathName);
					
					Check(
						!Preview.Empty
						&& Preview.Error == null
						&& Preview.Texture != IntPtr.Zero
						&& Preview.ReadPixelsForValidation().Any(a => ((a >> 16) & 255) != (a & 255)),
						"The scene preview failed to render colored point lights: " + Preview.Error
					);
				}

				Scene.Selected = -1;
				Scene.Zoom = 1;
				Draw();
				
				var LightPosition = V3(
					Scene.Data.Instances[1].Position[0],
					Scene.Data.Instances[1].Position[1],
					Scene.Data.Instances[1].Position[2]
				);
				
				var LightPixel = (
					from X in Enumerable.Range(0, State.Editor.Canvas.Size.X)
					from Y in Enumerable.Range(0, State.Editor.Canvas.Size.Y)
					let P = V2(X, Y)
					where
					!State.Editor.Canvas.Color[X, Y].IsEmpty()
					&& mPointLighting.PositionOf(State.Editor.RenderEnv.Camera, State.Editor.Canvas, P)
					+ Scene.Center
					== LightPosition
					&& mVoxelSceneEditor.Pick(State, P) == 1
					select P
				).First();
				
				mVoxelMouseTools.Select(State, mVoxelMouseTools.tMode.Move);
				Button(true, LightPixel);
				Draw();
				Check(Scene.Selected == 1 && Scene.Dragging, "The light voxel cannot be picked and dragged.");
				var Delta = (V3(27, 0, 0) * State.Editor.RenderEnv.Camera.M).XY();
				var End = CanvasInput.At(aContext, State, LightPixel + Delta);
				SDL.RenderCoordinatesToWindow(aContext.Renderer, End.X, End.Y, out var EX, out var EY);
				var Motion = new SDL.Event { Type = (tNat32)SDL.EventType.MouseMotion };
				Motion.Motion.X = EX;
				Motion.Motion.Y = EY;
				State.Events.Enqueue(Motion);
				Draw();
				Button(false, LightPixel + Delta);
				Draw();
				
				Check(
					Scene.Data.Instances[1].Position[0] == 36,
					"Dragging the light voxel did not move its actual light source."
				);
				
				mVoxelHistory.Step(State);
				Draw();
				Check(Scene.Data.Instances[1].Position[0] == 9, "Undo did not restore the light drag.");

				if (Native)
				{
					var Gpu = (mGpuResidentRenderer.tRenderer)State.Editor.RenderEnv.Renderer!;
					var Upload = Gpu.Statistics.LightVoxelUploadBytes;
					var FieldBefore = State.Editor.RenderEnv.PointLighting!.Voxels;
					Draw();
					Draw();
					
					Check(
						ReferenceEquals(FieldBefore, State.Editor.RenderEnv.PointLighting!.Voxels)
						&& Gpu.Statistics.LightVoxelUploadBytes == Upload,
						"Static lights rebuilt or reuploaded their voxel environment."
					);
				}

				var OriginalCount = Scene.Data.Instances.Count;
				Invoke("scene-light-add");
				
				Check(
					Scene.Data.Instances.Count == OriginalCount + 1
					&& Scene.Data.Instances[^1].Light != null
					&& Scene.Data.Instances[^1].AssetIndex == -1,
					"The light button did not create a movable voxel light without an asset file."
				);
				
				Invoke("scene-remove");
				Check(Scene.Data.Instances.Count == OriginalCount, "The selected light cannot be removed.");
				mVoxelDocuments.Add(State, mVoxelSprite.Create(1), null, new() { Data = new(), NeedsFit = false });
				Draw();
				Invoke("debug-Lightmap");
				
				Check(
					State.Editor.RenderEnv.PointLighting is { Lights.Length: 0, ShowMap: true },
					"The lightmap must also be inspectable without point lights."
				);
				
				if (Native)
				{
					Check(
						((mGpuResidentRenderer.tRenderer)State.Editor.RenderEnv.Renderer!)
						.ReadLightMapForValidation()
						.Any(a => a.X > 0),
						"The GPU did not render the directional-only lightmap."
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
}