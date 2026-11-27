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

internal static class Base2Checks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext, tText? aScreenshots)
	{
		var Checks = 0;
		var Original = mVoxelEditorFiles.FindAssetsDirectory();
		var Libraries = mVoxelLibrary.ChildLibraries(Original);
		var Binary = Libraries.First(a => File.Exists(Path.Combine(a, "Haus_Set.json")) && mVoxelMetrics.Read(a).Meter == 32);
		
		var Legacy = Libraries.First(a => File.Exists(Path.Combine(a, "Haus_Set.json")) && mVoxelMetrics.Read(a).Meter == 27);
		
		var Temp = Path.Combine(Path.GetTempPath(), "VoxelBase2Checks-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Temp);

		try
		{
			var Assets = mVoxelAssets.Scan(Binary);
			
			using var Catalog = System.Text.Json.JsonDocument.Parse(
				File.ReadAllText(Path.Combine(Binary, "Haus_Set.json"))
			);
			
			var CatalogIds = Catalog
			.RootElement.GetProperty("assets")
			.EnumerateArray()
			.Select(a => a.GetProperty("id").GetString())
			.ToHashSet();

			Check(
				Assets.Length == CatalogIds.Count
				&& Assets.All(a => CatalogIds.Contains(a.Id) && a.Placement != null)
				&& Enumerable.Range(1, 173).All(a => CatalogIds.Contains($"m{a:000}")),
				"Binary placement metadata was rejected or IDs are missing."
			);

			Check(
				mVoxelMetrics.Read(Binary) == new mVoxelMetrics.tMetrics(32, 8, 96, 104),
				"Catalog metre / quarter / floor measures were not read."
			);
			
			Check(
				mVoxelMetrics.For(new() { VoxelsPerMeter = 32 }) == new mVoxelMetrics.tMetrics(32, 8, 96, 96),
				"Missing optional measures retained hardcoded ternary defaults."
			);
			
			tInt16[]? ExpectedShadow = null;
			tInt16[]? OfficeShadow = null;
			tInt16[]? HospitalShadow = null;
			tInt16[]? KitchenShadow = null;
			var KauzzShadows = new System.Collections.Generic.Dictionary<tText, tInt16[]>();
			var CainosShadows = new System.Collections.Generic.Dictionary<tText, tInt16[]>();

			foreach (var Native in new[] { false, true })
			{
				Console.WriteLine("32/8 scenario SDL: " + (Native ? "GPU" : "Software"));
				
				using var State = new tWindowState
				{
					Editor = mVoxelEditor.Create(V2(720, 640), 1),
					UIRenderer = aContext.Renderer,
					ShowAssets = false,
				};
				
				State.File.AssetsDirectory = Legacy;
				
				if (Native)
				{
					InitializeRenderer(State, []);
				}
				
				var OldPath = Path.Combine(Legacy, "Wohnhaus.venv");
				
				mVoxelDocuments.Add(
					State,
					mVoxelSprite.Create(1),
					OldPath,
					new() { Data = mVoxelEnvironment.Load(OldPath) }
				);
				
				var OldTab = State.ActiveDocument;
				
				void Draw()
				{
					if (State.Scene is { } Current)
					{
						Current.LastScan = State.Clock.ElapsedMilliseconds;
					}
					
					mVoxelEditorUI.Draw(State, aContext, mUIInput.tSnapshot.Empty);
					NativeCapture.Read(State);
				}
				
				void Invoke(tText aId)
				{
					if (EditorTestCommands.TryInvoke(State, aContext, aId, () => Draw())) { return; }
					aContext.QueueUIAutomationRequest(new(new(aId), mUIAutomationShared.tAction.Invoke, null));
					Draw();
					Draw();
				}
				
				void Key(SDL.Keycode aKey)
				{
					var E = new SDL.Event { Type = (tNat32)SDL.EventType.KeyDown };
					E.Key.Key = aKey;
					State.Events.Enqueue(E);
					Draw();
				}
				
				Draw();
				Invoke("file-open-scene");
				Invoke("file-set-" + Path.GetFileName(Binary));
				
				Check(
					State.File.Entries.Contains("Wohnhaus.venv") && State.File.AssetsDirectory == Legacy,
					"Browsing another set changed the active document's assets."
				);
				
				State.File.Name = "Wohnhaus.venv";
				Invoke("file-open-confirm");
				var Scene = State.Scene!;
				var HouseTab = State.ActiveDocument;
				
				Check(
					State.File.AssetsDirectory == Binary && Scene.Metrics == new mVoxelMetrics.tMetrics(32, 8, 96, 104),
					"The binary scene did not select its own asset root and dimensions."
				);
				
				Check(
					Scene.Linked["m006"].Voxels.GetLength(0) == 128 && Scene.Linked["m057"].Voxels.GetLength(0) == 32,
					"Same IDs from the 27-voxel root leaked into the 32-voxel scene."
				);
				
				Check(
					aContext.State.ElementRectsPrev.ContainsKey(new("scene-grid-32"))
					&& aContext.State.ElementRectsPrev.ContainsKey(new("scene-grid-8")),
					"Binary grid controls are absent."
				);
				
				Check(mVoxelSceneEditor.Grid(State) == 32, "Metre snapping is not 32 voxels.");
				State.ShiftDown = true;
				
				Check(
					mVoxelSceneEditor.Grid(State) == 8 && mVoxelSceneEditor.Snap(State, V3(17, 15, 7)) == V3(16, 16, 8),
					"Shift does not snap to quarter metres."
				);
				
				State.ShiftDown = false;
				Key(SDL.Keycode.G);
				Check(mVoxelSceneEditor.Grid(State) == 8, "G did not choose the 8-voxel grid.");
				Key(SDL.Keycode.G);
				Check(mVoxelSceneEditor.Grid(State) == 32, "G did not restore the 32-voxel grid.");
				var FullShadow = State.Editor.Shadow.Deep.Cast<tInt16>().ToArray();
				ExpectedShadow ??= FullShadow;
				
				Check(
					ExpectedShadow.SequenceEqual(FullShadow),
					"Binary source cubes produce different software/GPU shadow maps."
				);
				
				Invoke("scene-floor-cut");
				
				Check(
					FullShadow.SequenceEqual(State.Editor.Shadow.Deep.Cast<tInt16>()),
					"The 96-voxel cut changed full-scene shadows."
				);

				foreach (var Item in Scene.Data.Instances)
				{
					if (mVoxelSceneEditor.VisibleAsset(Scene, Item) is not { } Linked)
					{
						continue;
					}
					
					var Box = mVoxelSceneEditor.AssetBounds(Linked, mVoxelEnvironment.Orientation(Item));
					Check(Item.Position[2] + Box.Max.Z <= 96, "Visible binary geometry exceeds the 3 m floor cut.");
				}

				var Size = State.Editor.Canvas.Size;
				
				var Hits = Enumerable
				.Range(0, Size.X * Size.Y)
				.Where(a => !State.Editor.Canvas.Color[a % Size.X, a / Size.X].IsEmpty())
				.ToArray();
				
				Check(Hits.Length > 100, "Binary house is invisible.");
				var Pixel = Hits[Hits.Length / 2];
				
				Check(
					mVoxelSceneEditor.Pick(State, V2(Pixel % Size.X, Pixel / Size.X)) >= 0,
					"Binary geometry is not pickable."
				);
				
				if (Native && aScreenshots != null)
				{
					Capture("base2-wohnhaus-0");
				}
				
				mVoxelSceneEditor.StepFloor(State, 1);
				Draw();
				
				Check(
					Scene.BaseHeight == 104 && Scene.FloorNumberText == "1",
					"Binary storeys do not use 96+8 voxels."
				);
				
				if (Native && aScreenshots != null)
				{
					Capture("base2-wohnhaus-1");
				}
				
				mVoxelSceneEditor.SetFloorNumber(State, -1);
				Draw();
				Check(Scene.BaseHeight == -104 && Scene.FloorNumberText == "-1", "Binary basement navigation failed.");
				mVoxelSceneEditor.SetBaseHeight(State, -8);
				Draw();
				
				Check(
					FullShadow.SequenceEqual(State.Editor.Shadow.Deep.Cast<tInt16>()),
					"An arbitrary binary height changed shadow sources."
				);
				
				Check(
					!Native
					|| State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer
					&& State.RendererError.Length == 0,
					"Binary house fell back from GPU: " + State.RendererError
				);
				
				mVoxelSceneEditor.SetFloorNumber(State, 0);
				mVoxelSceneEditor.Select(State, 0);
				mVoxelSceneEditor.Duplicate(State);
				mVoxelHistory.Step(State);
				
				Check(
					State.Scene!.Data.VoxelsPerMeter == 32
					&& State.Scene.Data.GridStep == 8
					&& State.Scene.Data.RoomHeight == 96,
					"Undo lost the binary scale metadata."
				);
				
				var Saved = Path.Combine(Temp, "roundtrip.venv");
				mVoxelEnvironment.Save(Saved, State.Scene.Data);
				var Loaded = mVoxelEnvironment.Load(Saved);
				Check(mVoxelMetrics.For(Loaded) == Scene.Metrics, "Saving lost metre / grid metadata.");
				mVoxelDocuments.Activate(State, OldTab);
				Draw();
				
				Check(
					State.File.AssetsDirectory == Legacy
					&& State.Scene!.Metrics.Meter == 27
					&& State.Scene.Linked["m006"].Voxels.GetLength(0) == 128,
					"Switching to the 27-voxel tab changed its asset root."
				);
				
				mVoxelDocuments.Activate(State, HouseTab);
				Draw();
				
				Check(
					State.File.AssetsDirectory == Binary && State.Scene!.Metrics.Meter == 32,
					"Switching back lost the 32-voxel asset root."
				);
				
				var Campus = Path.Combine(Binary, "Schule_Japan.venv");
				
				mVoxelDocuments.Add(
					State,
					mVoxelSprite.Create(1),
					Campus,
					new()
					{
						Data = mVoxelEnvironment.Load(Campus),
						NeedsFit = false,
						Center = V3(30 * 32, 6 * 32, 48),
					}
				);
				
				Scene = State.Scene!;
				Scene.ShowAll = false;
				
				foreach (var Height in new[] { 0, 104, 208, 312, -8 })
				{
					mVoxelSceneEditor.SetBaseHeight(State, Height);
					Scene.Center = V3(30 * 32, 6 * 32, Height + 32);
					Draw();
					
					Check(
						!Native
						|| State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer
						&& State.RendererError.Length == 0,
						"Binary campus fell back from GPU at " + Height + ": " + State.RendererError
					);
				}
				
				mVoxelSceneEditor.SetBaseHeight(State, 0);
				Draw();
				
				if (Native && aScreenshots != null)
				{
					Capture("base2-schule-0");
				}
				
				State.Thumbnails.UseGpu(Native);
				
				foreach (var Name in new[] { "Wohnhaus.venv", "Schule_Japan.venv", "Schule_Sportplatz.venv" })
				{
					var Thumbnail = State.Thumbnails.GetFileForValidation(
						aContext.Renderer,
						Path.Combine(Binary, Name)
					);
					
					Check(Thumbnail.Error == null && !Thumbnail.Empty, "Binary thumbnail failed: " + Thumbnail.Error);
				}

				if (File.Exists(Path.Combine(Binary, "Buero_Set.json")))
				{
					var OfficePath = Path.Combine(Binary, "Buero_Beispiel.venv");
					
					mVoxelDocuments.Add(
						State,
						mVoxelSprite.Create(1),
						OfficePath,
						new() { Data = mVoxelEnvironment.Load(OfficePath) }
					);
					
					Draw();
					
					Check(
						Enumerable.Range(174, 16).All(a => State.Scene!.Linked.ContainsKey($"m{a:000}")),
						"Office scene did not resolve all canonical models."
					);
					
					Check(
						State.Scene!.Linked["m180"].Voxels.Cast<tColor>().Any(a => a.IsTransparent()),
						"Office water bottle lost its transparency flag."
					);
					
					Check(
						!Native
						|| State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer
						&& State.RendererError.Length == 0,
						"Office scene fell back from GPU: " + State.RendererError
					);
					
					var CurrentShadow = State.Editor.Shadow.Deep.Cast<tInt16>().ToArray();
					OfficeShadow ??= CurrentShadow;
					
					Check(
						OfficeShadow.SequenceEqual(CurrentShadow),
						"Office geometry produces different software/GPU shadows."
					);

					foreach (var Asset in Assets.Where(a => Enumerable.Range(174, 16).Any(n => a.Id == $"m{n:000}")))
					{
						var Thumbnail = State.Thumbnails.GetFileForValidation(aContext.Renderer, Asset.Path);
						
						Check(
							Thumbnail.Error == null && !Thumbnail.Empty,
							"Office model thumbnail failed: " + Asset.Id + " " + Thumbnail.Error
						);
					}

					if (aScreenshots != null)
					{
						Capture(Native ? "buero-gpu" : "buero-software");
					}
				}

				if (File.Exists(Path.Combine(Binary, "Krankenhaus_Set.json")))
				{
					using var HospitalCatalog = System.Text.Json.JsonDocument.Parse(
						File.ReadAllText(Path.Combine(Binary, "Krankenhaus_Set.json"))
					);
					
					var HospitalIds = HospitalCatalog
					.RootElement.GetProperty("assets")
					.EnumerateArray()
					.Select(a => a.GetProperty("id").GetString()!)
					.ToHashSet();
					
					var HospitalPath = Path.Combine(Binary, "Krankenhaus_Beispiel.venv");
					
					mVoxelDocuments.Add(
						State,
						mVoxelSprite.Create(1),
						HospitalPath,
						new() { Data = mVoxelEnvironment.Load(HospitalPath) }
					);
					
					Draw();
					
					Check(
						HospitalIds.All(a => State.Scene!.Linked.ContainsKey(a)),
						"Hospital scene did not resolve all canonical parts."
					);
					
					Check(
						new[] { "m193", "m199", "m200", "m216", "m218", "m219" }.All(
							id =>
							State.Scene!.Linked[id].Voxels.Cast<tColor>().Any(a => a.IsTransparent())
						),
						"Hospital fluids/glass lost their transparency flags."
					);
					
					Check(
						!State.Scene!.Linked["m194"].Voxels.Cast<tColor>().Any(a => a.IsTransparent()),
						"Patient monitor should remain opaque."
					);
					
					Check(
						!Native
						|| State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer
						&& State.RendererError.Length == 0,
						"Hospital scene fell back from GPU: " + State.RendererError
					);
					
					var CurrentShadow = State.Editor.Shadow.Deep.Cast<tInt16>().ToArray();
					HospitalShadow ??= CurrentShadow;
					
					Check(
						HospitalShadow.SequenceEqual(CurrentShadow),
						"Hospital geometry produces different software/GPU shadows."
					);

					foreach (var Asset in Assets.Where(a => HospitalIds.Contains(a.Id)))
					{
						var Thumbnail = State.Thumbnails.GetFileForValidation(aContext.Renderer, Asset.Path);
						
						Check(
							Thumbnail.Error == null && !Thumbnail.Empty,
							"Hospital thumbnail failed: " + Asset.Id + " " + Thumbnail.Error
						);
					}

					if (aScreenshots != null)
					{
						Capture(Native ? "krankenhaus-gpu" : "krankenhaus-software");
					}
				}

				if (File.Exists(Path.Combine(Binary, "Kueche_Set.json")))
				{
					using var KitchenCatalog = System.Text.Json.JsonDocument.Parse(
						File.ReadAllText(Path.Combine(Binary, "Kueche_Set.json"))
					);
					
					var KitchenIds = KitchenCatalog
					.RootElement.GetProperty("assets")
					.EnumerateArray()
					.Select(a => a.GetProperty("id").GetString()!)
					.ToHashSet();
					
					var KitchenPath = Path.Combine(Binary, "Kueche_Beispiel.venv");
					
					mVoxelDocuments.Add(
						State,
						mVoxelSprite.Create(1),
						KitchenPath,
						new() { Data = mVoxelEnvironment.Load(KitchenPath) }
					);
					
					Draw();
					
					Check(
						KitchenIds.All(a => State.Scene!.Linked.ContainsKey(a)),
						"Kitchen scene did not resolve all canonical parts."
					);
					
					Check(
						new[] { "m233", "m235" }.All(
							id =>
							State.Scene!.Linked[id].Voxels.Cast<tColor>().Any(a => a.IsTransparent())
						),
						"Kitchen appliance glazing lost transparency."
					);
					
					Check(
						!State.Scene!.Linked["m236"].Voxels.Cast<tColor>().Any(a => a.IsTransparent()),
						"Toaster shell should remain opaque."
					);
					
					Check(
						!Native
						|| State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer
						&& State.RendererError.Length == 0,
						"Kitchen scene fell back from GPU: " + State.RendererError
					);
					
					var CurrentShadow = State.Editor.Shadow.Deep.Cast<tInt16>().ToArray();
					KitchenShadow ??= CurrentShadow;
					
					Check(
						KitchenShadow.SequenceEqual(CurrentShadow),
						"Kitchen geometry produces different software/GPU shadows."
					);

					foreach (var Asset in Assets.Where(a => KitchenIds.Contains(a.Id)))
					{
						var Thumbnail = State.Thumbnails.GetFileForValidation(aContext.Renderer, Asset.Path);
						
						Check(
							Thumbnail.Error == null && !Thumbnail.Empty,
							"Kitchen thumbnail failed: " + Asset.Id + " " + Thumbnail.Error
						);
					}

					foreach (var Name in new[] { "Kueche_Beispiel_Gruen.venv", "Kueche_Beispiel_Blau.venv" })
					{
						var Thumbnail = State.Thumbnails.GetFileForValidation(
							aContext.Renderer,
							Path.Combine(Binary, Name)
						);
						
						Check(
							Thumbnail.Error == null && !Thumbnail.Empty,
							"Kitchen colour preset thumbnail failed: " + Name + " " + Thumbnail.Error
						);
					}

					if (aScreenshots != null)
					{
						Capture(Native ? "kueche-gpu" : "kueche-software");
					}
				}

				if (File.Exists(Path.Combine(Binary, "Kauzz_Set.json")))
				{
					using var KauzzCatalog = System.Text.Json.JsonDocument.Parse(
						File.ReadAllText(Path.Combine(Binary, "Kauzz_Set.json"))
					);
					
					var KauzzEntries = KauzzCatalog.RootElement.GetProperty("assets").EnumerateArray().ToArray();
					var KauzzIds = KauzzEntries.Select(a => a.GetProperty("id").GetString()!).ToHashSet();
					
					var KauzzTransparent = KauzzEntries
					.Where(a => a.GetProperty("transparentVoxels").GetInt32() > 0)
					.Select(a => a.GetProperty("id").GetString()!)
					.ToArray();
					
					var KauzzSeen = new System.Collections.Generic.HashSet<tText>();

					foreach (
						var Name in new[]
						{
							"Kauzz_Laden.venv",
							"Kauzz_Strasse.venv",
							"Kauzz_Land.venv",
							"Kauzz_Zukunft.venv",
						}
					)
					{
						var ScenePath = Path.Combine(Binary, Name);
						var Needed = mVoxelEnvironment.Load(ScenePath).Assets.ToArray();
						
						mVoxelDocuments.Add(
							State,
							mVoxelSprite.Create(1),
							ScenePath,
							new() { Data = mVoxelEnvironment.Load(ScenePath) }
						);
						
						Draw();
						
						Check(
							Needed.All(a => State.Scene!.Linked.ContainsKey(a)),
							"Kauzz scene references unresolved parts: " + Name
						);
						
						KauzzSeen.UnionWith(Needed.Where(a => KauzzIds.Contains(a)));
						var Glazing = KauzzTransparent.Where(a => State.Scene!.Linked.ContainsKey(a)).ToArray();
						
						Check(
							Glazing.Length > 0
							&& Glazing.All(
								a =>
								State.Scene!.Linked[a].Voxels.Cast<tColor>().Any(c => c.IsTransparent())
							),
							"Kauzz scene lost glass/water flags: " + Name
						);
						
						Check(
							!Native
							|| State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer
							&& State.RendererError.Length == 0,
							"Kauzz scene fell back from GPU: " + Name + " " + State.RendererError
						);
						
						var CurrentShadow = State.Editor.Shadow.Deep.Cast<tInt16>().ToArray();

						if (!KauzzShadows.TryGetValue(Name, out var Expected))
						{
							KauzzShadows[Name] = CurrentShadow;
						}
						else
						{
							Check(
								Expected.SequenceEqual(CurrentShadow),
								"Kauzz software/GPU shadow geometry differs: " + Name
							);
						}

						var Thumbnail = State.Thumbnails.GetFileForValidation(aContext.Renderer, ScenePath);
						
						Check(
							Thumbnail.Error == null && !Thumbnail.Empty,
							"Kauzz scene thumbnail failed: " + Name + " " + Thumbnail.Error
						);
						
						if (aScreenshots != null)
						{
							Capture(
								Path.GetFileNameWithoutExtension(Name).ToLowerInvariant()
								+ (Native ? "-gpu" : "-software")
							);
						}
					}

					Check(KauzzIds.SetEquals(KauzzSeen), "Kauzz examples omit canonical models.");

					foreach (var Asset in Assets.Where(a => KauzzIds.Contains(a.Id)))
					{
						var Thumbnail = State.Thumbnails.GetFileForValidation(aContext.Renderer, Asset.Path);
						
						Check(
							Thumbnail.Error == null && !Thumbnail.Empty,
							"Kauzz model thumbnail failed: " + Asset.Id + " " + Thumbnail.Error
						);
					}
				}

				if (File.Exists(Path.Combine(Binary, "Cainos_Set.json")))
				{
					using var CainosCatalog = System.Text.Json.JsonDocument.Parse(
						File.ReadAllText(Path.Combine(Binary, "Cainos_Set.json"))
					);
					
					var CainosIds = CainosCatalog
					.RootElement.GetProperty("assets")
					.EnumerateArray()
					.Select(a => a.GetProperty("id").GetString()!)
					.ToHashSet();
					
					var CainosSeen = new System.Collections.Generic.HashSet<tText>();
					
					var CainosExamples = CainosCatalog
					.RootElement.GetProperty("exampleScenes")
					.EnumerateArray()
					.Select(a => a.GetString()!)
					.ToArray();

					foreach (var Name in CainosExamples)
					{
						var ScenePath = Path.Combine(Binary, Name);
						var Needed = mVoxelEnvironment.Load(ScenePath).Assets.ToArray();
						
						mVoxelDocuments.Add(
							State,
							mVoxelSprite.Create(1),
							ScenePath,
							new() { Data = mVoxelEnvironment.Load(ScenePath) }
						);
						
						Draw();
						
						Check(
							Needed.All(a => State.Scene!.Linked.ContainsKey(a)),
							"Cainos scene references unresolved parts: " + Name
						);
						
						CainosSeen.UnionWith(Needed.Where(a => CainosIds.Contains(a)));
						
						Check(
							State.Scene!.Linked["m334"].Voxels.Cast<tColor>().Any(a => a.IsTransparent()),
							"Cainos lantern lost its glazing."
						);
						
						Check(
							!State.Scene.Linked["m353"].Voxels.Cast<tColor>().Any(a => a.IsTransparent()),
							"Cainos gate should remain opaque."
						);
						
						Check(
							!Native
							|| State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer
							&& State.RendererError.Length == 0,
							"Cainos scene fell back from GPU: " + Name + " " + State.RendererError
						);
						
						var CurrentShadow = State.Editor.Shadow.Deep.Cast<tInt16>().ToArray();

						if (!CainosShadows.TryGetValue(Name, out var Expected))
						{
							CainosShadows[Name] = CurrentShadow;
						}
						else
						{
							Check(
								Expected.SequenceEqual(CurrentShadow),
								"Cainos software/GPU shadow geometry differs: " + Name
							);
						}

						var Thumbnail = State.Thumbnails.GetFileForValidation(aContext.Renderer, ScenePath);
						
						Check(
							Thumbnail.Error == null && !Thumbnail.Empty,
							"Cainos scene thumbnail failed: " + Name + " " + Thumbnail.Error
						);
						
						if (aScreenshots != null)
						{
							Capture(
								Path.GetFileNameWithoutExtension(Name).ToLowerInvariant()
								+ (Native ? "-gpu" : "-software")
							);
						}
					}

					Check(CainosIds.SetEquals(CainosSeen), "Cainos examples omit canonical models.");

					foreach (var Asset in Assets.Where(a => CainosIds.Contains(a.Id)))
					{
						var Thumbnail = State.Thumbnails.GetFileForValidation(aContext.Renderer, Asset.Path);
						
						Check(
							Thumbnail.Error == null && !Thumbnail.Empty,
							"Cainos model thumbnail failed: " + Asset.Id + " " + Thumbnail.Error
						);
					}
				}

				mVoxelDocuments.Add(State, mVoxelSprite.Create(32), null);
				State.File.SaveId = "binarytest";
				var NewName = mVoxelEditorFiles.AssetPath(State, "Test", true);
				
				Check(
					Path.GetFileName(NewName).StartsWith("binarytest_") && NewName.EndsWith(".vxx"),
					"Saving a binary model drops its stable ID."
				);
				
				mVoxelDocuments.Add(State, mVoxelSprite.Create(1), null, new());
				
				Check(
					State.Scene!.Metrics.Meter == 32 && State.Scene.Metrics.Substep == 8,
					"A new binary scene reverted to 27/9."
				);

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
			Directory.Delete(Temp, true);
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