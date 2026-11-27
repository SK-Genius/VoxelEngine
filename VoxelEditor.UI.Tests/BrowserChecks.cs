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

internal static class BrowserChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext, tText? aScreenshots)
	{
		var Checks = 0;
		var Folder = Path.Combine(Path.GetTempPath(), "VoxelBrowser-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);

		try
		{
			var Data = mVoxelSprite.Create(16);
			
			for (var X = 1; X < 8; X += 1)
			{
				for (var Y = 1; Y < 8; Y += 1)
				{
					for (var Z = 0; Z < 6; Z += 1)
					{
						Data[X, Y, Z] = Z == 5 ? RGB(0, 4, 0) : RGB(4, 1, 0);
					}
				}
			}
			
			var AssetPath = Path.Combine(Folder, "a_Box[holz].vxx");
			mVoxelSprite.Save(AssetPath, Data);
			var ScenePath = Path.Combine(Folder, "00_Raum.venv");
			
			mVoxelEnvironment.Save(
				ScenePath,
				new()
				{
					Assets = ["a"],
					Instances =
					[
						new() { AssetIndex = 0, Position = [-9, 0, 0] },
						new()
						{
							AssetIndex = 0,
							Position = [9, 4, 3],
							Rotation = 1,
						},
					],
				}
			);
			
			using var Cpu = new mVoxelThumbnails.tCache();
			using var Gpu = new mVoxelThumbnails.tCache();
			Gpu.UseGpu(true);
			var Reference = Cpu.GetFileForValidation(aContext.Renderer, ScenePath);
			var Native = Gpu.GetFileForValidation(aContext.Renderer, ScenePath);
			
			Check(
				!Reference.Empty
				&& Reference.Error == null
				&& Reference.Pixels.Any(a => a != mVoxelThumbnails.cBackground),
				"The scene thumbnail is empty."
			);
			
			Check(
				!Native.Empty
				&& Native.Error == null
				&& Native.Pixels.Length == 0
				&& Gpu.Statistics!.ValidationReadBytes == 0,
				"Scene thumbnail generation used a CPU GPU image buffer/readback."
			);
			
			Check(
				Reference.Pixels.SequenceEqual(Native.ReadPixelsForValidation()),
				"CPU and GPU scene previews differ."
			);
			
			Check(
				ReferenceEquals(Native, Gpu.GetFileForValidation(aContext.Renderer, ScenePath))
				&& ReferenceEquals(Reference, Cpu.GetFileForValidation(aContext.Renderer, ScenePath)),
				"An unchanged scene thumbnail was regenerated."
			);
			
			var Top = Reference
			.Pixels.Select((c, i) => (C: c, Y: i / 128))
			.Where(a => (a.C & 0xff00ff) == 0 && ((a.C >> 8) & 255) > 0)
			.ToArray();
			
			Check(Top.Length > 0, "The scene preview hides the +Z faces.");
			// Resolve through stable IDs after a rename, and watch linked file edits.
			var Renamed = Path.Combine(Folder, "a_Renamed[test].vxx");
			File.Move(AssetPath, Renamed);
			Reference.DependencyChecked = Native.DependencyChecked = 0;
			var CpuRenamed = Cpu.GetFileForValidation(aContext.Renderer, ScenePath);
			var GpuRenamed = Gpu.GetFileForValidation(aContext.Renderer, ScenePath);
			
			Check(
				ReferenceEquals(Reference, CpuRenamed)
				&& ReferenceEquals(Native, GpuRenamed)
				&& Reference.Pixels.SequenceEqual(CpuRenamed.Pixels)
				&& CpuRenamed.Pixels.SequenceEqual(GpuRenamed.ReadPixelsForValidation()),
				"An asset rename broke a scene preview's ID links."
			);
			
			mVoxelSprite.Save(Renamed, mVoxelSprite.Create(16));
			File.SetLastWriteTimeUtc(Renamed, DateTime.UtcNow.AddMinutes(1));
			CpuRenamed.DependencyChecked = GpuRenamed.DependencyChecked = 0;
			
			Check(
				Cpu.GetFileForValidation(aContext.Renderer, ScenePath).Empty
				&& Gpu.GetFileForValidation(aContext.Renderer, ScenePath).Empty
				&& ReferenceEquals(Reference, CpuRenamed)
				&& ReferenceEquals(Native, GpuRenamed),
				"A linked asset edit retained a stale scene preview."
			);
			
			mVoxelSprite.Save(Renamed, Data);
			Cpu.Invalidate(Renamed);
			Gpu.Invalidate(Renamed);
			
			Check(
				!Cpu.GetFileForValidation(aContext.Renderer, ScenePath).Empty
				&& !Gpu.GetFileForValidation(aContext.Renderer, ScenePath).Empty,
				"Saving an asset did not invalidate dependent scene previews."
			);
			
			var MissingPath = Path.Combine(Folder, "Missing.venv");
			mVoxelEnvironment.Save(MissingPath, new() { Assets = ["late"], Instances = [new() { AssetIndex = 0 }] });
			var Missing = Gpu.GetFileForValidation(aContext.Renderer, MissingPath);
			Check(Missing.Error != null && !Missing.Loading, "Missing scene links crashed thumbnail generation.");
			mVoxelSprite.Save(Path.Combine(Folder, "late_Cup.vxx"), Data);
			Missing.DependencyChecked = 0;
			
			Check(
				Gpu.GetFileForValidation(aContext.Renderer, MissingPath).Error == null,
				"A scene preview did not recover when a missing asset appeared."
			);
			
			var Wide = Path.Combine(Folder, "Wide.venv");
			
			mVoxelEnvironment.Save(
				Wide,
				new()
				{
					Assets = ["a"],
					Instances =
					[
						new() { AssetIndex = 0, Position = [-500000, 0, 0] },
						new() { AssetIndex = 0, Position = [500000, 0, 0] },
					],
				}
			);
			
			var Reads = Gpu.Statistics!.ValidationReadBytes;
			var WideImage = Gpu.GetFileForValidation(aContext.Renderer, Wide);
			
			Check(
				WideImage.Texture != IntPtr.Zero
				&& WideImage.Error == null
				&& Cpu.GetFileForValidation(aContext.Renderer, Wide).Error == null
				&& Gpu.Statistics.ValidationReadBytes == Reads,
				"A widely spaced scene allocated/read back a full-size scene image."
			);
			
			mVoxelEnvironment.Save(Wide, new());
			
			Check(
				Gpu.GetFileForValidation(aContext.Renderer, Wide).Empty
				&& ReferenceEquals(WideImage, Gpu.GetFileForValidation(aContext.Renderer, Wide)),
				"Editing a .venv retained its old thumbnail."
			);
			
			File.WriteAllText(Path.Combine(Folder, "Broken.venv"), "{}");
			
			Check(
				Gpu.GetFileForValidation(aContext.Renderer, Path.Combine(Folder, "Broken.venv")).Error != null,
				"A malformed scene did not get a placeholder."
			);
			
			for (var I = 0; I < 34; I += 1)
			{
				mVoxelEnvironment.Save(Path.Combine(Folder, $"Szene_{I:D2}.venv"), new());
			}

			foreach (var IsGpu in new[] { false, true })
			{
				using var State = new tWindowState
				{
					ShowView = true,
					ShowLighting = true,
					ShowDebug = true,
					ShowObjects = true,
					ShowColorDefaults = true,
					Editor = mVoxelEditor.Create(V2(976, 768), 1),
					UIRenderer = aContext.Renderer,
				};
				
				State.File.AssetsDirectory = Folder;
				mVoxelReferencesView.Open(State);
				State.Editor.MousePos = V2(-1);
				SetIsometricView(State);
				State.Editor.Revision = 5;
				
				if (IsGpu)
				{
					ToggleRenderer(State);
				}
				
				void Draw(mUIInput.tSnapshot? aInput = null) =>
				mVoxelEditorUI.Draw(State, aContext, aInput ?? mUIInput.tSnapshot.Empty);
				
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
				
				Draw();
				var Original = State.Editor.TargetBlock;
				Invoke("file-open");
				
				Check(
					!State.File.OpenScenes && State.File.Entries.All(a => !mVoxelEnvironment.IsEnvironment(a)),
					"The sprite browser includes environments."
				);
				
				Invoke("file-cancel");
				Invoke("file-open-scene");
				
				Check(
					State.File.OpenScenes && State.File.Entries.All(mVoxelEnvironment.IsEnvironment),
					"The separate scene browser includes sprites."
				);
				
				var Preview = aContext.State.ElementRectsPrev[new("preview-00_Raum.venv")];
				var Dock = aContext.State.ElementRectsPrev[new("dock-image-a")];
				
				Check(
					Preview.Size.Y == Preview.Size.X && Dock.Size.Y == Dock.Size.X,
					"Open uses smaller/different tiles than the assets dock."
				);
				
				var Before = State.File.Scroll;
				var Grid = aContext.State.ElementRectsPrev[new("file-grid")];
				
				SDL.RenderCoordinatesToWindow(
					aContext.Renderer,
					Grid.Pos.X + 10,
					Grid.Pos.Y + 10,
					out var WX,
					out var WY
				);
				
				var Wheel = new SDL.Event { Type = (tNat32)SDL.EventType.MouseWheel };
				Wheel.Wheel.Y = -4;
				Wheel.Wheel.MouseX = WX;
				Wheel.Wheel.MouseY = WY;
				State.Events.Enqueue(Wheel);
				Draw();
				Check(State.File.Scroll > Before, "Scene thumbnail scrolling does not advance.");
				Set("file-filter", "Raum");
				
				Check(
					State.File.Scroll == 0 && mVoxelEditorFiles.Filtered(State).SequenceEqual(new[] { "00_Raum.venv" }),
					"The scene name filter/pagination reset failed."
				);
				
				Set("file-filter", "[ho");
				Draw(mUIInput.tSnapshot.Empty with { KeysPressed = ImmutableHashSet.Create(SDL.Keycode.Tab) });
				Check(State.File.Query == "[ho", "The scene browser applied asset tag completion.");
				Invoke("file-filter-clear");
				
				Check(
					ReferenceEquals(Original, State.Editor.TargetBlock)
					&& State.Editor.Revision == 5
					&& State.Scene == null,
					"Browsing scene thumbnails changed the current document."
				);
				
				Preview = aContext.State.ElementRectsPrev[new("preview-00_Raum.venv")];
				
				Draw(
					mUIInput.tSnapshot.Empty with
					{
						Mouse = (Preview.Pos.X + Preview.Size.X / 2, Preview.Pos.Y + Preview.Size.Y / 2),
						MouseLeftPressed = true,
						MouseLeftReleased = true,
					}
				);
				
				Check(State.File.Name == "00_Raum.venv", "Clicking a large scene thumbnail did not select the scene.");
				
				if (aScreenshots != null)
				{
					Capture("scene-browser-" + (IsGpu ? "gpu" : "cpu"));
				}
				
				Invoke("file-open-confirm");
				
				Check(
					State.Scene?.Data.Instances.Count == 2
					&& State.Documents.Count == 2
					&& State.Documents[0].Editor.Revision == 5,
					"Opening a selected scene replaced the previous tab."
				);
				
				Invoke("file-open");
				
				if (aScreenshots != null)
				{
					Capture("sprite-browser-" + (IsGpu ? "gpu" : "cpu"));
				}
				
				Invoke("file-cancel");

				void Capture(tText aName)
				{
					Directory.CreateDirectory(aScreenshots!);
					SDL.GetCurrentRenderOutputSize(aContext.Renderer, out var Width, out var Height);
					
					var Target = SDL.CreateTexture(
						aContext.Renderer,
						SDL.PixelFormat.ARGB8888,
						SDL.TextureAccess.Target,
						Width,
						Height
					);

					try
					{
						if (Target == IntPtr.Zero || !SDL.SetRenderTarget(aContext.Renderer, Target))
						{
							throw new Exception(SDL.GetError());
						}
						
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
					Editor = mVoxelEditor.Create(V2(976, 768), 1, false),
					UIRenderer = aContext.Renderer,
				};
				
				State.Editor.MousePos = V2(-1);
				SetIsometricView(State);
				ToggleRenderer(State);
				mVoxelEditorFiles.Request(State, aContext, mVoxelEditorFiles.tAction.OpenScene);
				void Draw() => mVoxelEditorUI.Draw(State, aContext, mUIInput.tSnapshot.Empty);
				Draw();
				
				Check(
					State.Thumbnails.GetFileForValidation(
						aContext.Renderer,
						Path.Combine(EditorTestCommands.AssetDirectory("Wohnhaus.venv"), "Wohnhaus.venv")
					)
					is { Empty: false, Error: null },
					"The shipped house scene has no thumbnail."
				);
				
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
					if (Target == IntPtr.Zero || !SDL.SetRenderTarget(aContext.Renderer, Target))
					{
						throw new Exception(SDL.GetError());
					}
					
					SDL.SetRenderScale(aContext.Renderer, aContext.Scale, aContext.Scale);
					Draw();
					var Surface = SDL.RenderReadPixels(aContext.Renderer, null);

					try
					{
						if (
							Surface == IntPtr.Zero
							|| !SDL.SaveBMP(Surface, Path.Combine(aScreenshots, "scene-browser-house.bmp"))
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
			
			Checks += 1;
		}
	}
}