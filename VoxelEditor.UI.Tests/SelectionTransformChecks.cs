using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Numerics;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mV3;
using static mVoxelEditing;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class SelectionTransformChecks
{
	internal static tInt32 Run(mUIContext.tUIContext Context, tText? Screenshots)
	{
		var Checks = 0;
		var Expected = new Dictionary<tText, tInt32[]>();
		var Folder = Path.Combine(Path.GetTempPath(), "VoxelTransform-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);
		
		try
		{
			foreach (var Native in new[] { false, true })
			{
				Console.WriteLine("Selection transform SDL: " + (Native ? "GPU" : "Software"));
				var Source = mVoxelSprite.Create(32);
				
				for (var Z = -2; Z <= 2; Z++)
				for (var Y = -3; Y <= 3; Y++)
				for (var X = -4; X <= 4; X++) { Source[X + 16, Y + 16, Z + 16] = RGB((tNat8)((X + 4) % 4 + 1), 3, 2); }
				
				Source[26, 26, 26] = RGB(4, 0, 4);
				using var S = new tWindowState { ActiveDocument = -1, Editor = mVoxelEditor.Create(V2(720, 640), 1), UIRenderer = Context.Renderer };
				S.File.AssetsDirectory = S.Settings.Folder = Folder;
				mVoxelDocuments.Add(S, Source, null);
				S.Editor.Shadow.Mode = tShadowMode.Off;
				if (Native) { ToggleRenderer(S); }
				
				void Draw(tBool Capture = true)
				{
					mVoxelEditorUI.Draw(S, Context, mUIInput.tSnapshot.Empty);
					if (Capture) { NativeCapture.Read(S); }
				}
				
				Draw();
				Check(Context.UIAutomation.Nodes.Any(N => N.Id == new tUIId("selection-tool-transform") && !N.Enabled), "The transform tile must be visible and disabled until voxels are selected.");
				mVoxelSelection.ApplyMask(S, mVoxelSelection.Model(S).Occupied().Where(P => P.X < 8).ToArray());
				Draw();
				Context.QueueUIAutomationRequest(new(new("selection-tool-transform"), mUIAutomationShared.tAction.Invoke, null));
				Draw();
				Draw();
				Check(mVoxelToolCatalog.Current(S) == mVoxelToolCatalog.tTool.TransformSelection && S.MouseTools.Bindings[0]?.Tool == mVoxelToolCatalog.tTool.TransformSelection, "The primary transform tile did not activate and bind the mouse modifier.");
				Check(!Context.State.ElementRectsPrev.Keys.Any(Id => Id.Value.StartsWith("selection-value-") || Id.Value.StartsWith("selection-apply-") || Id.Value.StartsWith("selection-rotate-") || Id.Value.StartsWith("selection-mirror-")) && !Context.UIAutomation.Nodes.Any(N => N.Text?.Contains("EDIT SELECTION") == true), "The removed numerical selection UI remains visible.");
				var Baseline = mVoxelSelection.Model(S).Capture();
				var Count = mVoxelSelection.Model(S).SelectedCount;
				
				void Reset(tInt32 Pane)
				{
					mVoxelPointer.Cancel(S);
					S.Selection.Model = new(Baseline);
					S.Editor.TargetBlock = S.Selection.Model.Original;
					S.Selection.Tool = mVoxelSelection.tTool.Transform;
					S.ControlDown = S.ShiftDown = S.AltDown = false;
					S.Mouse = null;
					S.Editor.MousePos = V2(-1);
					mVoxelQuadView.Activate(S, Pane);
					Draw();
				}
				
				Vector2 At(Vector3 P)
				{
					var R = Context.State.ElementRectsPrev[new("voxel-view-" + S.QuadView.Active)];
					var C = S.Editor.RenderEnv.Camera;
					var Local = P - new Vector3(S.Editor.ViewCenter.X, S.Editor.ViewCenter.Y, S.Editor.ViewCenter.Z);
					var X = Local.X * C.M.X.X + Local.Y * C.M.X.Y + Local.Z * C.M.X.Z;
					var Y = Local.X * C.M.Y.X + Local.Y * C.M.Y.Y + Local.Z * C.M.Y.Z;
					var Size = S.Editor.Canvas.Size;
					
					return new(
						R.Pos.X + (R.Size.X - Size.X * S.DisplayZoom) / 2 + (Size.X / 2 + X / C.Step) * S.DisplayZoom,
						R.Pos.Y + (R.Size.Y - Size.Y * S.DisplayZoom) / 2 + (Size.Y - 1 - Size.Y / 2 - Y / C.Step) * S.DisplayZoom
					);
				}
				
				void Mouse(SDL.EventType Type, Vector2 P, tNat8 Button = 1, tBool Capture = true)
				{
					SDL.RenderCoordinatesToWindow(Context.Renderer, P.X, P.Y, out var X, out var Y);
					var E = new SDL.Event { Type = (tNat32)Type };
					
					if (Type == SDL.EventType.MouseMotion) { E.Motion.X = X; E.Motion.Y = Y; }
					else { E.Button.X = X; E.Button.Y = Y; E.Button.Button = Button; E.Button.Clicks = 1; }
					
					S.Events.Enqueue(E);
					Draw(Capture);
				}
				
				void Key(SDL.Keycode Key, SDL.Keymod Mod = SDL.Keymod.None, tText? Focus = null)
				{
					var E = new SDL.Event { Type = (tNat32)SDL.EventType.KeyDown };
					E.Key.Key = Key;
					E.Key.Mod = Mod;
					S.Events.Enqueue(E);
					if (Focus != null) { ProcessInput(S, Context, S.ViewportSize, new(Focus)); }
					Draw();
				}
				
				void Compare(tText Name)
				{
					for (var I = 0; I < 4; I++)
					{
						mVoxelQuadView.Activate(S, I);
						S.Mouse = null;
						S.Editor.MousePos = V2(-1);
						Draw();
						var Id = Name + "-" + I;
						
						if (Native) { Check(Expected[Id].SequenceEqual(S.Pixels), "Software/GPU transform pixels differ: " + Id); }
						else { Expected[Id] = S.Pixels.ToArray(); }
					}
				}
				
				for (var Pane = 0; Pane < 3; Pane++)
				foreach (var Reverse in new[] { false, true })
				{
					Reset(Pane);
					S.Selection.Tool = mVoxelSelection.tTool.Select;
					Key(SDL.Keycode.T, SDL.Keymod.Ctrl);
					Check(S.Selection.Tool == mVoxelSelection.tTool.Transform && S.QuadView.Active == Pane, "Ctrl+T did not preserve the current axis view.");
					S.ControlDown = false;
					S.QuadView.Panes[Pane].Reverse = Reverse;
					mVoxelQuadView.LockCamera(S);
					Draw();
					var U = Pane == 2 ? 1 : 0;
					var V = Pane == 0 ? 1 : 2;
					var Min = new Vector3(-4.5f, -3.5f, -2.5f);
					var Max = -Min;
					var Corner = Vector3.Zero;
					Corner[U] = Max[U];
					Corner[V] = Max[V];
					var Start = At(Corner);
					var EndWorld = Corner;
					EndWorld[U] += 3;
					EndWorld[V] += 2;
					var End = At(EndWorld);
					var History = S.History.Index;
					Mouse(SDL.EventType.MouseButtonDown, Start);
					Check(S.Selection.Transform?.Handle.Kind == mVoxelSelection.tHandleKind.Scale, $"A corner did not start scaling: pane={Pane}, reverse={Reverse}, pointer={S.Pointer.Kind}, tool={S.Selection.Tool}, hit={mVoxelSelection.HitTransform(S)}, inside={S.Selection.MouseInside}, mouse={S.Selection.MouseLocal}, target={Start}, bounds={S.Selection.Model!.Bounds()}, transform={S.Selection.Transform?.Handle}.");
					Mouse(SDL.EventType.MouseMotion, End);
					Check(mVoxelSelection.Model(S).SelectedCount > Count && S.History.Index == History, "Scale preview did not change actual voxels or created history.");
					Check(mVoxelSelection.Model(S).Original.Cast<tColor>().Count(C => !C.IsEmpty()) == 1, "Preview kept the untransformed selection as a copy.");
					var Preview = mVoxelSelection.Model(S).Capture();
					Mouse(SDL.EventType.MouseMotion, Start);
					Check(mVoxelSelection.Model(S).Capture().Selected.Same(Baseline.Selected), "Returning the handle to its start accumulated resampling errors.");
					Mouse(SDL.EventType.MouseMotion, End);
					Mouse(SDL.EventType.MouseButtonUp, End);
					Check(S.History.Index == History + 1 && mVoxelSelection.Model(S).Capture().Selected.Same(Preview.Selected), "Release did not commit exactly the preview as one undo step.");
					Key(SDL.Keycode.Z, SDL.Keymod.Ctrl);
					Check(mVoxelSelection.Model(S).Capture().Selected.Same(Baseline.Selected), "Undo failed to restore the original selection.");
					Key(SDL.Keycode.Z, SDL.Keymod.Ctrl | SDL.Keymod.Shift);
					Check(mVoxelSelection.Model(S).Capture().Selected.Same(Preview.Selected), "Redo failed to restore the transformed selection.");
					Compare("scale-" + Pane + "-" + Reverse);
					Reset(Pane);
					var EdgeScale = Vector3.Zero;
					EdgeScale[U] = Max[U];
					Start = At(EdgeScale);
					EndWorld = EdgeScale;
					EndWorld[U] += 3;
					S.AltDown = S.ShiftDown = true;
					Mouse(SDL.EventType.MouseButtonDown, Start);
					Mouse(SDL.EventType.MouseMotion, At(EndWorld));
					var ScaleDrag = S.Selection.Transform!;
					Check(ScaleDrag.Handle.Kind == mVoxelSelection.tHandleKind.Scale && ScaleDrag.Scale[U] == ScaleDrag.Scale[V] && ScaleDrag.Anchor == Vector3.Zero && ScaleDrag.Scale[3 - U - V] == 1, "Shift+Alt edge scaling failed to preserve the visible ratio/pivot/third axis.");
					Key(SDL.Keycode.Escape);
					Reset(Pane);
					Start = At(Corner);
					var Out = Vector2.Normalize(Start - At(Vector3.Zero));
					Start += Out * 19;
					var Center = At(Vector3.Zero);
					var Offset = Start - Center;
					var A = .36f;
					End = Center + new Vector2(Offset.X * MathF.Cos(A) - Offset.Y * MathF.Sin(A), Offset.X * MathF.Sin(A) + Offset.Y * MathF.Cos(A));
					Mouse(SDL.EventType.MouseButtonDown, Start);
					Check(S.Selection.Transform?.Handle.Kind == mVoxelSelection.tHandleKind.Rotate, "Outside a corner did not start rotation.");
					Mouse(SDL.EventType.MouseMotion, End);
					Check(mVoxelSelection.Model(S).SelectedCount == Count && !mVoxelSelection.Model(S).Capture().Selected.Same(Baseline.Selected), $"Rotation preview failed pane={Pane}, reverse={Reverse}, count={mVoxelSelection.Model(S).SelectedCount}/{Count}, angle={S.Selection.Transform?.Angle}, error={S.Selection.Error}, inside={S.Selection.MouseInside}, pointer={S.Pointer.Kind}.");
					Key(SDL.Keycode.LShift, SDL.Keymod.Shift);
					Check(MathF.Abs(S.Selection.Transform!.Angle % 15) < .001f, "Shift did not update rotation snapping without mouse motion.");
					Mouse(SDL.EventType.MouseButtonUp, End);
					Compare("rotate-" + Pane + "-" + Reverse);
					Reset(Pane);
					Start = At(Corner);
					Start += Vector2.Normalize(Start - At(Vector3.Zero)) * 19;
					Mouse(SDL.EventType.MouseButtonDown, Start);
					Mouse(SDL.EventType.MouseMotion, End);
					History = S.History.Index;
					Key(SDL.Keycode.Escape);
					Check(S.History.Index == History && S.Selection.Transform == null && mVoxelSelection.Model(S).Capture().Selected.Same(Baseline.Selected), "Escape failed to discard rotation.");
					Reset(Pane);
					var Edge = Vector3.Zero;
					Edge[V] = Max[V];
					Start = At(Edge);
					EndWorld = Edge;
					EndWorld[U] += 3;
					End = At(EndWorld);
					S.ControlDown = true;
					Mouse(SDL.EventType.MouseButtonDown, Start);
					Check(S.Selection.Transform?.Handle.Kind == mVoxelSelection.tHandleKind.Shear, "Ctrl+edge did not start shearing.");
					S.ControlDown = false;
					Mouse(SDL.EventType.MouseMotion, End);
					Check(S.Selection.Transform?.Handle.Kind == mVoxelSelection.tHandleKind.Shear && mVoxelSelection.Model(S).SelectedCount == Count, "Releasing Ctrl changed the action or shear lost voxels.");
					Mouse(SDL.EventType.MouseButtonUp, End);
					Compare("shear-" + Pane + "-" + Reverse);
				}
				
				Reset(0);
				var MoveStart = At(new Vector3(-2, -1, 0));
				var MoveEnd = At(new Vector3(1, 1, 0));
				S.ShiftDown = true;
				Mouse(SDL.EventType.MouseButtonDown, MoveStart);
				Mouse(SDL.EventType.MouseMotion, MoveEnd);
				Check(S.Selection.Transform?.Handle.Kind == mVoxelSelection.tHandleKind.Move && S.Selection.Transform.Translation == new Vector3(3, 0, 0), "Shift movement did not lock to one axis.");
				var BeforeRightClick = mVoxelSelection.Model(S).Capture();
				Mouse(SDL.EventType.MouseButtonDown, MoveEnd, 3);
				Mouse(SDL.EventType.MouseButtonUp, MoveEnd, 3);
				Check(mVoxelSelection.Model(S).Capture().Selected.Same(BeforeRightClick.Selected), "Right-click changed the transform.");
				Key(SDL.Keycode.Escape);
				Reset(0);
				S.Selection.Tool = mVoxelSelection.tTool.Select;
				S.Selection.Shape = tShape.Brush;
				Draw();
				var TextCount = mVoxelSelection.Model(S).SelectedCount;
				Key(SDL.Keycode.A, SDL.Keymod.Ctrl, "selection-brush-radius");
				Check(mVoxelSelection.Model(S).SelectedCount == TextCount, "A text-field shortcut selected the whole model.");
				Reset(0);
				var PivotHistory = S.History.Index;
				Mouse(SDL.EventType.MouseButtonDown, At(Vector3.Zero));
				Mouse(SDL.EventType.MouseMotion, At(new Vector3(1, 2, 0)));
				Mouse(SDL.EventType.MouseButtonUp, At(new Vector3(1, 2, 0)));
				Check(mVoxelSelection.Model(S).Pivot == new Vector3(1, 2, 0) && S.History.Index == PivotHistory, "Pivot movement changed geometry/history.");
				mVoxelSelection.ResetPivot(S);
				Check(mVoxelSelection.Model(S).Pivot == Vector3.Zero && S.History.Index == PivotHistory, "Reset pivot changed history or chose the wrong center.");
				var Noop = At(new Vector3(4.5f, 3.5f, 0));
				Mouse(SDL.EventType.MouseButtonDown, Noop);
				Mouse(SDL.EventType.MouseButtonUp, Noop);
				Check(S.History.Index == PivotHistory, "A click without a transform created history.");
				Mouse(SDL.EventType.MouseButtonDown, Noop);
				Mouse(SDL.EventType.MouseMotion, At(new Vector3(7.5f, 5.5f, 0)));
				Mouse(SDL.EventType.MouseButtonUp, new Vector2(-10, -10));
				Check(mVoxelSelection.Model(S).Capture().Selected.Same(Baseline.Selected) && S.History.Index == PivotHistory, "Releasing outside failed to restore the source.");
				
				// Transfer enforcement is separate from all explicit validation captures.
				if (Native)
				{
					var GPU = (mGpuResidentRenderer.tRenderer)S.Editor.RenderEnv.Renderer!;
					var Validation = GPU.Statistics.ValidationReadBytes;
					var Metadata = GPU.Statistics.MetadataReadBytes;
					var Read = GPU.BufferReadBytes - GPU.Statistics.PickReadBytes;
					var Copy = GPU.BufferCopyBytes;
					Mouse(SDL.EventType.MouseButtonDown, Noop, Capture: false);
					Mouse(SDL.EventType.MouseMotion, At(new Vector3(6.5f, 4.5f, 0)), Capture: false);
					Mouse(SDL.EventType.MouseButtonUp, At(new Vector3(6.5f, 4.5f, 0)), Capture: false);
					Check(GPU.Statistics.ValidationReadBytes == Validation && GPU.Statistics.MetadataReadBytes == Metadata && GPU.BufferReadBytes - GPU.Statistics.PickReadBytes == Read && GPU.BufferCopyBytes == Copy, "Transform preview performed forbidden GPU transfers.");
				}
				
				// The primary tile also binds the combined modifier to a secondary button.
				Reset(0);
				var Tile = Context.State.ElementRectsPrev[new("selection-tool-transform")];
				var TileCenter = new Vector2(Tile.Pos.X + Tile.Size.X / 2, Tile.Pos.Y + Tile.Size.Y / 2);
				Mouse(SDL.EventType.MouseButtonDown, TileCenter, 3);
				Mouse(SDL.EventType.MouseButtonUp, TileCenter, 3);
				Draw();
				Check(S.MouseTools.Bindings[2]?.Tool == mVoxelToolCatalog.tTool.TransformSelection, "Right-clicking the transform tile did not bind it.");
				mVoxelMouseBindings.Assign(S, mVoxelToolCatalog.tTool.Selection, 1);
				Draw();
				var RightStart = At(new Vector3(4.5f, 3.5f, 0));
				var RightEnd = At(new Vector3(6.5f, 4.5f, 0));
				var RightHistory = S.History.Index;
				Mouse(SDL.EventType.MouseButtonDown, RightStart, 3);
				Check(S.Selection.Transform?.Handle.Kind == mVoxelSelection.tHandleKind.Scale, "The assigned right button did not grab a scale handle.");
				Mouse(SDL.EventType.MouseMotion, RightEnd, 3);
				Mouse(SDL.EventType.MouseButtonUp, RightEnd, 3);
				Check(S.History.Index == RightHistory + 1 && S.Selection.Tool == mVoxelSelection.tTool.Select && S.MouseTools.Bindings[2]?.Tool == mVoxelToolCatalog.tTool.TransformSelection, "Right-button transformation lost its binding, history or the other selection tool.");
				
				if (Screenshots != null)
				{
					Reset(0);
					var Corner = At(new Vector3(4.5f, 3.5f, 0));
					var Center = At(Vector3.Zero);
					var Start = Corner + Vector2.Normalize(Corner - Center) * 19;
					var Offset = Start - Center;
					var End = Center + new Vector2(Offset.X * MathF.Cos(.4f) - Offset.Y * MathF.Sin(.4f), Offset.X * MathF.Sin(.4f) + Offset.Y * MathF.Cos(.4f));
					Mouse(SDL.EventType.MouseButtonDown, Start);
					Mouse(SDL.EventType.MouseMotion, End);
					Directory.CreateDirectory(Screenshots);
					Draw();
					var Target = SDL.CreateTexture(Context.Renderer, SDL.PixelFormat.ARGB8888, SDL.TextureAccess.Target, 1280, 800);
					
					try
					{
						SDL.SetRenderTarget(Context.Renderer, Target);
						SDL.SetRenderScale(Context.Renderer, Context.Scale, Context.Scale);
						Draw();
						var Surface = SDL.RenderReadPixels(Context.Renderer, null);
						
						try { Check(Surface != IntPtr.Zero && SDL.SaveBMP(Surface, Path.Combine(Screenshots, "selection-transform-" + (Native ? "gpu" : "software") + ".bmp")), "Transform screenshot failed."); }
						finally { if (Surface != IntPtr.Zero) { SDL.DestroySurface(Surface); } }
					}
					finally { SDL.SetRenderTarget(Context.Renderer, IntPtr.Zero); SDL.DestroyTexture(Target); }
					
					mVoxelPointer.Cancel(S);
				}
			}
		}
		finally { Directory.Delete(Folder, true); }
		
		return Checks;
		void Check(tBool Value, tText Message) { if (!Value) { throw new Exception(Message); } Checks++; }
	}
}