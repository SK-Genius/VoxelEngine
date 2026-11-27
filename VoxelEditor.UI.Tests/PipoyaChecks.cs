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

internal static class PipoyaChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext, tText aRoot, tText? aScreenshots)
	{
		var Checks = 0;
		var Root = Path.GetFullPath(aRoot);
		using var Manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root, "Pipoya_Set.json")));
		
		var Ids = Manifest
		.RootElement.GetProperty("assets")
		.EnumerateArray()
		.Select(a => a.GetProperty("id").GetString()!)
		.ToHashSet();
		
		var Examples = Manifest
		.RootElement.GetProperty("exampleScenes")
		.EnumerateArray()
		.Select(a => a.GetString()!)
		.ToArray();
		
		var Assets = mVoxelAssets.Scan(Root);
		var Shadows = new Dictionary<tText, tInt16[]>();
		
		Check(
			Ids.Count == 25 && Ids.All(id => Assets.Any(a => a.Id == id && a.Placement != null)),
			"Staged characters or placement metadata are missing."
		);

		foreach (var Native in new[] { false, true })
		{
			Console.WriteLine("Pipoya isolated SDL: " + (Native ? "GPU" : "Software") + " " + Root);
			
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

			foreach (var Name in Examples)
			{
				var PathName = Path.Combine(Root, Name);
				
				mVoxelDocuments.Add(
					State,
					mVoxelSprite.Create(1),
					PathName,
					new() { Data = mVoxelEnvironment.Load(PathName) }
				);
				
				Draw();
				
				Check(
					State.File.AssetsDirectory == Root && State.Scene!.Metrics.Meter == 32,
					"Staged scene selected another asset library."
				);
				
				Check(
					Ids.All(id => State.Scene!.Linked.ContainsKey(id)),
					"Scene did not resolve every character: " + Name
				);

				foreach (var Id in Ids)
				{
					var Colors = State.Scene!.Linked[Id].Voxels.Cast<tColor>().ToArray();
					
					Check(
						Colors.Any(a => a.Value == 126)
						&& Colors.Any(a => a.Value == 127)
						&& !Colors.Any(a => a.IsTransparent()),
						"Character lost hair/skin roles or became transparent: " + Id
					);
				}

				Check(
					!Native
					|| State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer
					&& State.RendererError.Length == 0,
					"Pipoya GPU fallback: " + State.RendererError
				);
				
				var Shadow = State.Editor.Shadow.Deep.Cast<tInt16>().ToArray();

				if (Shadows.TryGetValue(Name, out var Expected))
				{
					Check(Expected.SequenceEqual(Shadow), "Character scene software/GPU shadows differ: " + Name);
				}
				else
				{
					Shadows[Name] = Shadow;
				}

				Check(
					State.Editor.Canvas.Color.Cast<tColor>().Count(a => !a.IsEmpty()) > 100,
					"Character scene is invisible."
				);
				
				var Thumbnail = State.Thumbnails.GetFileForValidation(aContext.Renderer, PathName);
				
				Check(
					Thumbnail.Error == null && !Thumbnail.Empty,
					"Staged scene thumbnail failed: " + Name + " " + Thumbnail.Error
				);
				
				if (aScreenshots != null)
				{
					Capture(Path.GetFileNameWithoutExtension(Name) + (Native ? "-gpu" : "-software"));
				}
			}

			foreach (var Asset in Assets.Where(a => Ids.Contains(a.Id)))
			{
				var Thumbnail = State.Thumbnails.GetFileForValidation(aContext.Renderer, Asset.Path);
				
				Check(
					Thumbnail.Error == null && !Thumbnail.Empty,
					"Staged character thumbnail failed: " + Asset.Id + " " + Thumbnail.Error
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
							"Pipoya screenshot failed."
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