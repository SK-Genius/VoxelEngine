using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mV3;
using static mVoxelDisplaySettings;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class OutlineProfileChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext, tText? aScreenshots)
	{
		var Checks = 0;
		var Folder = Path.Combine(Path.GetTempPath(), "VoxelOutlineProfiles-" + Guid.NewGuid().ToString("N"));
		var Expected = new Dictionary<tText, tInt32[]>();
		Directory.CreateDirectory(Folder);
		SDL.GetWindowSize(aContext.Window, out var Width, out var Height);
		SDL.SetWindowSize(aContext.Window, 1600, 1200);
		
		try
		{
			var Voxels = mVoxelSprite.Create(32);
			
			for (var X = 1; X < 20; X++)
			{
				for (var Y = 1; Y < 20; Y++)
				{
					var Top = X is >= 7 and <= 12 && Y is >= 7 and <= 12 ? 12 : 2;
					for (var Z = 1; Z <= Top; Z++) { Voxels[X, Y, Z] = RGB(3, 3, 3); }
				}
			}
			
			var ItemPath = Path.Combine(Folder, "edge_Item.vxx");
			mVoxelSprite.Save(ItemPath, Voxels);
			var GroupPath = Path.Combine(Folder, "group_Assembly.vgrp");
			var ScenePath = Path.Combine(Folder, "scene_Environment.venv");
			mVoxelEnvironment.Save(GroupPath, new() { Assets = ["edge"], Instances = [new(), new() { Position = [24, 0, 0], Rotation = 1 }] });
			mVoxelEnvironment.Save(ScenePath, new() { Assets = ["group"], Instances = [new()] });
			
			foreach (var Native in new[] { false, true })
			{
				Console.WriteLine("Outline profiles: " + (Native ? "GPU" : "Software"));
				using var State = new tWindowState { ActiveDocument = -1, Editor = mVoxelEditor.Create(V2(720, 640), 1), UIRenderer = aContext.Renderer, ShowAssets = false };
				State.File.AssetsDirectory = Folder;
				State.Settings.Scene.ShadowMode = tShadowMode.Off;
				if (Native) { ToggleRenderer(State); }
				mVoxelDocuments.Add(State, CloneVoxels(Voxels), ItemPath);
				mVoxelDocuments.Add(State, mVoxelSprite.Create(1), ScenePath, new() { Data = mVoxelEnvironment.Load(ScenePath), Center = V3(20, 10, 4), NeedsFit = false });
				mVoxelDocuments.Add(State, mVoxelSprite.Create(1), GroupPath, new() { Data = mVoxelEnvironment.Load(GroupPath), Center = V3(20, 10, 4), NeedsFit = false });
				State.Settings.Voxel.DepthOutlines = false;
				
				void Draw() => mVoxelEditorUI.Draw(State, aContext, mUIInput.tSnapshot.Empty);
				void Invoke(tText Id) { aContext.QueueUIAutomationRequest(new(new(Id), mUIAutomationShared.tAction.Invoke, null)); Draw(); Draw(); }
				void Profile(tKind Kind) { Invoke("tab-settings"); Invoke("settings-profile-" + Kind); Check(aContext.State.ElementRectsPrev.ContainsKey(new("settings-depth-outlines")), "Outline control is missing: " + Kind); }
				
				tInt32[] Frame(tInt32 Index)
				{
					mVoxelDocuments.Activate(State, Index);
					State.Editor.MousePos = V2(-1);
					Draw();
					NativeCapture.Read(State);
					return State.Pixels.ToArray();
				}
				
				void EqualBackend(tText Key, tInt32[] Pixels, tBool aDocument = false)
				{
					Check(Pixels.Length > 0, "Missing image: " + Key);
					
					// Scene grids have different software/GPU line widths. Compare geometry.
					if (aDocument && State.Scene != null)
					{
						var Canvas = State.Editor.Canvas;
						Pixels = Pixels.Select((Pixel, I) => Canvas.Color[I % Canvas.Size.X, I / Canvas.Size.X].IsEmpty() ? 0 : Pixel).ToArray();
					}
					
					if (Native) { Check(Expected[Key].SequenceEqual(Pixels), "Software/GPU outline image differs: " + Key); }
					else { Expected[Key] = Pixels; }
				}
				
				Draw();
				var Plain = new[] { Frame(0), Frame(1), Frame(2) };
				for (var I = 0; I < 3; I++) { Frame(I); if (aScreenshots != null) { Capture("outline-baseline-" + I + "-" + Native); } }
				
				foreach (var Kind in new[] { tKind.Voxel, tKind.Scene })
				{
					Profile(Kind);
					Invoke("settings-depth-outlines");
					Check(Enum.GetValues<tKind>().All(K => State.Settings.Profile(K).DepthOutlines == (K == Kind)), "Outline toggle affected another profile: " + Kind);
					if (aScreenshots != null) { Capture("outline-settings-" + Kind + "-" + Native); }
					
					for (var I = 0; I < 3; I++)
					{
						var Pixels = Frame(I);
						var Enabled = (I == 0 ? tKind.Voxel : tKind.Scene) == Kind;
						Check(Pixels.SequenceEqual(Plain[I]) != Enabled, "Wrong document outline effect: " + Kind + "/" + I);
						Check((State.Editor.RenderEnv.DepthOutlineThreshold > 0) == Enabled, "Wrong outline threshold in document " + I);
						EqualBackend(Kind + "-document-" + I, Pixels, true);
						if (aScreenshots != null && Enabled) { Capture("outline-document-" + I + "-" + Native); }
					}
					
					Profile(Kind);
					Invoke("settings-depth-outlines");
					for (var I = 0; I < 3; I++) { Check(Frame(I).SequenceEqual(Plain[I]), "Turning outlines off failed to restore document " + I); }
				}
				
				foreach (var Kind in new[] { tKind.Thumbnails, tKind.Preview })
				{
					var Cache = Kind == tKind.Thumbnails ? State.Thumbnails : State.Previews;
					var Other = Kind == tKind.Thumbnails ? State.Previews : State.Thumbnails;
					Profile(Kind);
					var OtherImage = Other.GetFileForValidation(aContext.Renderer, ItemPath);
					var OtherPixels = OtherImage.ReadPixelsForValidation().ToArray();
					var OtherBuilds = Other.FileBuilds;
					
					foreach (var Zoom in new[] { mVoxelZoom.tZoomMode.Pixel, mVoxelZoom.tZoomMode.Voxel })
					{
						if (State.Settings.Profile(Kind).ZoomMode != Zoom) { Invoke("settings-zoom"); }
						var Paths = new[] { ItemPath, GroupPath, ScenePath };
						var Images = Paths.Select(Path => Cache.GetFileForValidation(aContext.Renderer, Path)).ToArray();
						var Off = Images.Select(Image => Image.ReadPixelsForValidation().ToArray()).ToArray();
						var CurrentOff = Cache.GetCurrent(aContext.Renderer, Voxels, 0).ReadPixelsForValidation().ToArray();
						Invoke("settings-depth-outlines");
						Check(Enum.GetValues<tKind>().All(K => State.Settings.Profile(K).DepthOutlines == (K == Kind)), "Image outline toggle affected another profile: " + Kind);
						if (aScreenshots != null) { Capture("outline-settings-" + Kind + "-" + Native); }
						
						for (var I = 0; I < Paths.Length; I++)
						{
							var Image = Cache.GetFileForValidation(aContext.Renderer, Paths[I]);
							Check(ReferenceEquals(Image, Images[I]) && Image.Error == null, "Outline refresh replaced or failed a cached image.");
							var On = Image.ReadPixelsForValidation().ToArray();
							Check(!On.SequenceEqual(Off[I]), "Outlines did not change a file image: " + Kind + "/" + Zoom + "/" + I);
							EqualBackend(Kind + "-" + Zoom + "-file-" + I, On);
						}
						
						var Current = Cache.GetCurrent(aContext.Renderer, Voxels, 0);
						Check(!CurrentOff.SequenceEqual(Current.ReadPixelsForValidation()), "Outlines did not refresh the current model image.");
						Check(Other.FileBuilds == OtherBuilds && ReferenceEquals(OtherImage, Other.PeekFile(ItemPath)) && OtherPixels.SequenceEqual(OtherImage.ReadPixelsForValidation()), "Outline settings invalidated the other image cache.");
						EqualBackend(Kind + "-" + Zoom + "-current", Current.ReadPixelsForValidation());
						Invoke("settings-depth-outlines");
						for (var I = 0; I < Paths.Length; I++) { Check(Cache.GetFileForValidation(aContext.Renderer, Paths[I]).ReadPixelsForValidation().SequenceEqual(Off[I]), "Turning outlines off failed to restore a cached image."); }
						Check(Cache.GetCurrent(aContext.Renderer, Voxels, 0).ReadPixelsForValidation().SequenceEqual(CurrentOff), "Turning outlines off failed to restore the current image.");
					}
					
					// Exercise outlines on smoothed sources and the existing lit render path.
					Invoke("settings-shadow-Hard");
					var Smooth = CloneVoxels(Voxels);
					CustomColors(Smooth).Smoothing = true;
					var SmoothOff = Cache.GetCurrent(aContext.Renderer, Smooth, 0).ReadPixelsForValidation().ToArray();
					Invoke("settings-depth-outlines");
					var SmoothOn = Cache.GetCurrent(aContext.Renderer, Smooth, 0).ReadPixelsForValidation();
					Check(!SmoothOff.SequenceEqual(SmoothOn) && SmoothOn.Zip(SmoothOff).All(Pair => (tNat32)Pair.First <= (tNat32)Pair.Second), "Smoothed image outlines must only darken the rendered image.");
					EqualBackend(Kind + "-smooth", SmoothOn);
					var Empty = Cache.GetCurrent(aContext.Renderer, mVoxelSprite.Create(32), 0);
					Check(Empty.Empty && Empty.ReadPixelsForValidation().All(P => P == mVoxelThumbnails.cBackground), "Empty outlined preview retained geometry.");
					Invoke("settings-depth-outlines");
				}
				
				Check(State.Documents.All(Document => Document.Editor.Revision == 0 && Document.History.Index == 0), "Outline settings modified document history.");
				Check(!Native || State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer && State.RendererError.Length == 0, "Outline settings caused GPU fallback.");
				
				using var Production = new mVoxelThumbnails.tCache();
				Production.UseGpu(Native);
				Production.Configure(new(Path.Combine(AppContext.BaseDirectory, "Patterns4_6x9.txt"), mVoxelZoom.tZoomMode.Pixel, tShadowMode.Off, true));
				var ProductionCurrent = Production.GetCurrent(aContext.Renderer, Voxels, 0);
				var ProductionFile = Production.GetFileForValidation(aContext.Renderer, ScenePath);
				Check(!Native || Production.Statistics is { ValidationReadBytes: 0, MetadataReadBytes: 0 } && Production.WorkerStatistics is { ValidationReadBytes: 0, MetadataReadBytes: 0 } && Production.BufferCopyBytes == 0 && ProductionCurrent.Pixels.Length == 0 && ProductionFile.Pixels.Length == 0, "Production outline previews violated GPU transfer rules.");
				
				void Capture(tText Name)
				{
					Directory.CreateDirectory(aScreenshots!);
					SDL.GetCurrentRenderOutputSize(aContext.Renderer, out var W, out var H);
					var Target = SDL.CreateTexture(aContext.Renderer, SDL.PixelFormat.ARGB8888, SDL.TextureAccess.Target, W, H);
					
					try
					{
						Check(Target != IntPtr.Zero && SDL.SetRenderTarget(aContext.Renderer, Target), "Cannot create outline screenshot target.");
						SDL.SetRenderScale(aContext.Renderer, aContext.Scale, aContext.Scale);
						Draw();
						var Surface = SDL.RenderReadPixels(aContext.Renderer, null);
						
						try { Check(Surface != IntPtr.Zero && SDL.SaveBMP(Surface, Path.Combine(aScreenshots!, Name + ".bmp")), "Outline screenshot failed."); }
						finally { if (Surface != IntPtr.Zero) { SDL.DestroySurface(Surface); } }
					}
					finally { SDL.SetRenderTarget(aContext.Renderer, IntPtr.Zero); SDL.DestroyTexture(Target); }
				}
			}
		}
		finally { SDL.SetWindowSize(aContext.Window, Width, Height); Directory.Delete(Folder, true); }
		
		return Checks;
		void Check(tBool Value, tText Message) { if (!Value) { throw new Exception(Message); } Checks++; }
	}
}