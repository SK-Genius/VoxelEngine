using System;
using System.Collections.Generic;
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
		var SoftwarePixels = new Dictionary<tSmoothingMode, tInt32[]>();
		var DownscalePixels = new Dictionary<tText, tInt32[]>();
		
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
				Console.WriteLine("Voxel upscale SDL: " + (Native ? "GPU" : "Software"));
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
				var SourcePath = Path.Combine(Folder, "shape_UserName[own].van");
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
					State.Editor.TargetBlock[48, 72, 48].IsEmpty()
					&& State.Editor.TargetBlock[47, 71, 47].IsEmpty(),
					"Strict 3x Shrink filled a corner or the centre of an empty source cell."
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
				Check(State.File.Dialog == mVoxelEditorFiles.tDialog.None && State.File.Path == SourcePath && !mVoxelEditorFiles.IsDirty(State), "Size changes must save in place as VAN.");
				Check(mVoxelAssets.TryParse(SourcePath, out var SavedAsset) && SavedAsset.Id == "shape" && SavedAsset.Name == "UserName" && SavedAsset.Tags.SequenceEqual(new[] { "own" }), "Saving changed stable ID, name or tags.");
				Check(mVoxelSprite.Load(SourcePath).Cast<tColor>().Select(C => C.Value).SequenceEqual(ScaledBytes), "Saved VAN differs from the edited model.");
				Invoke("edit-undo");
				Invoke("file-save");
				Check(State.File.Dialog == mVoxelEditorFiles.tDialog.None && mVoxelSprite.Load(SourcePath).GetLength(0) == 32, "Saving an undone size change failed.");
				mVoxelDocuments.Add(State, mVoxelSprite.Create(64), null);
				Check(mVoxelEditorCommands.UpscaleEdge(State, tSmoothingMode.Shrink3) == 256, "64-to-256 padded upscale rejected.");
				State.Editor.TargetBlock[32, 32, 32] = RGB(2, 3, 1);
				mVoxelEditorCommands.Upscale(State, tSmoothingMode.Shrink3);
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
					mVoxelEditorCommands.UpscaleEdge(State, tSmoothingMode.Shrink3) == 0
					&& mVoxelEditorCommands.UpscaleEdge(State, tSmoothingMode.Shrink2) == 256
					&& mVoxelEditorCommands.UpscaleEdge(State, tSmoothingMode.Expand2) == 0
					&& mVoxelEditorCommands.UpscaleEdge(State, tSmoothingMode.Off, 2) == 256
					&& ReferenceEquals(Oversized, State.Editor.TargetBlock)
					&& State.History.Changes.Count == 0,
					"An oversized upscale changed the document or its history."
				);
				
				var SelectionSource = mVoxelSprite.Create(8);
				SelectionSource[4, 4, 4] = RGB(2, 3, 1);
				mVoxelDocuments.Add(State, SelectionSource, null);
				mVoxelSelection.SelectAll(State);
				mVoxelSelection.Model(State).Pivot = new(1, 2, 3);
				mVoxelEditorCommands.Upscale(State, tSmoothingMode.Shrink3);
				Check(State.Editor.TargetBlock.GetLength(0) == 32 && !mVoxelSelection.HasSelection(State) && State.History.Changes.Count == 1, "Scaling a selection must be one document edit.");
				mVoxelHistory.Step(State);
				var RestoredSelection = mVoxelSelection.Model(State);
				Check(RestoredSelection.Edge == 8 && RestoredSelection.SelectedCount == 1 && RestoredSelection.Selected[4, 4, 4] == RGB(2, 3, 1) && RestoredSelection.Original[4, 4, 4].IsEmpty() && RestoredSelection.Pivot == new System.Numerics.Vector3(1, 2, 3), "Undo of a size change lost the selection, its original grid or pivot.");
				mVoxelHistory.Step(State, true);
				Check(State.Editor.TargetBlock.GetLength(0) == 32 && !mVoxelSelection.HasSelection(State), "Redo of a selection size change failed.");
				Draw();

				var First = mVoxelSprite.Create(4);
				First[0, 0, 0] = First[1, 0, 0] = new() { Value = cCustomColor1 | cTransparent };
				First[3, 2, 1] = new() { Value = cCustomColor2 };
				CustomColors(First).First = RGB(4, 1, 0);
				CustomColors(First).SmoothMode = tSmoothingMode.Stay3;
				var Second = CloneVoxels(First);
				Second[3, 3, 3] = RGB(0, 1, 4);
				var Clip = mVoxelAnimation.Create(First);
				Clip.Frames.Add(new() { Voxels = Second, Reference = 1 });
				mVoxelDocuments.Add(State, First, Path.Combine(Folder, "clip_Test.van"), aAnimation: Clip, aShowTimeline: false);
				mVoxelAnimationEditor.Select(State, 1);
				Draw();
				
				foreach (var Invalid in new[] { "0", "1", "-2", "2.5", "65", "2147483648" })
				{
					aContext.QueueUIAutomationRequest(new(new("model-blocky-factor"), mUIAutomationShared.tAction.SetValue, Invalid));
					Invoke("model-scale-blocky");
					Check(State.History.Index == 0 && ReferenceEquals(State.Editor.TargetBlock, Second), $"Blocky accepted invalid factor {Invalid}.");
				}

				aContext.QueueUIAutomationRequest(new(new("model-blocky-factor"), mUIAutomationShared.tAction.SetValue, "5"));
				
				foreach (
					var (Id, Mode, Edge) in new[]
					{
						("model-scale-blocky", tSmoothingMode.Off, 32),
						("model-scale2-shrink", tSmoothingMode.Shrink2, 8),
						("model-scale2-extend", tSmoothingMode.Expand2, 16),
						("model-scale3-smooth", tSmoothingMode.Shrink3, 16),
						("model-scale3-stay", tSmoothingMode.Stay3, 16),
						("model-scale3-extend", tSmoothingMode.Expand3, 32),
					}
				)
				{
					Invoke(Id);
					var Button = aContext.State.ElementRectsPrev[new(Id)];
					Check(Button.Pos.X >= 0 && Button.Pos.X + Button.Size.X <= cSidebarWidth, $"Upscale button does not fit the sidebar for {Id}.");
					Check(State.History.Index == 1 && State.Animation!.Index == 1 && State.Editor.TargetBlock.GetLength(0) == Edge, $"Wrong document size or history for {Id}.");
					
					if (Native) { Check(State.Pixels.SequenceEqual(SoftwarePixels[Mode]), $"Software and GPU render different voxels after {Id}."); }
					else { SoftwarePixels.Add(Mode, State.Pixels.ToArray()); }
					
					Invoke("file-save");
					var Saved = mVoxelAnimation.Load(State.File.Path!);
					Check(Saved.Frames.Count == 2 && Saved.Frames[1].Reference == 1, $"Upscale changed frame references for {Id}.");
					
					for (var I = 0; I < Saved.Frames.Count; I++)
					{
						var Input = I == 0 ? First : Second;
						var Grid = Saved.Frames[I].Voxels;
						var Smooth = Mode == tSmoothingMode.Off ? null : Input.ScaleSmooth(Mode);
						var Width = Smooth?.GetLength(0) ?? 20;
						var Offset = (Edge - Width) / 2;
						var Expected = mVoxelSprite.Create(Edge);
						
						for (var X = 0; X < Width; X++)
						for (var Y = 0; Y < Width; Y++)
						for (var Z = 0; Z < Width; Z++)
						{
							Expected[Offset + X, Offset + Y, Offset + Z] = Smooth == null ? Input[X / 5, Y / 5, Z / 5] : Smooth[X, Y, Z];
						}

						Check(Grid.GetLength(0) == Edge && CustomColors(Grid).Same(CustomColors(Input)) && Grid.Cast<tColor>().SequenceEqual(Expected.Cast<tColor>()), $"Wrong saved voxels, padding or materials for {Id}, frame {I}.");
					}

					Invoke("edit-undo");
					Check(State.History.Index == 0 && State.Animation!.Clip.Frames.All(F => F.Voxels.GetLength(0) == 4) && State.Editor.TargetBlock.Cast<tColor>().SequenceEqual(Second.Cast<tColor>()), $"Undo did not restore the animation for {Id}.");
				}

				var DownscaleFirst = mVoxelSprite.Create(8);
				var Full = RGB(4, 0, 0);
				var Majority = RGBA(0, 4, 0, true);
				var Partial = RGB(0, 0, 4);
				
				for (var I = 0; I < 27; I++)
				{
					DownscaleFirst[I / 9, I / 3 % 3, I % 3] = Full;
					
					if (I < 14)
					{
						DownscaleFirst[3 + I / 9, I / 3 % 3, I % 3] = Majority;
					}
				}

				DownscaleFirst[7, 0, 0] = Partial;
				var DownscaleSecond = CloneVoxels(DownscaleFirst);
				DownscaleSecond[7, 0, 0] = Partial.WithTransparency(true);
				var DownscaleClip = mVoxelAnimation.Create(DownscaleFirst);
				DownscaleClip.Frames.Add(new() { Voxels = DownscaleSecond, Reference = 1 });
				mVoxelDocuments.Add(State, DownscaleFirst, Path.Combine(Folder, "downscale_Test.van"), aAnimation: DownscaleClip, aShowTimeline: false);
				mVoxelAnimationEditor.Select(State, 1);
				Draw();
				aContext.QueueUIAutomationRequest(new(new("model-blocky-factor"), mUIAutomationShared.tAction.SetValue, "2.5"));
				Invoke("model-downscale-expand");
				Check(State.History.Index == 0 && ReferenceEquals(State.Editor.TargetBlock, DownscaleSecond), "Downscale accepted a fractional factor.");
				aContext.QueueUIAutomationRequest(new(new("model-blocky-factor"), mUIAutomationShared.tAction.SetValue, "3"));

				foreach (var (Id, Count) in new[] { ("model-downscale-shrink", 1), ("model-downscale-stay", 2), ("model-downscale-expand", 3) })
				{
					Invoke(Id);
					var Button = aContext.State.ElementRectsPrev[new(Id)];
					Check(Button.Pos.X >= 0 && Button.Pos.X + Button.Size.X <= cSidebarWidth, $"Downscale button does not fit the sidebar for {Id}.");
					var Grid = State.Editor.TargetBlock;
					
					Check(
						State.History.Index == 1 && State.Animation!.Index == 1
						&& Grid.GetSize() == V3(4) && Grid.Cast<tColor>().Count(C => !C.IsEmpty()) == Count
						&& Grid[0, 0, 0] == Full && Grid[1, 0, 0] == (Count >= 2 ? Majority : default)
						&& Grid[2, 0, 0] == (Count == 3 ? Partial.WithTransparency(true) : default),
						$"Wrong padded grid, material or history after {Id}."
					);
					
					Check(State.Pixels.Any(P => P != State.Pixels[0]), $"No geometry was rendered after {Id}.");
					
					if (Native)
					{
						Check(State.Pixels.SequenceEqual(DownscalePixels[Id]), $"Software and GPU render different voxels after {Id}.");
					}
					else
					{
						DownscalePixels.Add(Id, State.Pixels.ToArray());
					}

					Invoke("file-save");
					var Saved = mVoxelAnimation.Load(State.File.Path!);
					
					Check(
						Saved.Frames.Count == 2 && Saved.Frames[1].Reference == 1
						&& Saved.Frames[0].Voxels.GetSize() == V3(4) && Saved.Frames[0].Voxels[0, 0, 0] == Full
						&& Saved.Frames[0].Voxels[2, 0, 0] == (Count == 3 ? Partial : default)
						&& Saved.Frames[1].Voxels.Cast<tColor>().SequenceEqual(Grid.Cast<tColor>()),
						$"Saving lost animation data after {Id}."
					);
					
					Invoke("edit-undo");
					
					Check(
						State.History.Index == 0 && State.Animation!.Clip.Frames.All(F => F.Voxels.GetLength(0) == 8)
						&& State.Editor.TargetBlock.Cast<tColor>().SequenceEqual(DownscaleSecond.Cast<tColor>()),
						$"Undo did not restore the animation after {Id}."
					);
				}

				Check(!Native || State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer && State.RendererError.Length == 0, "Scaling options caused a GPU fallback.");
				mVoxelDocuments.Add(State, mVoxelSprite.Create(1), null, new());
				Draw();
				Draw();
				
				Check(
					!aContext.State.ElementRectsPrev.ContainsKey(new("model-scale3-smooth"))
					&& !aContext.State.ElementRectsPrev.ContainsKey(new("model-downscale-expand")),
					"Model scaling leaked into the scene editor."
				);
				
				mVoxelEditorCommands.Upscale(State, tSmoothingMode.Shrink3);
				mVoxelEditorCommands.Downscale(State, 2, mVoxelDownscale.tMode.Expand);
				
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