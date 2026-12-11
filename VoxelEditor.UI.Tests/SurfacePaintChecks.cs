using System;
using System.Collections.Generic;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mV3;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class SurfacePaintChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext)
	{
		var Checks = 0;
		
		foreach (var Native in new[] { false, true })
		{
			var Original = mVoxelSprite.Create(16);
			var Ink = RGB(4, 0, 4);
			
			for (var X = 3; X < 13; X++)
			{
				for (var Y = 4; Y < 12; Y++)
				{
					for (var Z = 3; Z < 12; Z++)
					{
						Original[X, Y, Z] = RGBA(2, 3, 1, X < 5 && Z >= 10);
					}
				}
			}

			using var State = new tWindowState { Editor = mVoxelEditor.Create(V2(720, 640), 1), UIRenderer = aContext.Renderer, ShowAssets = false };
			mVoxelDocuments.Add(State, CloneVoxels(Original), null);
			
			if (Native)
			{
				ToggleRenderer(State);
				Check(State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer, State.RendererError);
			}

			Draw();
			ClickControl("edit-mode-Paint");
			ClickControl("paint-shape");
			Check(State.MouseTools.PaintShape && aContext.State.ElementRectsPrev.ContainsKey(new("brush-ellipse")), "Paint Shape lost its existing shape controls.");
			ClickControl("paint-surface");
			Check(!State.MouseTools.PaintShape && aContext.State.ElementRectsPrev.ContainsKey(new("paint-brush-size")), "Surface paint controls did not open.");
			State.Editor.SelectedColor = Ink;
			State.Settings.Voxel.Smoothing = true;

			foreach (var Mode in Enum.GetValues<tSmoothingMode>())
			{
				mVoxelEditorCommands.SetSmoothing(State, Mode);
				CheckPicks($"{Mode}, full view");
			}

			mVoxelDocuments.Add(State, CloneVoxels(Original), null);
			Draw();
			ClickControl("edit-mode-Paint");
			State.Editor.SelectedColor = Ink;
			Draw(true);
			var PixelStart = State.Editor.Canvas.Size / 2;
			var At = CanvasInput.At(aContext, State, PixelStart);
			var End = CanvasInput.At(aContext, State, PixelStart + V2(10, 0));
			var Pixels = State.Editor.Canvas;
			var ExpectedLine = new HashSet<tV3>();
			
			for (var X = PixelStart.X; X <= PixelStart.X + 10; X++)
			{
				if (!Pixels.Color[X, PixelStart.Y].IsEmpty())
				{
					ExpectedLine.Add(SourceAt(Pixels, V2(X, PixelStart.Y)));
				}
			}
			
			var Stats = (State.Editor.RenderEnv.Renderer as mGpuResidentRenderer.tRenderer)?.Statistics;
			var Transfers = (Pick: Stats?.PickReadBytes ?? 0, Validate: Stats?.ValidationReadBytes ?? 0, Metadata: Stats?.MetadataReadBytes ?? 0);
			SetSize("1");
			Mouse(SDL.EventType.MouseButtonDown, At);
			Mouse(SDL.EventType.MouseMotion, End);
			Check(ExpectedLine.Count > 1 && Painted().SetEquals(ExpectedLine) && State.History.Index == 0, "A fast held stroke left gaps or missed its live preview.");
			Mouse(SDL.EventType.MouseButtonUp, End);
			Check(Painted().SetEquals(ExpectedLine) && State.History.Index == 1, "A held stroke did not commit as one edit.");
			mVoxelHistory.Step(State);
			Check(State.Editor.TargetBlock.Cast<tColor>().SequenceEqual(Original.Cast<tColor>()), "Undo failed to restore the surface stroke.");
			mVoxelHistory.Step(State, true);
			Check(Painted().SetEquals(ExpectedLine), "Redo lost surface paint.");
			mVoxelHistory.Step(State);

			const tInt32 Diameter = 21;
			SetSize(Diameter.ToString());
			var Hits = new List<HashSet<tV3>>();
			
			foreach (var Round in new[] { true, false })
			{
				ClickControl(Round ? "paint-round" : "paint-square");
				var Outline = mVoxelCursor.PaintOutline(State, At);
				Check(Outline != null && (Round ? Outline.Items.All(I => I is mUICommands.tDrawLine) : Outline.Items[^1] is mUICommands.tDrawStrokeRect Rect && Rect.Size == (Diameter, Diameter)), "The cursor outline did not use the requested brush shape or size.");
				Mouse(SDL.EventType.MouseButtonDown, At);
				Hits.Add(Painted());
				Check(Hits[^1].Count > 1 && State.History.Index == 0, "A wide brush did not paint neighbouring pixels while held.");
				var Escape = new SDL.Event { Type = (tNat32)SDL.EventType.KeyDown };
				Escape.Key.Key = SDL.Keycode.Escape;
				State.Events.Enqueue(Escape);
				Draw();
				Mouse(SDL.EventType.MouseButtonUp, At);
				Check(State.Editor.TargetBlock.Cast<tColor>().SequenceEqual(Original.Cast<tColor>()) && State.History.Index == 0, "Escape did not restore the surface and history.");
			}

			Check(Hits[0].IsProperSubsetOf(Hits[1]), "The square brush did not include visible voxels at the corners omitted by the round brush.");
			Check(!Native || Stats != null && Stats.PickReadBytes == Transfers.Pick && Stats.ValidationReadBytes == Transfers.Validate && Stats.MetadataReadBytes == Transfers.Metadata && State.RendererError.Length == 0, "The GPU surface brush performed extra readbacks or fell back to software.");

			var CloseUp = mVoxelSprite.Create(64);
			
			for (var X = 0; X < 16; X++)
			{
				for (var Y = 0; Y < 16; Y++)
				{
					for (var Z = 0; Z < 16; Z++)
					{
						CloseUp[X + 24, Y + 24, Z + 24] = Original[X, Y, Z];
					}
				}
			}

			mVoxelDocuments.Add(State, CloseUp, null);
			State.VoxelViewScale = 10;
			Draw();
			ClickControl("edit-mode-Paint");
			State.Editor.SelectedColor = Ink;
			var ZoomPoint = CanvasInput.At(aContext, State, State.Editor.Canvas.Size / 2 + V2(4, -2));
			var ZoomBefore = State.DisplayZoom;
			var Wheel = new SDL.Event { Type = (tNat32)SDL.EventType.MouseWheel };
			SDL.RenderCoordinatesToWindow(aContext.Renderer, ZoomPoint.X, ZoomPoint.Y, out var WheelX, out var WheelY);
			Wheel.Wheel.MouseX = WheelX;
			Wheel.Wheel.MouseY = WheelY;
			Wheel.Wheel.Y = 1;
			State.Events.Enqueue(Wheel);
			Draw();
			var CloseCamera = State.Editor.RenderEnv.Camera;
			var FullSize = GetSpriteSize(V3(65), CloseCamera.M);
			var Placement = SpritePlacement(State.Editor.Canvas.Size, FullSize, -State.Editor.ViewCenter * CloseCamera.M, CloseCamera);
			Check(State.DisplayZoom > ZoomBefore && Placement.Visible && Placement.Clip != V2(), "The close-up must zoom in and crop the sprite with a nonzero origin.");
			CheckPicks("cropped close-up");
			mVoxelEditorCommands.SetSmoothing(State, tSmoothingMode.Shrink3);
			CheckPicks("cropped, smoothed close-up");

			var CloseCanvas = State.Editor.Canvas;
			var CloseCenter = CloseCanvas.Size / 2;
			
			var ClosePixel = (
				from X in Enumerable.Range(0, CloseCanvas.Size.X)
				from Y in Enumerable.Range(0, CloseCanvas.Size.Y)
				where !CloseCanvas.Color[X, Y].IsEmpty()
				orderby Math.Abs(X - CloseCenter.X) + Math.Abs(Y - CloseCenter.Y)
				select V2(X, Y)
			).First();
			
			var CloseHit = SourceAt(CloseCanvas, ClosePixel);
			var ClosePoint = CanvasInput.At(aContext, State, ClosePixel);
			Mouse(SDL.EventType.MouseButtonDown, ClosePoint);
			Mouse(SDL.EventType.MouseButtonUp, ClosePoint);
			Check(State.Editor.MousePos == ClosePixel && Painted().SetEquals([CloseHit]), "Zoomed-in paint did not recolor the voxel directly under the cursor.");
			Check(!Native || State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer, "The zoomed-in brush check fell back to software.");

			void CheckPicks(tText aView)
			{
				Draw(true);
				var Canvas = State.Editor.Canvas;
				var Camera = State.Editor.RenderEnv.Camera;
				var Picker = new mVoxelSurfacePicker(State.Editor.TargetBlock, Camera, Canvas.Size, State.Editor.ViewCenter, true);
				var Center = Canvas.Size / 2;
				var Min = mV2.Max(V2(), Center - V2(50));
				var Max = mV2.Min(Canvas.Size, Center + V2(50));
				var Mismatches = 0;
				var First = "";

				for (var X = Min.X; X < Max.X; X++)
				{
					for (var Y = Min.Y; Y < Max.Y; Y++)
					{
						var Pixel = V2(X, Y);
						var ExpectedHit = !Canvas.Color[X, Y].IsEmpty();
						var Expected = ExpectedHit ? SourceAt(Canvas, Pixel) : default;
						var ActualHit = Picker.TryPick(Pixel, out var Actual);

						if (ActualHit != ExpectedHit || ActualHit && Actual != Expected)
						{
							Mismatches++;

							if (First.Length == 0)
							{
								First = $"{Pixel}: {ExpectedHit} {Expected} versus {ActualHit} {Actual}";
							}
						}
					}
				}

				Check(Mismatches == 0, $"Surface picks diverged from {aView} (GPU={Native}) at {Mismatches} pixels, first {First}.");
			}

			void Draw(tBool aReadback = false, mUIInput.tSnapshot? aInput = null)
			{
				mVoxelEditorUI.Draw(State, aContext, aInput ?? mUIInput.tSnapshot.Empty);
				
				if (aReadback)
				{
					NativeCapture.Read(State);
				}
			}

			void ClickControl(tText aId)
			{
				var Rect = aContext.State.ElementRectsPrev[new(aId)];
				var Point = (Rect.Pos.X + Rect.Size.X / 2, Rect.Pos.Y + Rect.Size.Y / 2);
				Mouse(SDL.EventType.MouseButtonDown, Point, mUIInput.tSnapshot.Empty with { Mouse = Point, MouseLeftPressed = true, MouseLeftDown = true });
				Mouse(SDL.EventType.MouseButtonUp, Point, mUIInput.tSnapshot.Empty with { Mouse = Point, MouseLeftReleased = true });
			}

			void SetSize(tText aSize)
			{
				ClickControl("paint-brush-size");
				var Select = new SDL.Event { Type = (tNat32)SDL.EventType.KeyDown };
				Select.Key.Key = SDL.Keycode.A;
				Select.Key.Mod = SDL.Keymod.LCtrl;
				State.Events.Enqueue(Select);
				Draw(aInput: mUIInput.tSnapshot.Empty with { KeysDown = [SDL.Keycode.LCtrl], KeysPressed = [SDL.Keycode.A] });
				Draw(aInput: mUIInput.tSnapshot.Empty with { TextInput = [..aSize] });
				Check(State.MouseTools.PaintDiameterText == aSize && State.History.Pending == null && State.Pointer.Kind == mVoxelPointer.tKind.None && !mVoxelSelection.HasSelection(State), "Typing the brush size changed the document or dispatched a viewport gesture.");
			}

			void Mouse(SDL.EventType aType, (tReal32 X, tReal32 Y) aPoint, mUIInput.tSnapshot? aInput = null)
			{
				var E = new SDL.Event { Type = (tNat32)aType };
				SDL.RenderCoordinatesToWindow(aContext.Renderer, aPoint.X, aPoint.Y, out var X, out var Y);
				
				if (aType == SDL.EventType.MouseMotion)
				{
					E.Motion.X = X;
					E.Motion.Y = Y;
				}
				else
				{
					E.Button.Button = 1;
					E.Button.X = X;
					E.Button.Y = Y;
				}
				
				State.Events.Enqueue(E);
				Draw(aInput: aInput);
			}

			tV3 SourceAt(tSprite aCanvas, tV2 aPixel) => mPointLighting.PositionOf(State.Editor.RenderEnv.Camera, aCanvas, aPixel) + State.Editor.ViewCenter;

			HashSet<tV3> Painted() => mVoxelSelection.Model(State).Occupied().Where(
				P =>
				{
					var I = P + State.Editor.TargetBlock.GetSize() / 2;
					return State.Editor.TargetBlock[I.X, I.Y, I.Z] == Ink;
				}
			).ToHashSet();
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