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

internal static class AnimationChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext, tText? aScreenshots)
	{
		var Checks = 0;
		void Check(tBool aValue, tText aMessage) { if (!aValue) { throw new Exception(aMessage); } Checks++; }
		var Folder = Path.Combine(Path.GetTempPath(), "VoxelAnimationUI-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);
		SDL.GetWindowSize(aContext.Window, out var Width, out var Height);
		SDL.SetWindowSize(aContext.Window, (tInt32)(1600 * aContext.Scale), (tInt32)(900 * aContext.Scale));
		tInt32[]? ExpectedGhosts = null;
		
		tColor[,,] Frame(tInt32 aX)
		{
			var V = mVoxelSprite.Create(8);
			
			for (var X = aX; X < aX + 2; X++)
			for (var Y = 2; Y < 5; Y++)
			for (var Z = 2; Z < 6; Z++) { V[X, Y, Z] = RGB(4, 4, 4); }
			
			return V;
		}
		
		mVoxelAnimation.tClip Clip()
		{
			var C = mVoxelAnimation.Create(Frame(1));
			C.Origin = new(V3(-4, 2, 7), false);
			C.Frames.Add(new() { Voxels = Frame(4), Reference = 1 });
			C.Frames.Add(new() { Voxels = Frame(2), Reference = 2 });
			return C;
		}
		
		try
		{
			foreach (var Native in new[] { false, true })
			{
				Console.WriteLine("VAN timeline/onion/scene checks: " + (Native ? "GPU" : "Software"));
				var PathName = Path.Combine(Folder, "anim_Test.van");
				mVoxelAnimation.Save(PathName, Clip());
				using var State = new tWindowState { ActiveDocument = -1, Editor = mVoxelEditor.Create(V2(720, 640), 1), UIRenderer = aContext.Renderer, ShowAssets = false };
				State.File.AssetsDirectory = Folder;
				InitializeRenderer(State, Native ? [] : ["--renderer=software"]);
				mVoxelEditorFiles.OpenPath(State, PathName);
				State.Editor.RenderEnv._SetScale(4)._Update();
				
				void Draw()
				{
					var Gpu = State.Editor.RenderEnv.Renderer as mGpuResidentRenderer.tRenderer;
					var Reads = Gpu?.BufferReadBytes ?? 0;
					var Picks = Gpu?.Statistics.PickReadBytes ?? 0;
					mVoxelEditorUI.Draw(State, aContext, mUIInput.tSnapshot.Empty);
					if (Gpu != null) { Check(Gpu.BufferReadBytes - Reads == Gpu.Statistics.PickReadBytes - Picks && Gpu.Statistics.MetadataReadBytes == 0 && Gpu.BufferCopyBytes == 0, "Animation rendering read back or copied GPU data."); }
					NativeCapture.Read(State);
				}
				
				void FieldKey(tText aId, SDL.Keycode aKey)
				{
					aContext.QueueUIAutomationRequest(new(new(aId), mUIAutomationShared.tAction.Focus, null));
					Draw();
					var Event = new SDL.Event { Type = (tNat32)SDL.EventType.KeyDown };
					Event.Key.Key = aKey;
					State.Events.Enqueue(Event);
					Draw();
				}

				void Invoke(tText aId) { aContext.QueueUIAutomationRequest(new(new(aId), mUIAutomationShared.tAction.Invoke, null)); Draw(); Draw(); }
				Draw();
				mVoxelNavigation.Frame(State, true);
				State.Editor.Zoom = 8;
				Draw();
				Check(State.Animation is { Clip.Frames.Count: 3 } && State.File.Error.Length == 0, "Opening .van did not create an animation document.");
				Check(aContext.State.ElementRectsPrev.ContainsKey(new("animation-frame-1")) && aContext.State.ElementRectsPrev.ContainsKey(new("animation-play")), "The animation timeline is missing.");
				SDL.GetWindowSize(aContext.Window, out var WideWidth, out var WideHeight);
				SDL.SetWindowSize(aContext.Window, (tInt32)(800 * aContext.Scale), WideHeight);
				Draw();
				Draw();
				var Timeline = aContext.State.ElementRectsPrev[new("animation-timeline")];
				
				foreach (var Id in new[] { "animation-play", "animation-onion", "animation-apply-fps", "animation-apply-reference", "animation-frame-1" })
				{
					var Rect = aContext.State.ElementRectsPrev[new(Id)];
					Check(Rect.Pos.X + Rect.Size.X <= Timeline.Pos.X + Timeline.Size.X && Rect.Pos.Y + Rect.Size.Y <= Timeline.Pos.Y + Timeline.Size.Y, "A timeline control is clipped in a narrow window: " + Id);
				}

				SDL.SetWindowSize(aContext.Window, WideWidth, WideHeight);
				Draw();
				Draw();
				Invoke("animation-frame-1");
				Check(State.Animation!.Index == 1 && State.History.Index == 0 && !mVoxelEditorFiles.IsDirty(State), "Selecting a frame modified document history.");
				State.Animation.Onion = 0;
				Draw();
				var Plain = State.Pixels.ToArray();
				var Depth = State.Editor.Canvas.Deep.Cast<tInt16>().ToArray();
				var Color = State.Editor.Canvas.Color.Cast<tColor>().ToArray();
				State.Animation.Onion = 2;
				Draw();
				Check(!Plain.SequenceEqual(State.Pixels), "Onion skin did not render neighbouring frames.");
				Check(Depth.SequenceEqual(State.Editor.Canvas.Deep.Cast<tInt16>()) && Color.SequenceEqual(State.Editor.Canvas.Color.Cast<tColor>()), "Onion skin modified model depth or picking data.");
				if (Native) { Check(ExpectedGhosts!.SequenceEqual(State.Pixels), "Software/GPU onion composites differ."); } else { ExpectedGhosts = State.Pixels.ToArray(); }
				Check(mVoxelAnimationEditor.Ghosts(State).Length == 2 && mVoxelAnimationEditor.Ghosts(State).Select(R => R.Tint).Distinct().Count() == 2, "Previous and next frames need separate onion colours.");
				
				if (aScreenshots != null)
				{
					Directory.CreateDirectory(aScreenshots);
					SDL.GetCurrentRenderOutputSize(aContext.Renderer, out var W, out var H);
					var Target = SDL.CreateTexture(aContext.Renderer, SDL.PixelFormat.ARGB8888, SDL.TextureAccess.Target, W, H);
					
					try
					{
						SDL.SetRenderTarget(aContext.Renderer, Target);
						SDL.SetRenderScale(aContext.Renderer, aContext.Scale, aContext.Scale);
						Draw();
						var Image = SDL.RenderReadPixels(aContext.Renderer, null);
						
						try { Check(Image != IntPtr.Zero && SDL.SaveBMP(Image, Path.Combine(aScreenshots, Native ? "animation-gpu.bmp" : "animation-software.bmp")), "Animation screenshot failed."); }
						finally { if (Image != IntPtr.Zero) { SDL.DestroySurface(Image); } }
					}
					finally { SDL.SetRenderTarget(aContext.Renderer, IntPtr.Zero); SDL.DestroyTexture(Target); }
				}
				
				mVoxelAnimationEditor.Select(State, 0);
				State.Animation!.Playing = true;
				State.Animation.StartFrame = 0;
				State.Animation.Started = State.Clock.Elapsed.TotalSeconds - .21;
				mVoxelAnimationEditor.Tick(State);
				Check(State.Animation.Index == 1 && State.History.Index == 0 && !mVoxelEditorFiles.IsDirty(State), "Editor playback did not advance without changing document history.");
				mVoxelAnimationEditor.Input(State, mUIInput.tSnapshot.Empty with { KeysPressed = [SDL.Keycode.Escape] }, null);
				Check(!State.Animation.Playing, "Escape must pause animation playback.");
				var Navigation = mUIInput.tSnapshot.Empty with { KeysDown = [SDL.Keycode.LAlt], KeysPressed = [SDL.Keycode.Right] };
				mVoxelAnimationEditor.Input(State, Navigation, new("animation-fps"));
				Check(State.Animation.Index == 1, "Frame shortcuts intercepted focused text input.");
				mVoxelAnimationEditor.Input(State, Navigation, null);
				Check(State.Animation.Index == 2 && State.History.Index == 0, "Alt+Right did not navigate frames without editing history.");
				mVoxelAnimationEditor.Select(State, 1);
				State.Animation.Fps = "999";
				FieldKey("animation-fps", SDL.Keycode.Escape);
				Check(State.Animation.Fps == "5" && State.History.Index == 0, "Escape did not discard the pending frame rate.");
				State.Animation.Fps = "12.5";
				FieldKey("animation-fps", SDL.Keycode.KpEnter);
				Check(State.Animation.Clip.FramesPerSecond == 12.5f && State.History.Index == 1, "FPS changes were not undoable.");
				mVoxelHistory.Step(State);
				Check(State.Animation!.Clip.FramesPerSecond == 5, "Undo lost the previous FPS.");
				mVoxelHistory.Step(State, true);
				Check(State.Animation!.Clip.FramesPerSecond == 12.5f, "Redo lost the new FPS.");
				Invoke("animation-mode");
				Check(State.Animation!.Clip.Mode == mVoxelAnimation.tMode.Bouncing, "Playback mode did not cycle.");
				Check(mVoxelEditorCommands.IsTextField(new("animation-fps")) && mVoxelEditorCommands.IsTextField(new("animation-reference")), "Timeline text input must take priority over editing shortcuts.");
				mVoxelHistory.Begin(State);
				State.Editor.TargetBlock[0, 0, 0] = RGB(4, 0, 0);
				mVoxelHistory.Commit(State);
				mVoxelAnimationEditor.Select(State, 2);
				mVoxelAnimationEditor.Select(State, 1);
				Check(State.Editor.TargetBlock[0, 0, 0] == RGB(4, 0, 0), "Frame navigation lost voxel edits.");
				mVoxelHistory.Step(State);
				Check(State.Editor.TargetBlock[0, 0, 0].IsEmpty(), "Undo did not restore the edited frame.");
				mVoxelHistory.Step(State, true);
				Check(State.Editor.TargetBlock[0, 0, 0] == RGB(4, 0, 0), "Redo did not restore the frame edit.");
				Invoke("animation-duplicate");
				Check(State.Animation!.Clip.Frames.Count == 4 && State.Animation.Index == 2 && State.Editor.TargetBlock[0, 0, 0] == RGB(4, 0, 0), "Duplicating a frame lost its content.");
				mVoxelHistory.Step(State);
				Check(State.Animation!.Clip.Frames.Count == 3, "Undo did not remove the duplicated frame.");
				mVoxelHistory.Step(State, true);
				Invoke("animation-delete");
				Check(State.Animation!.Clip.Frames.Count == 3 && State.Animation.Clip.Frames.Select((F, I) => F.Reference <= I).All(V => V), "Frame deletion left invalid backward references.");
				mVoxelEditorFiles.Save(State, aContext);
				Check(State.File.Dialog == mVoxelEditorFiles.tDialog.None && State.File.Error.Length == 0 && !mVoxelEditorFiles.IsDirty(State) && mVoxelAnimation.Load(PathName).FramesPerSecond == 12.5f, "Saving the animation failed.");
				Check(mVoxelAnimation.Load(PathName).Origin == new mVoxelAnimation.tOrigin(V3(-4, 2, 7), false), "Editor history or saving discarded the axis origin.");
				mVoxelDocuments.Add(State, mVoxelSprite.Create(8), null);
				mVoxelDocuments.Activate(State, 0);
				Check(State.Animation is { Clip.Frames.Count: 3 } && State.Animation.Clip.FramesPerSecond == 12.5f, "Switching documents lost the timeline state.");
				mVoxelQuadView.Toggle(State);
				Draw();
				mVoxelAnimationEditor.Select(State, 0);
				Draw();
				Check(State.QuadView.Initialized && ReferenceEquals(State.Editor.TargetBlock, State.Animation!.Clip.Frames[0].Voxels), "Quad views retained the wrong animation frame.");
				mVoxelQuadView.Toggle(State);
				mVoxelAnimationEditor.Select(State, 1);
				
				using (var Screenshot = new System.Drawing.Bitmap(1, 1))
				using (var Capture = mVoxelBugReports.CaptureState(State, aContext, Screenshot))
				{
					var Document = Capture.State.GetProperty("documents")[0];
					var Restored = mVoxelAnimation.Decode(Capture.Files[Document.GetProperty("snapshot").GetString()!]);
					Check(Restored.Frames.Count == 3 && Restored.FramesPerSecond == 12.5f && Document.GetProperty("animation").GetProperty("frame").GetInt32() == 1, "Bugreports lost animation frames or timeline settings.");
				}
				
				mVoxelDocuments.Activate(State, 1);
				var StaticPath = Path.Combine(Folder, "static_Model.van");
				mVoxelSprite.Save(StaticPath, State.Editor.TargetBlock);
				State.File.Path = StaticPath;
				Invoke("animation-create");
				Check(State.Animation is { Clip.Frames.Count: 1, Clip.Mode: mVoxelAnimation.tMode.Loop } && State.History.Index == 1, "Converting a model did not create an undoable animation.");
				mVoxelHistory.Step(State);
				Check(State.Animation == null, "Undo conversion did not restore the static model.");
				mVoxelHistory.Step(State, true);
				mVoxelEditorFiles.Save(State, aContext);
				Check(State.File.Dialog == mVoxelEditorFiles.tDialog.None && State.File.Path == StaticPath && mVoxelAnimation.Load(StaticPath).Frames.Count == 1, "Adding animation controls must keep the existing single-frame .van path.");
				mVoxelEditorFiles.Cancel(State);
				mVoxelEditorFiles.Request(State, aContext, mVoxelEditorFiles.tAction.New);
				Invoke("file-new-animation");
				State.File.NewEdge = "8";
				mVoxelEditorFiles.New(State);
				Check(State.Animation is { Clip.Frames.Count: 1, Clip.FramesPerSecond: 5 } && State.File.Path == null, "New animation did not start at 5 FPS.");
				var CompactPath = Path.Combine(Folder, "compact_Model.van");
				mVoxelSprite.Save(CompactPath, Frame(1));
				mVoxelEditorFiles.OpenPath(State, CompactPath);
				Draw();
				Check(mVoxelAnimationEditor.Height(State) == 0 && !aContext.State.ElementRectsPrev.ContainsKey(new("animation-play")), "Single-frame models should open with compact controls.");
				Invoke("animation-create");
				Check(mVoxelAnimationEditor.Height(State) > 0 && State.History.Index == 0 && !mVoxelEditorFiles.IsDirty(State), "Showing a single-frame timeline changed document history.");
				var ScenePath = Path.Combine(Folder, "move_Moving.van");
				mVoxelAnimation.Save(ScenePath, Clip());
				mVoxelDocuments.Add(State, mVoxelSprite.Create(1), null, new() { Data = new() { Assets = ["move", "compact"], Instances = [new() { Position = [-4, -4, -4] }] }, NeedsFit = false, Zoom = 2, ShowAll = true, ShadowMode = tShadowMode.Off }, Folder);
				Check(mVoxelSceneEditor.AssetBounds(State.Scene!.Linked["compact"], 0) == (V3(1, 2, 2), V3(3, 5, 6)), "Single-frame VAN assets lost their occupied bounds.");
				State.Editor.RenderEnv._SetScale(1)._Update();
				
				void SceneFrame(tReal64 aTime)
				{
					State.Scene!.LastScan = State.Clock.ElapsedMilliseconds;
					var Gpu = State.Editor.RenderEnv.Renderer as mGpuResidentRenderer.tRenderer;
					var Reads = Gpu?.BufferReadBytes ?? 0;
					var Picks = Gpu?.Statistics.PickReadBytes ?? 0;
					RenderFrame(State, aContext, V2(320, 240), aTime);
					if (Gpu != null) { Check(Gpu.BufferReadBytes - Reads == Gpu.Statistics.PickReadBytes - Picks && Gpu.Statistics.MetadataReadBytes == 0 && Gpu.BufferCopyBytes == 0, "Animated scenes read back or copied GPU data."); }
					NativeCapture.Read(State);
				}
				
				SceneFrame(0);
				var First = State.Pixels.ToArray();
				SceneFrame(.21);
				Check(!First.SequenceEqual(State.Pixels) && State.Scene!.Linked["move"].FrameIndex == 1, "Scene instances did not animate at 5 FPS.");
				var Uploaded = (State.Editor.RenderEnv.Renderer as mGpuResidentRenderer.tRenderer)?.Statistics.VoxelUploadBytes ?? 0;
				SceneFrame(.61);
				Check(First.SequenceEqual(State.Pixels) && State.History.Index == 0 && State.Editor.Revision == 0, "Scene playback changed history or failed to loop.");
				if (Native) { Check(((mGpuResidentRenderer.tRenderer)State.Editor.RenderEnv.Renderer!).Statistics.VoxelUploadBytes == Uploaded, "Replaying a cached frame uploaded its voxels again."); }
				State.Scene!.Linked["move"].Animation!.Mode = mVoxelAnimation.tMode.Collection;
				State.Scene.Data.Instances[0].Frame = 1;
				SceneFrame(10);
				Check(ReferenceEquals(mVoxelSceneEditor.FullAsset(State.Scene, State.Scene.Data.Instances[0])!.Voxels, State.Scene.Linked["move"].Animation!.Frames[1].Voxels), "Collection instances did not retain their explicitly selected frame.");
				Check(mVoxelEnvironmentJNI.Parse(mVoxelEnvironmentJNI.Format(State.Scene.Data), "collection").Instances[0].Frame == 1, "Scene files lost the collection frame.");
				
				using (var Screenshot = new System.Drawing.Bitmap(1, 1))
				using (var Capture = mVoxelBugReports.CaptureState(State, aContext, Screenshot))
				{
					var Prefix = $"documents/{State.ActiveDocument:000}/";
					Check(mVoxelAnimation.Decode(Capture.Files[Prefix + "move_Moving.van"]).Frames.Count == 3, "Scene bugreports lost animated asset dependencies.");
				}
			}
		}
		finally { SDL.SetWindowSize(aContext.Window, Width, Height); Directory.Delete(Folder, true); }
		
		return Checks;
	}
}