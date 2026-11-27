using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using static mV2;
using static mV3;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class ObjectRotationChecks
{
	private static tInt32 Composition(tWindowState aState)
	{
		var Env = aState.Editor.RenderEnv;
		Env.PointLighting = null;
		var Block = mVoxelSceneEditor.RenderBlock(aState.Scene!.Linked["rotate"], 0).Block;
		var View = ObjectView(Env, 22.5f)!.Value;
		var Rotated = Block;
		Rotated.View = View;
		var LocalEnv = Env;
		LocalEnv.Camera = View.Local;
		var A = CreateSprite(V2(257, 239));
		var B = CreateSprite(A.Size);
		var Off = CreateShadow(V2(), V2(), tShadowMode.Off);
		Env._DrawScene(A, Off, [(V3(), Rotated)]);
		LocalEnv._DrawScene(B, Off, [(V3(), Block)]);
		
		for (var X = 0; X < A.Size.X; X++) for (var Y = 0; Y < A.Size.Y; Y++)
		{
			if (A.Color[X, Y] != B.Color[X, Y] || !A.Color[X, Y].IsEmpty() && A.Deep[X, Y] != B.Deep[X, Y] + View.DepthOffset)
			{
				throw new Exception("An alternate perspective shifted its image center or scaled its depth values.");
			}
		}
		
		var C = CreateSprite(A.Size);
		var D = CreateSprite(A.Size);
		Env._DrawScene(B, Off, [(V3(1, -1, 0), Block)]);
		Env._DrawScene(C, Off, [(V3(), Rotated), (V3(1, -1, 0), Block)]);
		Env._DrawScene(D, Off, [(V3(1, -1, 0), Block), (V3(), Rotated)]);
		var Overlap = 0;
		
		for (var X = 0; X < A.Size.X; X++) for (var Y = 0; Y < A.Size.Y; Y++)
		{
			if (A.Color[X, Y].IsTransparent() || B.Color[X, Y].IsTransparent()) { continue; }
			if (!A.Color[X, Y].IsEmpty() && !B.Color[X, Y].IsEmpty()) { Overlap++; }
			
			if (C.Deep[X, Y] != Math.Min(A.Deep[X, Y], B.Deep[X, Y]) || C.Deep[X, Y] != D.Deep[X, Y])
			{
				throw new Exception("Depth composition across perspectives depends on draw order.");
			}
		}
		
		if (Overlap < 20) { throw new Exception("The rotation composition fixture has no overlapping geometry."); }
		return 3;
	}

	internal static unsafe tInt32 Run(mUIContext.tUIContext aContext)
	{
		var Checks = 0;
		var Folder = Path.Combine(Path.GetTempPath(), "VoxelObjectRotation-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);
		
		try
		{
			var Source = mVoxelSprite.Create(16);
			
			for (var X = 2; X < 11; X++) for (var Y = 3; Y < 8; Y++) for (var Z = 1; Z < 10; Z++)
			{
				if (X < 5 || Z < 4) { Source[X, Y, Z] = RGB(3, 2, 1); }
			}
			
			Source[6, 5, 5] = RGBA(1, 3, 4, true);
			mVoxelSprite.Save(Path.Combine(Folder, "rotate_Fixture.vxx"), Source);
			using var State = new tWindowState { Editor = mVoxelEditor.Create(V2(257, 239), 1), UIRenderer = aContext.Renderer, ShowAssets = false };
			State.File.AssetsDirectory = Folder;
			SetIsometricView(State);
			
			mVoxelDocuments.Add(
				State,
				mVoxelSprite.Create(1),
				Path.Combine(Folder, "rotation.venv"),
				new()
				{
					NeedsFit = false,
					Data = new() { Assets = ["rotate"], Instances = [new() { Position = [-6, -5, 3] }, new() { Position = [-1, -6, 5], Rotation = 1 }, new() { AssetIndex = -1, Position = [3, -10, 17], Light = new() { Color = [255, 100, 20], Brightness = 2 } }] },
				}
			);
			
			mVoxelSceneEditor.Reload(State);
			mVoxelSceneEditor.Select(State, 0);
			var Original = State.Scene!.Data.Instances[0].Position.ToArray();
			mVoxelSceneEditor.RotateView(State, 1);
			var Yaw = State.Scene.Data.Instances[0].Yaw;
			
			foreach (var Invalid in new[] { -1f, 360f, float.NaN, float.PositiveInfinity })
			{
				State.Scene.Data.Instances[0].Yaw = Invalid;
				var Rejected = false;
				try { mVoxelEnvironment.Validate(State.Scene.Data); } catch (InvalidDataException) { Rejected = true; }
				Check(Rejected, "Invalid yaw was accepted.");
			}
			
			State.Scene.Data.Instances[0].Yaw = Yaw;
			Check(Yaw > 0 && Original.SequenceEqual(State.Scene.Data.Instances[0].Position), "Perspective rotation moved the object's anchor.");
			Check(State.History.Index == 1, "Rotation did not create one undo entry.");
			mVoxelHistory.Step(State);
			Check(State.Scene.Data.Instances[0].Yaw == 0, "Undo lost rotation.");
			mVoxelHistory.Step(State, true);
			Check(State.Scene.Data.Instances[0].Yaw == Yaw, "Redo lost rotation.");
			var PathName = Path.Combine(Folder, "rotation.venv");
			mVoxelEnvironment.Save(PathName, State.Scene.Data);
			Check(mVoxelEnvironment.Load(PathName).Instances[0].Yaw == Yaw && State.Scene.Data.Instances[0].Copy().Yaw == Yaw, "Scene/copy roundtrip lost rotation.");
			mVoxelSceneEditor.CopySelection(State);
			Check(State.SceneClipboard!.Instances[0].Yaw == Yaw, "Clipboard copy lost object rotation.");
			var GroupRejected = false;
			try { mVoxelEnvironment.Save(Path.Combine(Folder, "rotation.vgrp"), State.Scene.Data); } catch (InvalidDataException) { GroupRejected = true; }
			Check(GroupRejected, "A scene-only rotation leaked into a voxel group.");
			State.File.Path = Path.Combine(Folder, "rotation.vgrp");
			Check(!mVoxelSceneEditor.CanRotateView(State), "Group editor exposes perspective rotation.");
			var BeforePaste = State.Scene.Data.Instances.Count;
			var HistoryBeforePaste = State.History.Index;
			mVoxelSceneEditor.Paste(State);
			Check(State.Scene.Data.Instances.Count == BeforePaste && State.History.Index == HistoryBeforePaste, "Pasting introduced unsupported rotation into a group.");
			State.File.Path = PathName;
			State.Scene.Selection.Add(1);
			Check(!mVoxelSceneEditor.CanRotateView(State), "Multiple selection exposes individual rotation.");
			mVoxelSceneEditor.Select(State, 0);
			State.Dock.Inspector = true;
			void DrawUI() => mVoxelEditorUI.Draw(State, aContext, mUIInput.tSnapshot.Empty);
			DrawUI();
			aContext.QueueUIAutomationRequest(new(new("scene-yaw-right"), mUIAutomationShared.tAction.Invoke, null));
			DrawUI();
			Check(State.Scene.Data.Instances[0].Yaw != Yaw, "The inspector rotation button did not rotate the object.");
			State.Scene.Selected = -1;
			State.Scene.Selection.Clear();
			Checks += Composition(State);
			var References = new Dictionary<tInt32, (tSprite Canvas, tShadow Shadow, tInt32[] Pixels, tInt32[] Picks)>();
			var Size = V2(257, 239);
			
			foreach (var Backend in new[] { "serial", "tiled", "GPU" })
			{
				State.Editor.RenderEnv.ParallelSoftware = Backend != "serial";
				if (Backend == "GPU") { ToggleRenderer(State); Check(State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer, State.RendererError); }
				
				for (var Case = 0; Case < 24; Case++)
				{
					var Patterns = new[] { "Patterns1_2x5.txt", "Patterns2_3x7.txt", "Patterns3_4x7.txt", "Patterns4_6x9.txt" };
					State.Editor.RenderEnv.PatternFileWatcher.SetFile(new FileInfo(Path.Combine(AppContext.BaseDirectory, Patterns[Case / 6])));
					State.Editor.RenderEnv.Dir = Case % 4 + 2;
					State.Editor.RenderEnv.Angle = Case % 3 + 1;
					State.Editor.RenderEnv._SetScale(Case % 2 + 1)._Update();
					State.Editor.RenderEnv.Camera.PixelStep = Case % 3 == 0 ? 2 : 1;
					State.Scene.ViewEnvironment = State.Editor.RenderEnv;
					State.Scene.ShowAll = Case < 22;
					State.Scene.Data.RoomHeight = 9;
					var Translation = Case % 4 == 0 ? V3(990000, -990000, 500) : V3();
					State.Scene.Center = Translation + (Case % 2 == 0 ? V3() : V3(1, -2, 3));
					var Origins = new[] { V3(-6, -5, 3), V3(-1, -6, 5), V3(3, -10, 17) };
					for (var I = 0; I < Origins.Length; I++) { var P = Origins[I] + Translation; State.Scene.Data.Instances[I].Position = [P.X, P.Y, P.Z]; }
					var Lights = new[] { V3(5, -3, -9), V3(2, 3, 9), V3(9, 2, 3), V3(-9, 3, -2), V3(2, 9, 3), V3(2, -9, 3) };
					State.Editor.RenderEnv._SetLightDirection(Lights[Case % 6]);
					State.Scene.ShadowMode = Case % 2 == 0 ? tShadowMode.Hard : tShadowMode.Soft;
					State.Scene.Data.Instances[0].Yaw = (Case % 7 + 1) * 360f / (4 * State.Editor.RenderEnv.Matrixes.GetLength(0));
					State.Scene.Data.Instances[1].Yaw = Case % 2 == 0 ? 0 : 270;
					State.Scene.LastScan = State.Clock.ElapsedMilliseconds;
					var Linked = State.Scene.Linked["rotate"];
					Linked.Modified = Case;
					foreach (var Block in Linked.RenderBlocks.Keys.ToArray()) { var B = Linked.RenderBlocks[Block]; B.Block.Smoothing = Case % 4 >= 2; Linked.RenderBlocks[Block] = B; }
					CustomColors(Linked.Voxels).Smoothing = Case % 4 >= 2;
					if (Case % 4 >= 2 && !Linked.RenderBlocks.ContainsKey(0)) { mVoxelSceneEditor.RenderBlock(Linked, 0); }
					State.Scene.Lighting = null;
					State.Scene.Data.Instances[2].Light!.Shadows = (mPointLighting.tShadowMode)(Case % 3);
					mVoxelSceneEditor.PrepareLights(State, Size);
					var View = mVoxelSceneEditor.View(State.Scene, State.Scene.Data.Instances[0])!.Value;
					Check(View.ToWorld(V3(9, -17, 31)).Z == 31, "Rotation changed the vertical coordinate.");
					Check(View.ToWorld(V3()) == V3(), "A perspective moved its projected center.");
					var Synthetic = CreateSprite(V2(5, 1));
					var Depths = new short[] { -37, -11, 0, 19, 43 };
					for (var I = 0; I < 5; I++) { Synthetic.Color[I, 0] = RGB(1, 1, 1); Synthetic.Deep[I, 0] = Depths[I]; }
					View.Resolve(Synthetic, Synthetic.Size, V2());
					Check(Enumerable.Range(0, 5).All(I => Synthetic.Deep[I, 0] == Depths[I] + View.DepthOffset), "Rotation scaled depths instead of applying a constant offset.");

					if (State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer Gpu)
					{
						var ValidationBefore = Gpu.Statistics.ValidationReadBytes;
						mVoxelNativeView.Prepare(State, Gpu);
						mVoxelNativeView.Render(State, aContext, Gpu, Size);
						Check(Gpu.Statistics.MetadataReadBytes == 0 && Gpu.BufferCopyBytes == 0 && Gpu.Statistics.ValidationReadBytes == ValidationBefore, "Object rotation introduced a production GPU readback/copy.");
						var Builds = Gpu.Statistics.SpriteBuilds;
						var Shadows = Gpu.Statistics.ShadowBuilds;
						var Upload = Gpu.Statistics.VoxelUploadBytes;
						mVoxelNativeView.Render(State, aContext, Gpu, Size);
						Check(Builds == Gpu.Statistics.SpriteBuilds && Shadows == Gpu.Statistics.ShadowBuilds && Upload == Gpu.Statistics.VoxelUploadBytes, "An unchanged rotated frame rebuilt its caches or uploaded sources.");
						var Captured = Gpu.ReadbackForValidation();
						State.Editor.Canvas = Captured.Canvas;
						State.Editor.Shadow = Captured.Shadow;
						State.Pixels = Captured.Pixels;
					}
					else
					{
						State.Editor.Canvas = CreateSprite(Size);
						mVoxelSceneEditor.Render(State, Size);
						State.Pixels = new tInt32[Size.X * Size.Y];
						fixed (tInt32* Pixels = State.Pixels) { State.Editor.RenderEnv._RenderToBuffer(State.Editor.Canvas, State.Editor.Shadow, (IntPtr)Pixels, Size, tDebugRenderMode.None); }
					}
					
					if (State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer Native && Case % 4 >= 2) { Check(Native.Statistics.SmoothingBuilds > 0, "Rotated smoothing never ran on the GPU."); }
					var Canvas = State.Editor.Canvas;
					Check(Canvas.Color.Cast<tColor>().Count(C => !C.IsEmpty()) > 30, "Rotation rendered an empty fixture.");
					var Picks = Enumerable.Range(0, Size.X * Size.Y).Where(I => !Canvas.Color[I % Size.X, I / Size.X].IsEmpty()).Where((I, N) => N % 31 == 0).Select(I => mVoxelSceneEditor.Pick(State, V2(I % Size.X, I / Size.X))).ToArray();
					Check(Picks.All(I => I >= 0), $"{Backend} case {Case}: picking missed a visible rotated object.");
					if (Backend == "serial") { var ShadowCopy = State.Editor.Shadow; ShadowCopy.Deep = (short[,])ShadowCopy.Deep.Clone(); References.Add(Case, (Canvas, ShadowCopy, State.Pixels.ToArray(), Picks)); continue; }
					var Expected = References[Case];
					Check(Expected.Picks.SequenceEqual(Picks), $"{Backend} case {Case}: picking disagrees across perspectives.");
					Check(Canvas.Deep.Cast<short>().SequenceEqual(Expected.Canvas.Deep.Cast<short>()), $"{Backend} case {Case}: depth mismatch.");
					Check(Canvas.Color.Cast<tColor>().SequenceEqual(Expected.Canvas.Color.Cast<tColor>()), $"{Backend} case {Case}: color mismatch.");
					Check(Canvas.Normal.Cast<(sbyte, sbyte)>().SequenceEqual(Expected.Canvas.Normal.Cast<(sbyte, sbyte)>()), $"{Backend} case {Case}: normal mismatch.");
					Check(Canvas.PosBits.Cast<byte>().SequenceEqual(Expected.Canvas.PosBits.Cast<byte>()), $"{Backend} case {Case}: world position mismatch.");
					Check(State.Editor.Shadow.Size == Expected.Shadow.Size && State.Editor.Shadow.Deep.Cast<short>().SequenceEqual(Expected.Shadow.Deep.Cast<short>()), $"{Backend} case {Case}: shadow mismatch.");
					
					for (var X = 0; X < Size.X; X++) for (var Y = 0; Y < Size.Y; Y++)
					{
						if (Canvas.Color[X, Y].IsEmpty()) { continue; }
						Check(State.Pixels[Y * Size.X + X] == Expected.Pixels[Y * Size.X + X], $"{Backend} case {Case}: lighting mismatch at {X},{Y}: {State.Pixels[Y * Size.X + X]:X8}/{Expected.Pixels[Y * Size.X + X]:X8}.");
					}
				}
			}
			
			var ThumbnailScene = new mVoxelEnvironment.tEnvironment { Assets = ["rotate"], Instances = [new() { Yaw = 45 }] };
			var ThumbnailPath = Path.Combine(Folder, "thumbnail.venv");
			
			foreach (var GpuPreview in new[] { false, true })
			{
				using var Cache = new mVoxelThumbnails.tCache();
				Cache.UseGpu(GpuPreview);
				mVoxelEnvironment.Save(ThumbnailPath, ThumbnailScene);
				var Rotated = Cache.GetFileForValidation(aContext.Renderer, ThumbnailPath).ReadPixelsForValidation().ToArray();
				ThumbnailScene.Instances[0].Yaw = 0;
				mVoxelEnvironment.Save(ThumbnailPath, ThumbnailScene);
				Cache.Invalidate(ThumbnailPath);
				var Unrotated = Cache.GetFileForValidation(aContext.Renderer, ThumbnailPath).ReadPixelsForValidation();
				Check(Rotated.Length > 0 && !Rotated.SequenceEqual(Unrotated), "Saved-scene preview ignored object rotation.");
				ThumbnailScene.Instances[0].Yaw = 45;
			}
		}
		finally { Directory.Delete(Folder, true); }
		
		return Checks;
		void Check(tBool aValue, tText aMessage) { if (!aValue) { throw new Exception(aMessage); } Checks++; }
	}
}