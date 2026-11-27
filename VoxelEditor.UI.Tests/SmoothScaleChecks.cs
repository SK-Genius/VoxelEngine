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

internal static class SmoothScaleChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext, tText? aScreenshots)
	{
		var Checks = 0;
		
		void Check(tBool aCondition, tText aMessage)
		{
			if (!aCondition)
			{
				throw new Exception(aMessage);
			}
			
			Checks += 1;
		}
		
		var Scratch = Path.Combine(Path.GetTempPath(), "VoxelSmooth-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Scratch);

		try
		{
			foreach (var Native in new[] { false, true })
			{
				Console.WriteLine("Smooth 3x SDL: " + (Native ? "GPU" : "Software"));
				var Folder = Path.Combine(Scratch, Native ? "GPU" : "CPU");
				Directory.CreateDirectory(Folder);
				var Source = mVoxelSprite.Create(32);
				
				for (var Z = 14; Z <= 17; Z += 1)
				{
					for (var Y = 14; Y <= 17; Y += 1)
					{
						for (var X = 14; X <= 17; X += 1)
						{
							Source[X, Y, Z] = new() { Value = cCustomColor1 };
						}
					}
				}
				
				Source[14, 14, 14] = new() { Value = cCustomColor2 | cTransparent };
				Source[10, 10, 10] = new() { Value = cCustomColor1 };
				Source[11, 11, 10] = new() { Value = cCustomColor2 | cTransparent };
				Source[10, 14, 10] = new() { Value = cCustomColor1 };
				Source[11, 15, 11] = new() { Value = cCustomColor2 | cTransparent };
				Source[14, 10, 10] = new() { Value = cCustomColor1 | cTransparent };
				Source[15, 11, 10] = new() { Value = cCustomColor2 };
				Source[14, 10, 11] = new() { Value = cCustomColor2 };
				Source[11, 18, 10] = new() { Value = cCustomColor1 };
				Source[10, 19, 10] = Source[10, 18, 11] = new() { Value = cCustomColor2 | cTransparent };
				Source[19, 10, 10] = RGB(4, 0, 0);
				Source[18, 11, 10] = RGB(0, 4, 0);
				Source[18, 10, 11] = RGB(0, 0, 4);
				CustomColors(Source).First = RGB(4, 1, 0);
				CustomColors(Source).Second = RGB(0, 3, 4);
				var SourcePath = Path.Combine(Folder, "shape_UserName[own].vxx");
				mVoxelSprite.Save(SourcePath, Source);
				var OriginalFile = File.ReadAllBytes(SourcePath);
				
				using var State = new tWindowState
				{
					Editor = mVoxelEditor.Create(V2(720, 640), 1),
					UIRenderer = aContext.Renderer,
					ShowAssets = false,
					ShowView = true,
				};
				
				State.File.AssetsDirectory = Folder;
				mVoxelDocuments.Add(State, Source, SourcePath);
				State.Editor.MousePos = V2(-1);
				
				if (Native)
				{
					ToggleRenderer(State);
					
					Check(
						State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer,
						"Smooth scaling checks require the native GPU renderer."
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
					Draw();
				}
				
				Draw();
				Draw();
				
				Check(
					aContext.State.ElementRectsPrev.ContainsKey(new("model-scale3-smooth")),
					"The item editor does not expose Smooth 3x."
				);
				
				var Revision = State.Editor.Revision;
				var OriginalColors = CustomColors(Source).Copy();
				Invoke("model-scale3-smooth");
				
				Check(
					State.Editor.TargetBlock.GetLength(0) == 128
					&& State.History.Changes.Count == 1
					&& State.Editor.Revision != Revision
					&& mVoxelEditorFiles.IsDirty(State),
					"Smooth scaling was not one undoable size-changing edit."
				);
				
				Check(
					State.Editor.TargetBlock[48, 48, 47].Value == cCustomColor1
					&& State.Editor.TargetBlock[49, 49, 47].Value == (cCustomColor2 | cTransparent),
					"The editor upscale did not connect diagonal neighbours while preserving each source material and transparency."
				);
				
				Check(
					State.Editor.TargetBlock[48, 60, 48].Value == cCustomColor1
					&& State.Editor.TargetBlock[49, 61, 49].Value == (cCustomColor2 | cTransparent),
					"The editor upscale did not fill matching corner diagonals while preserving each source material and transparency."
				);
				
				Check(
					State.Editor.TargetBlock[60, 48, 48].Value == (cCustomColor1 | cTransparent),
					"The editor upscale did not set the +++ corner supported by its ++0 edge and 00+ face using the source material and transparency."
				);
				
				Check(
					State.Editor.TargetBlock[48, 72, 48].Value == (cCustomColor2 | cTransparent)
					&& State.Editor.TargetBlock[47, 71, 47].IsEmpty(),
					"The editor did not fill the empty-source corner with its matching Y/Z face color while keeping its center empty."
				);
				
				Check(
					State.Editor.TargetBlock[72, 48, 48].IsEmpty(),
					"An empty-source corner with three different face colors must stay empty."
				);
				
				Check(
					CustomColors(State.Editor.TargetBlock).Same(OriginalColors)
					&& Source.GetLength(0) == 32
					&& OriginalFile.SequenceEqual(File.ReadAllBytes(SourcePath)),
					"Scaling lost material defaults or rewrote the original file."
				);
				
				Check(
					!Native
					|| State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer
					&& State.RendererError.Length == 0,
					"Smooth scaling caused GPU fallback."
				);
				
				Check(State.Pixels.Any(a => a != State.Pixels[0]), "Smooth scaling produced no rendered model.");
				var Picked = 0;

				for (var Y = 0; Y < State.Editor.Canvas.Size.Y; Y += 1)
				{
					for (var X = 0; X < State.Editor.Canvas.Size.X; X += 1)
					{
						if (State.Editor.Canvas.Color[X, Y].IsEmpty())
						{
							continue;
						}
						
						var P = State.Editor.Pick(V2(X, Y)) + V3(64);
						
						Check(
							P.IsInRange(V3(), V3(127)) && !State.Editor.TargetBlock[P.X, P.Y, P.Z].IsEmpty(),
							"Picking after a size change points outside the scaled geometry."
						);
						
						Picked += 1;
					}
				}

				Check(Picked > 0, "Scaled geometry could not be picked.");
				var ScaledBytes = State.Editor.TargetBlock.Cast<tColor>().Select(a => a.Value).ToArray();
				
				if (aScreenshots != null)
				{
					Capture("smooth-3x-" + (Native ? "gpu" : "cpu"), Draw);
				}
				
				Invoke("edit-undo");
				
				Check(
					State.Editor.TargetBlock.GetLength(0) == 32
					&& State.Editor.TargetBlock.Cast<tColor>().SequenceEqual(Source.Cast<tColor>())
					&& CustomColors(State.Editor.TargetBlock).Same(OriginalColors)
					&& !mVoxelEditorFiles.IsDirty(State),
					"Undo did not restore the original size, bytes, palette and clean state."
				);
				
				Invoke("edit-redo");
				
				Check(
					State.Editor.TargetBlock.GetLength(0) == 128
					&& State.Editor.TargetBlock.Cast<tColor>().Select(a => a.Value).SequenceEqual(ScaledBytes),
					"Redo did not restore the exact scaled model."
				);
				
				Invoke("file-save");
				Check(State.File.Dialog == mVoxelEditorFiles.tDialog.None && State.File.Path == SourcePath && !mVoxelEditorFiles.IsDirty(State), "Size changes must save in place as VXX.");
				Check(mVoxelAssets.TryParse(SourcePath, out var SavedAsset) && SavedAsset.Id == "shape" && SavedAsset.Name == "UserName" && SavedAsset.Tags.SequenceEqual(new[] { "own" }), "Saving changed stable ID, name or tags.");
				Check(mVoxelSprite.Load(SourcePath).Cast<tColor>().Select(C => C.Value).SequenceEqual(ScaledBytes), "Saved VXX differs from the edited model.");
				Invoke("edit-undo");
				Invoke("file-save");
				Check(State.File.Dialog == mVoxelEditorFiles.tDialog.None && mVoxelSprite.Load(SourcePath).GetLength(0) == 32, "Saving an undone size change failed.");
				mVoxelDocuments.Add(State, mVoxelSprite.Create(64), null);
				Check(mVoxelEditorCommands.CanScale3Smooth(State), "64-to-256 padded upscale rejected.");
				State.Editor.TargetBlock[32, 32, 32] = RGB(2, 3, 1);
				mVoxelEditorCommands.Scale3Smooth(State);
				Draw();
				Check(State.Editor.TargetBlock.GetLength(0) == 256 && State.Editor.TargetBlock[129, 129, 129] == RGB(2, 3, 1) && State.Pixels.Any(P => P != State.Pixels[0]), "The largest supported cube did not retain and render the scaled source.");
				Check(!Native || State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer && State.RendererError.Length == 0, "The 256 cube caused GPU fallback.");
				mVoxelHistory.Step(State);
				Check(State.Editor.TargetBlock.GetLength(0) == 64 && State.Editor.TargetBlock[32, 32, 32] == RGB(2, 3, 1), "Undo did not restore the largest upscale source.");
				mVoxelDocuments.Add(State, mVoxelSprite.Create(128), null);
				Draw();
				var Oversized = State.Editor.TargetBlock;
				Invoke("model-scale3-smooth");
				
				Check(
					!mVoxelEditorCommands.CanScale3Smooth(State)
					&& ReferenceEquals(Oversized, State.Editor.TargetBlock)
					&& State.History.Changes.Count == 0,
					"An oversized upscale changed the document or its history."
				);
				
				var SelectionSource = mVoxelSprite.Create(8);
				SelectionSource[4, 4, 4] = RGB(2, 3, 1);
				mVoxelDocuments.Add(State, SelectionSource, null);
				mVoxelSelection.SelectAll(State);
				mVoxelSelection.Model(State).Pivot = new(1, 2, 3);
				mVoxelEditorCommands.Scale3Smooth(State);
				Check(State.Editor.TargetBlock.GetLength(0) == 32 && !mVoxelSelection.HasSelection(State) && State.History.Changes.Count == 1, "Scaling a selection must be one document edit.");
				mVoxelHistory.Step(State);
				var RestoredSelection = mVoxelSelection.Model(State);
				Check(RestoredSelection.Edge == 8 && RestoredSelection.SelectedCount == 1 && RestoredSelection.Selected[4, 4, 4] == RGB(2, 3, 1) && RestoredSelection.Original[4, 4, 4].IsEmpty() && RestoredSelection.Pivot == new System.Numerics.Vector3(1, 2, 3), "Undo of a size change lost the selection, its original grid or pivot.");
				mVoxelHistory.Step(State, true);
				Check(State.Editor.TargetBlock.GetLength(0) == 32 && !mVoxelSelection.HasSelection(State), "Redo of a selection size change failed.");
				Draw();
				mVoxelDocuments.Add(State, mVoxelSprite.Create(1), null, new());
				Draw();
				Draw();
				
				Check(
					!aContext.State.ElementRectsPrev.ContainsKey(new("model-scale3-smooth")),
					"Model upscaling leaked into the scene editor."
				);
				
				mVoxelEditorCommands.Scale3Smooth(State);
				
				Check(
					State.History.Changes.Count == 0 && State.Scene != null,
					"The item-only command changed a scene."
				);
			}
		}
		finally
		{
			Directory.Delete(Scratch, true);
		}

		return Checks;

		void Capture(tText aName, Action aDraw)
		{
			Directory.CreateDirectory(aScreenshots!);
			SDL.GetCurrentRenderOutputSize(aContext.Renderer, out var W, out var H);
			var Target = SDL.CreateTexture(aContext.Renderer, SDL.PixelFormat.ARGB8888, SDL.TextureAccess.Target, W, H);

			try
			{
				if (Target == IntPtr.Zero || !SDL.SetRenderTarget(aContext.Renderer, Target))
				{
					throw new Exception(SDL.GetError());
				}
				
				SDL.SetRenderScale(aContext.Renderer, aContext.Scale, aContext.Scale);
				aDraw();
				var Surface = SDL.RenderReadPixels(aContext.Renderer, null);

				try
				{
					if (Surface == IntPtr.Zero || !SDL.SaveBMP(Surface, Path.Combine(aScreenshots!, aName + ".bmp")))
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