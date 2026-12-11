using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mV3;
using static mVoxelRenderer;
using static mVoxelEditorWin;
using static mVoxelDisplaySettings;

internal static class ReportedSettingsChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext, tText? aScreenshots)
	{
		var Checks = 0;
		void Check(tBool Value, tText Message) { if (!Value) { throw new Exception(Message); } Checks++; }
		var Folder = Path.Combine(Path.GetTempPath(), "VoxelDisplayProfiles-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);
		var Expected = new Dictionary<tText, tInt32[]>();
		
		try
		{
			var Voxels = mVoxelSprite.Create(16);
			for (var Z = 1; Z < 7; Z++) { for (var Y = 1; Y < 8; Y++) { for (var X = 1; X < 8; X++) { if (Z < 3 || X < 3 || Z == 6) { Voxels[X,Y,Z] = RGB(4,2,1); } } } }
			var ItemPath = Path.Combine(Folder,"cube_Item.van");
			mVoxelSprite.Save(ItemPath,Voxels);
			var GroupPath = Path.Combine(Folder,"assembly_Group.vgrp");
			mVoxelEnvironment.Save(GroupPath,new() { Assets = ["cube"], Instances = [new(),new() { Position = [12,0,0],Rotation = 1 }] });
			
			foreach (var Native in new[] { false, true })
			{
				Console.WriteLine("Separate display profiles: " + (Native ? "GPU" : "Software"));
				using var State = new tWindowState { ActiveDocument = -1, Editor = mVoxelEditor.Create(V2(720,640),1), UIRenderer = aContext.Renderer, ShowAssets = true };
				State.File.AssetsDirectory = Folder;
				if (Native) { ToggleRenderer(State); }
				mVoxelDocuments.Add(State,CloneVoxels(Voxels),null);
				State.Editor.ViewCenter = V3(3,4,5);
				State.Editor.Revision = 5;
				mVoxelDocuments.Add(State,mVoxelSprite.Create(1),null,new() { Data = new() { Assets = ["cube"], Instances = [new() { Position = [8,16,0] }] }, Center = V3(1,2,3), NeedsFit = false, Selected = 0 });
				State.Scene!.Selection.Add(0);
				State.Editor.Revision = 7;
				mVoxelDocuments.Add(State,mVoxelSprite.Create(1),GroupPath,new() { Data = mVoxelEnvironment.Load(GroupPath), NeedsFit = false });
				void Draw() { mVoxelEditorUI.Draw(State,aContext,mUIInput.tSnapshot.Empty);NativeCapture.Read(State); }
				void Invoke(tText Id) { aContext.QueueUIAutomationRequest(new(new(Id),mUIAutomationShared.tAction.Invoke,null));Draw();Draw(); }
				void Profile(tKind Kind) { Invoke("tab-settings");Invoke("settings-profile-"+Kind); }
				
				void Pixels(tText Key, tInt32[] Data)
				{
					Check(Data.Any(a => a != mVoxelThumbnails.cBackground),"A configured preview is blank: "+Key);
					
					if (Native) { Check(Expected[Key].SequenceEqual(Data),"Software/GPU configured preview differs: "+Key); }
					else { Expected[Key] = Data; }
				}
				
				Draw();
				var Scene = State.Documents[1].Scene!;
				var Center = Scene.Center;
				var FirstCenter = State.Documents[0].Editor.ViewCenter;
				var Model = State.Documents[0].Editor.TargetBlock;
				var Instances = mVoxelEnvironmentJNI.Format(Scene.Data);
				Profile(tKind.Voxel);
				Check(Enum.GetValues<tKind>().All(a => aContext.State.ElementRectsPrev.ContainsKey(new("settings-profile-"+a))),"A requested display profile is missing.");
				Invoke("settings-shadow-Off");
				Invoke("settings-zoom");
				Invoke("settings-pattern-Patterns1_2x5.txt");
				Check(State.Documents[0].Editor.ZoomMode == mVoxelZoom.tZoomMode.Voxel && State.Documents[0].Editor.Shadow.Mode == tShadowMode.Off && State.Documents[0].Editor.RenderEnv.PatternFileWatcher.File.Name == "Patterns1_2x5.txt","Voxel profile did not update the open voxel tab.");
				Check(State.Documents.Skip(1).All(a => a.Editor.ZoomMode == mVoxelZoom.tZoomMode.Pixel && a.Scene!.ShadowMode == tShadowMode.Soft && a.Editor.RenderEnv.PatternFileWatcher.File.Name == "Patterns4_6x9.txt"),"Voxel settings leaked into scenes/groups.");
				Profile(tKind.Scene);
				Invoke("settings-shadow-Hard");
				Invoke("settings-zoom");
				Invoke("settings-pattern-Patterns2_3x7.txt");
				Check(State.Documents.Skip(1).All(a => a.Editor.ZoomMode == mVoxelZoom.tZoomMode.Voxel && a.Scene!.ShadowMode == tShadowMode.Hard && a.Editor.RenderEnv.PatternFileWatcher.File.Name == "Patterns2_3x7.txt"),"Scene/group profile did not update all matching open tabs.");
				Check(State.Documents[0].Editor.RenderEnv.PatternFileWatcher.File.Name == "Patterns1_2x5.txt" && State.Documents[0].Editor.Shadow.Mode == tShadowMode.Off,"Scene settings leaked into the voxel editor.");
				Check(State.Documents[0].Editor.Revision == 5 && State.Documents[1].Editor.Revision == 7 && State.Documents.All(a => a.History.Index == 0),"Display profiles changed history/revisions.");
				Check(ReferenceEquals(Model,State.Documents[0].Editor.TargetBlock) && Scene.Center == Center && State.Documents[0].Editor.ViewCenter == FirstCenter && Scene.Selected == 0 && mVoxelEnvironmentJNI.Format(Scene.Data) == Instances,"Display profiles moved content, centers or selection.");
				var Thumb = State.Thumbnails.GetFileForValidation(aContext.Renderer,ItemPath);
				var Preview = State.Previews.GetFileForValidation(aContext.Renderer,ItemPath);
				var InitialThumb = Thumb.ReadPixelsForValidation().ToArray();
				var InitialPreview = Preview.ReadPixelsForValidation().ToArray();
				var PreviewBuilds = State.Previews.FileBuilds;
				Profile(tKind.Thumbnails);
				Invoke("settings-shadow-Hard");
				Invoke("settings-zoom");
				Invoke("settings-pattern-Patterns2_3x7.txt");
				var ThumbPixels = State.Thumbnails.GetFileForValidation(aContext.Renderer,ItemPath).ReadPixelsForValidation().ToArray();
				Check(ReferenceEquals(Thumb,State.Thumbnails.PeekFile(ItemPath)) && !InitialThumb.SequenceEqual(ThumbPixels),"Thumbnail settings did not redraw the stable thumbnail entry.");
				Check(ReferenceEquals(Preview,State.Previews.PeekFile(ItemPath)) && State.Previews.FileBuilds == PreviewBuilds && InitialPreview.SequenceEqual(Preview.ReadPixelsForValidation()),"Thumbnail profile invalidated the large preview.");
				Pixels("thumbnail",ThumbPixels);
				Pixels("thumbnail-group",State.Thumbnails.GetFileForValidation(aContext.Renderer,GroupPath).ReadPixelsForValidation());
				var ThumbBuilds = State.Thumbnails.FileBuilds;
				Profile(tKind.Preview);
				Invoke("settings-shadow-Soft");
				Invoke("settings-pattern-Patterns3_4x7.txt");
				var PreviewPixels = State.Previews.GetFileForValidation(aContext.Renderer,ItemPath).ReadPixelsForValidation().ToArray();
				Check(ReferenceEquals(Preview,State.Previews.PeekFile(ItemPath)) && !InitialPreview.SequenceEqual(PreviewPixels),"Preview settings did not redraw the large preview.");
				Check(State.Thumbnails.FileBuilds == ThumbBuilds && ThumbPixels.SequenceEqual(Thumb.ReadPixelsForValidation()),"Preview profile invalidated thumbnails.");
				Pixels("preview",PreviewPixels);
				Pixels("preview-group",State.Previews.GetFileForValidation(aContext.Renderer,GroupPath).ReadPixelsForValidation());
				Profile(tKind.Preview);
				Invoke("settings-zoom");
				Pixels("preview-voxel",State.Previews.GetCurrent(aContext.Renderer,Voxels,0).ReadPixelsForValidation());
				var Smooth = CloneVoxels(Voxels);
				CustomColors(Smooth).Smoothing = true;
				Pixels("preview-smooth-voxel",State.Previews.GetCurrent(aContext.Renderer,Smooth,0).ReadPixelsForValidation());
				Pixels("thumbnail-smooth-voxel",State.Thumbnails.GetCurrent(aContext.Renderer,Smooth,0).ReadPixelsForValidation());
				Invoke("settings-zoom");
				Pixels("preview-smooth-pixel",State.Previews.GetCurrent(aContext.Renderer,Smooth,0).ReadPixelsForValidation());
				var Empty = State.Previews.GetCurrent(aContext.Renderer,mVoxelSprite.Create(16),0);
				Check(Empty.Empty && Empty.ReadPixelsForValidation().All(a => a == mVoxelThumbnails.cBackground),"A configured empty preview retained old geometry.");
				if (aScreenshots != null) { Capture("display-profiles-"+Native); }
				
				using (var Cache = new mVoxelThumbnails.tCache())
				using (var Started = new ManualResetEventSlim())
				using (var Release = new ManualResetEventSlim())
				{
					Cache.UseGpu(Native);
					var Loads = 0;
					Cache.BeforeLoadForValidation = _ => { if (Interlocked.Increment(ref Loads) == 1) { Started.Set();if (!Release.Wait(TimeSpan.FromSeconds(10))) { throw new TimeoutException("Profile race gate timed out."); } } };
					var Pending = Cache.GetFile(aContext.Renderer,ItemPath);
					
					try
					{
						Check(Started.Wait(TimeSpan.FromSeconds(5)),"Thumbnail job did not start.");
						Cache.Configure(State.Settings.Thumbnails.Snapshot(AppContext.BaseDirectory));
						Cache.GetFile(aContext.Renderer,ItemPath);
					}
					finally { Release.Set(); }
					
					var Fresh = Cache.GetFileForValidation(aContext.Renderer,ItemPath);
					var Current = Cache.GetCurrent(aContext.Renderer,Voxels,0);
					Check(!Native || Cache.Statistics is { ValidationReadBytes: 0, MetadataReadBytes: 0 } && Cache.WorkerStatistics is { ValidationReadBytes: 0, MetadataReadBytes: 0 } && Cache.BufferCopyBytes == 0 && Current.Pixels.Length == 0 && Fresh.Pixels.Length == 0,"Configured production previews violated GPU transfer rules.");
					Check(ReferenceEquals(Pending,Fresh) && ThumbPixels.SequenceEqual(Fresh.ReadPixelsForValidation()),"An old in-flight thumbnail job overwrote the selected profile.");
				}
				
				mVoxelDocuments.Add(State,mVoxelSprite.Create(16),null);
				Draw();
				Check(State.Editor.ZoomMode == mVoxelZoom.tZoomMode.Voxel && State.Editor.Shadow.Mode == tShadowMode.Off && State.Editor.RenderEnv.PatternFileWatcher.File.Name == "Patterns1_2x5.txt","A new voxel tab ignored its profile.");
				mVoxelDocuments.Add(State,mVoxelSprite.Create(1),null,new());
				Draw();
				Check(State.Scene!.ShadowMode == tShadowMode.Hard && State.Editor.ZoomMode == mVoxelZoom.tZoomMode.Voxel && State.Editor.RenderEnv.PatternFileWatcher.File.Name == "Patterns2_3x7.txt","A new scene ignored its profile.");
				Check(!Native || State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer && State.RendererError.Length == 0,"Display profiles caused GPU fallback.");
				
				void Capture(tText Name)
				{
					Directory.CreateDirectory(aScreenshots!);
					SDL.GetCurrentRenderOutputSize(aContext.Renderer,out var W,out var H);
					var Target = SDL.CreateTexture(aContext.Renderer,SDL.PixelFormat.ARGB8888,SDL.TextureAccess.Target,W,H);
					
					try { SDL.SetRenderTarget(aContext.Renderer,Target);SDL.SetRenderScale(aContext.Renderer,aContext.Scale,aContext.Scale);Draw();var Surface = SDL.RenderReadPixels(aContext.Renderer,null);try { Check(Surface!=IntPtr.Zero && SDL.SaveBMP(Surface,Path.Combine(aScreenshots!,Name+".bmp")),"Profile screenshot failed."); }finally { if(Surface!=IntPtr.Zero){SDL.DestroySurface(Surface);} } }
					finally { SDL.SetRenderTarget(aContext.Renderer,IntPtr.Zero);SDL.SetRenderScale(aContext.Renderer,aContext.Scale,aContext.Scale);SDL.DestroyTexture(Target); }
				}
			}
		}
		finally { Directory.Delete(Folder,true); }
		
		return Checks;
	}
}