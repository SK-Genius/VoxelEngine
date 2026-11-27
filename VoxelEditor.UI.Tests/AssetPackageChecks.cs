using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class AssetPackageChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext, tText aRoot, tText aCatalog, tText? aScreenshots)
	{
		var Checks = 0;
		var Root = Path.GetFullPath(aRoot);
		
		if (Path.GetFileName(aCatalog) != aCatalog)
		{
			throw new ArgumentException("Package catalog must be a filename.");
		}
		
		using var Manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root, aCatalog)));
		var Entries = Manifest.RootElement.GetProperty("assets").EnumerateArray().ToArray();
		var Ids = Entries.Select(a => a.GetProperty("id").GetString()!).ToHashSet();
		
		var Examples = Manifest
		.RootElement.GetProperty("exampleScenes")
		.EnumerateArray()
		.Select(a => a.GetString()!)
		.ToArray();
		
		var Assets = mVoxelAssets.Scan(Root);
		var Shadows = new Dictionary<tText, tInt16[]>();
		
		Check(
			Ids.Count > 0 && Ids.All(id => Assets.Any(a => a.Id == id && a.Placement != null)),
			"Staged package IDs or placement metadata missing."
		);

		foreach (var Entry in Entries)
		{
			var Voxels = mVoxelSprite.Load(Path.Combine(Root, Entry.GetProperty("file").GetString()!));
			Check(Voxels.GetLength(0) == Entry.GetProperty("edge").GetInt32(), "Converted .vNN edge failed to load.");

			foreach (var Material in Entry.GetProperty("customColors").EnumerateArray())
			{
				var Slot = Material.GetProperty("slot").GetInt32();
				
				Check(
					(Slot == 1 ? CustomColors(Voxels).First.Value : CustomColors(Voxels).Second.Value)
					== Material.GetProperty("default").GetInt32(),
					"Converted custom default is wrong."
				);
			}
		}

		foreach (var Native in new[] { false, true })
		{
			Console.WriteLine("Isolated asset package SDL: " + (Native ? "GPU" : "Software") + " " + Root);
			
			using var State = new tWindowState
			{
				Editor = mVoxelEditor.Create(V2(720, 640), 1),
				UIRenderer = aContext.Renderer,
				ShowAssets = false,
			};
			
			State.File.AssetsDirectory = Root;
			
			if (Native)
			{
				InitializeRenderer(State, []);
			}
			
			void Draw()
			{
				if (State.Scene is { } Current)
				{
					Current.LastScan = State.Clock.ElapsedMilliseconds;
				}
				
				mVoxelEditorUI.Draw(State, aContext, mUIInput.tSnapshot.Empty);
				NativeCapture.Read(State);
			}
			
			State.Thumbnails.UseGpu(Native);
			var Seen = new HashSet<tText>();

			foreach (var Name in Examples)
			{
				var ScenePath = Path.Combine(Root, Name);
				
				mVoxelDocuments.Add(
					State,
					mVoxelSprite.Create(1),
					ScenePath,
					new() { Data = mVoxelEnvironment.Load(ScenePath) }
				);
				
				Draw();
				
				Check(
					State.File.AssetsDirectory == Root && State.Scene!.Metrics.Meter == 32,
					"Package scene selected another asset library."
				);

				foreach (var Entry in Entries)
				{
					var Id = Entry.GetProperty("id").GetString()!;
					
					if (!State.Scene!.Linked.TryGetValue(Id, out var Linked))
					{
						continue;
					}
					
					Seen.Add(Id);
					var Colors = Linked.Voxels.Cast<tColor>().ToArray();
					
					Check(
						Colors.Count(a => !a.IsEmpty()) == Entry.GetProperty("voxels").GetInt32(),
						"Converted voxel count changed in the editor: " + Id
					);
					
					Check(
						Colors.Count(a => a.IsTransparent()) == Entry.GetProperty("transparentVoxels").GetInt32(),
						"Converted transparency changed: " + Id
					);

					foreach (var Material in Entry.GetProperty("customColors").EnumerateArray())
					{
						Check(
							Colors.Count(a => (a.Value & 127) == 125 + Material.GetProperty("slot").GetInt32())
							== Material.GetProperty("voxels").GetInt32(),
							"Converted custom material mask changed: " + Id
						);
					}
				}

				Check(
					!Native
					|| State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer
					&& State.RendererError.Length == 0,
					"Package GPU fallback: " + State.RendererError
				);
				
				var Shadow = State.Editor.Shadow.Deep.Cast<tInt16>().ToArray();

				if (Shadows.TryGetValue(Name, out var Expected))
				{
					Check(Expected.SequenceEqual(Shadow), "Package software/GPU shadows differ: " + Name);
				}
				else
				{
					Shadows[Name] = Shadow;
				}

				Check(
					State.Editor.Canvas.Color.Cast<tColor>().Count(a => !a.IsEmpty()) > 100,
					"Converted scene is invisible."
				);
				
				var Thumbnail = State.Thumbnails.GetFileForValidation(aContext.Renderer, ScenePath);
				
				Check(
					Thumbnail.Error == null && !Thumbnail.Empty,
					"Converted scene thumbnail failed: " + Name + " " + Thumbnail.Error
				);
				
				if (aScreenshots != null)
				{
					Capture(Path.GetFileNameWithoutExtension(Name) + (Native ? "-gpu" : "-software"));
				}
			}

			Check(Seen.SetEquals(Ids), "Package examples omit new models.");

			foreach (var Asset in Assets.Where(a => Ids.Contains(a.Id)))
			{
				var Thumbnail = State.Thumbnails.GetFileForValidation(aContext.Renderer, Asset.Path);
				
				Check(
					Thumbnail.Error == null && !Thumbnail.Empty,
					"Converted model thumbnail failed: " + Asset.Id + " " + Thumbnail.Error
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
					Draw();
					var Surface = SDL.RenderReadPixels(aContext.Renderer, null);

					try
					{
						Check(
							Surface != IntPtr.Zero && SDL.SaveBMP(Surface, Path.Combine(aScreenshots!, aName + ".bmp")),
							"Package screenshot failed."
						);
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