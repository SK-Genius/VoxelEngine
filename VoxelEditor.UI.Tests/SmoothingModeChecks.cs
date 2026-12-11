using System;
using System.IO;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using static mV2;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class SmoothingModeChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext)
	{
		var Checks = 0;
		void Check(tBool Value, tText Message) { if (!Value) { throw new Exception(Message); } Checks++; }
		var Software = new System.Collections.Generic.Dictionary<tSmoothingMode, tInt32[]>();
		var Folder = Path.Combine(Path.GetTempPath(), "SmoothingModes-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);
		
		try
		{
			foreach (var Native in new[] { false, true })
			{
				using var State = new tWindowState { Editor = mVoxelEditor.Create(V2(720, 640), 1), UIRenderer = aContext.Renderer, ShowAssets = false };
				State.Settings.Voxel.DepthOutlines = State.Settings.VoxelSpace.DepthOutlines;
				var Source = mVoxelSprite.Create(8);
				
				for (var X = 0; X < 8; X++)
				for (var Y = 0; Y < 8; Y++)
				for (var Z = 0; Z < 8; Z++)
				{
					if (X + Y + Z < 10 && (X < 3 || Y < 3 || Z < 3)) { Source[X, Y, Z] = new tColor { Value = X % 2 == 0 ? cCustomColor1 : cCustomColor2 }.WithTransparency(Z == 0); }
				}
				
				var Original = Source.Cast<tColor>().ToArray();
				State.File.AssetsDirectory = Folder;
				mVoxelDocuments.Add(State, Source, Path.Combine(Folder, "modes_Test.van"));
				State.Editor.MousePos = V2(-1);
				State.Editor.RenderEnv._SetScale(1)._Update();
				if (Native) { ToggleRenderer(State); }
				void Draw() { mVoxelEditorUI.Draw(State, aContext, mUIInput.tSnapshot.Empty); NativeCapture.Read(State); }
				void Click(tText Id) { aContext.QueueUIAutomationRequest(new(new(Id), mUIAutomationShared.tAction.Invoke, null)); Draw(); Draw(); }
				Draw();
				var Previous = tSmoothingMode.Off;
				
				foreach (var Mode in Enum.GetValues<tSmoothingMode>().Where(a => a != tSmoothingMode.Off))
				{
					var History = State.History.Index;
					Click("model-smoothing");
					Check(CustomColors(State.Editor.TargetBlock).SmoothMode == Mode && State.History.Index == History + 1, "Smooth mode cycling must create one undoable edit.");
					Click("edit-undo");
					Check(CustomColors(State.Editor.TargetBlock).SmoothMode == Previous, "Undo lost the previous smoothing mode.");
					Click("edit-redo");
					Check(CustomColors(State.Editor.TargetBlock).SmoothMode == Mode, "Redo lost the selected smoothing mode.");
					Check(Original.SequenceEqual(State.Editor.TargetBlock.Cast<tColor>()), "Mode changes modified source voxels.");
					Click("file-save");
					Check(CustomColors(mVoxelSprite.Load(State.File.Path!)).SmoothMode == Mode && !mVoxelEditorFiles.IsDirty(State), "Saving the selected mode failed.");
					mVoxelZoomUI.BeginSmooth(State);
					Draw();
					Check(State.Editor.Canvas.Color.Cast<tColor>().Any(a => !a.IsEmpty()) && State.Editor.Canvas.Rgb.Cast<tInt32>().All(a => a == 0), "Smooth mode must produce a sprite in the source palette.");
					
					if (Native)
					{
						Check(State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer && State.RendererError.Length == 0, "Smooth mode caused GPU fallback.");
						Check(Software[Mode].SequenceEqual(State.Pixels), "SDL software/GPU smoothing mode mismatch: " + Mode);
					}
					else { Software[Mode] = State.Pixels.ToArray(); }
					
					mVoxelZoomUI.EndSmooth(State);
					Draw();
					Previous = Mode;
				}

				var Before = State.Pixels.ToArray();
				var Revision = State.Editor.Revision;
				Click("panel-Display");
				Click("display-profile-space");
				Click("display-smoothing");
				mVoxelZoomUI.BeginSmooth(State);
				Draw();
				Check(!State.Editor.ShowSmoothing && State.Pixels.SequenceEqual(Before), "Disabled smoothing still changed the voxel preview.");
				Check(State.Editor.Revision == Revision && CustomColors(State.Editor.TargetBlock).SmoothMode == Previous, "The display switch modified the saved smoothing mode.");
				Click("display-smoothing");
				mVoxelZoomUI.BeginSmooth(State);
				Draw();
				Check(Software[Previous].SequenceEqual(State.Pixels), "Re-enabling smoothing did not restore the held preview.");
				mVoxelZoomUI.EndSmooth(State);
				
				Click("model-smoothing");
				Check(!CustomColors(State.Editor.TargetBlock).Smoothing, "Cycling past Expand3 must return to Off.");
			}
		}
		finally { Directory.Delete(Folder, true); }
		
		return Checks;
	}
}