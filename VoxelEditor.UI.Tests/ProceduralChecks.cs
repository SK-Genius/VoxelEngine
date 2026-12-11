using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mV3;
using static mVoxelEditorWin;
using static mVoxelRenderer;
using static mVoxelShapes;

internal static class ProceduralChecks
{
	internal static tInt32 Run(mUIContext.tUIContext Context, tText? Screenshots)
	{
		var Checks = 0;
		var Expected = new Dictionary<tText, tInt32[]>();
		var Registry = mVoxelProcedural.Registry;
		Check(Registry.Errors.Count == 0 && Registry.Plugins.Select(P => P.Descriptor.Id).Order().SequenceEqual(new[] { "box", "cone", "cylinder", "sphere" }), "The four shape plugins did not load from plugin/shapes: " + tText.Join(" | ", Registry.Errors));
		
		foreach (var P in Registry.Plugins)
		{
			var Values = new tValues(P.Descriptor);
			var Filled = Voxelize(P, Values, V3(16));
			Check(Filled.Cast<tColor>().Any(C => C.Value == 73) && Filled.Cast<tColor>().Any(C => C.Value == 38), "A shape lost its outside or inside material: " + P.Descriptor.Id);
			Values["filled"] = tValue.Bool(false);
			var Hollow = Voxelize(P, Values, V3(16));
			Check(Count(Hollow) > 0 && Count(Hollow) < Count(Filled), "Hollow geometry did not remove the interior: " + P.Descriptor.Id);
			Values["wall"] = tValue.Int(0);
			try { Voxelize(P, Values, V3(16)); throw new Exception("Invalid wall thickness was accepted."); } catch (ArgumentException) { Checks++; }
		}
		
		var Folder = Path.Combine(Path.GetTempPath(), "VoxelShapes-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);
		SDL.GetWindowSize(Context.Window, out var Width, out var Height);
		SDL.SetWindowSize(Context.Window, 1600, 1100);
		
		try
		{
			foreach (var Native in new[] { false, true })
			{
				Console.WriteLine("Procedural shapes and bounding boxes: " + (Native ? "GPU" : "Software"));
				using var S = new tWindowState { ActiveDocument = -1, Editor = mVoxelEditor.Create(V2(640), 1), UIRenderer = Context.Renderer };
				S.File.AssetsDirectory = S.Settings.Folder = Folder;
				var Source = mVoxelSprite.Create(32);
				Source[1, 1, 1] = RGB(4, 0, 0);
				mVoxelDocuments.Add(S, Source, null);
				S.Settings.Voxel.ShadowMode = tShadowMode.Off;
				S.Settings.BackgroundColor = V3(24, 35, 48);
				if (Native) { ToggleRenderer(S); }
				void Draw(mUIInput.tSnapshot? Input = null) { mVoxelEditorUI.Draw(S, Context, Input ?? mUIInput.tSnapshot.Empty); }
				void Invoke(tText Id) { Context.QueueUIAutomationRequest(new(new(Id), mUIAutomationShared.tAction.Invoke, null)); Draw(); Draw(); }
				void Set(tText Id, tText Value) { Context.QueueUIAutomationRequest(new(new(Id), mUIAutomationShared.tAction.SetValue, Value)); Draw(); Draw(); }
				Vector2 Center(tText Id) { var R = Context.State.ElementRectsPrev[new(Id)]; return new(R.Pos.X + R.Size.X / 2, R.Pos.Y + R.Size.Y / 2); }
				
				void Mouse(SDL.EventType Type, Vector2 At)
				{
					SDL.RenderCoordinatesToWindow(Context.Renderer, At.X, At.Y, out var X, out var Y);
					var E = new SDL.Event { Type = (tNat32)Type };
					
					if (Type == SDL.EventType.MouseMotion) { E.Motion.X = X; E.Motion.Y = Y; }
					else { E.Button.X = X; E.Button.Y = Y; E.Button.Button = 1; E.Button.Clicks = 1; }
					
					S.Events.Enqueue(E);
					Draw();
				}
				
				void Key(SDL.Keycode Key, SDL.Keymod Mod = SDL.Keymod.None)
				{
					var E = new SDL.Event { Type = (tNat32)SDL.EventType.KeyDown };
					E.Key.Key = Key;
					E.Key.Mod = Mod;
					S.Events.Enqueue(E);
					Draw(mUIInput.tSnapshot.Empty with { KeysPressed = [Key] });
				}
				
				Vector2 At(Vector3 P)
				{
					var R = Context.State.ElementRectsPrev[new("voxel-view-" + S.QuadView.Active)];
					return new Vector2(R.Pos.X, R.Pos.Y) + mVoxelSelection.ProjectHandle(P, S.Editor.RenderEnv.Camera, S.Editor.Canvas.Size, S.DisplayZoom, V2((tInt32)R.Size.X, (tInt32)R.Size.Y), S.Editor.ViewCenter);
				}
				
				Draw();
				Invoke("panel-Shapes");
				var BeforeBindings = S.MouseTools.Bindings.ToArray();
				var Start = Center("shape-item-sphere");
				var Drop = Center("viewport");
				Mouse(SDL.EventType.MouseButtonDown, Start);
				Mouse(SDL.EventType.MouseMotion, Drop);
				Mouse(SDL.EventType.MouseButtonUp, Drop);
				Draw();
				Check(S.Procedural.Draft?.Plugin.Descriptor.Id == "sphere" && mVoxelQuadView.Enabled(S), "Dragging a shape did not create an editable four-view draft.");
				Check(Count(S.Editor.TargetBlock) == 1 && !S.History.CanUndo && S.MouseTools.Bindings.SequenceEqual(BeforeBindings), "A procedural preview changed the base model, history or mouse bindings.");
				var D = S.Procedural.Draft!;
				D.Min = V3(-8);
				D.Size = V3(16);
				mVoxelProcedural.Rebuild(S);
				
				for (var Pane = 0; Pane < 3; Pane++)
				{
					mVoxelQuadView.FrameAll(S);
					mVoxelQuadView.Activate(S, Pane);
					S.Mouse = null;
					Draw();
					var (U, V) = mVoxelSelection.PlaneAxes(Pane);
					var P = mVoxelShapeGizmo.Min(D) + mVoxelShapeGizmo.Size(D) / 2;
					P[U] += mVoxelShapeGizmo.Size(D)[U] / 2f;
					var OldSize = D.Size;
					var A = At(P);
					var B = P;
					B[U] += 3;
					Mouse(SDL.EventType.MouseMotion, A);
					Mouse(SDL.EventType.MouseButtonDown, A);
					Check(S.Pointer.Kind == mVoxelPointer.tKind.ShapeTransform, "A bounding-box edge did not start a mouse resize in pane " + Pane);
					Mouse(SDL.EventType.MouseMotion, At(B));
					Mouse(SDL.EventType.MouseButtonUp, At(B));
					Check(mVoxelPlaneEditing.Component(D.Size, U) > mVoxelPlaneEditing.Component(OldSize, U), "Resizing an edge did not regenerate shape dimensions in pane " + Pane);
					var SavedMin = D.Min;
					var SavedSize = D.Size;
					var C = mVoxelShapeGizmo.Min(D) + mVoxelShapeGizmo.Size(D) / 2;
					Mouse(SDL.EventType.MouseMotion, At(C));
					Mouse(SDL.EventType.MouseButtonDown, At(C));
					var Move = C;
					Move[V] += 2;
					Mouse(SDL.EventType.MouseMotion, At(Move));
					Check(D.Min != SavedMin, "Dragging inside the bounding box did not move the shape.");
					Key(SDL.Keycode.Escape);
					Check(D.Min == SavedMin && D.Size == SavedSize && S.Procedural.Draft == D && !S.History.CanUndo, "Escape did not restore the pending bounding-box drag.");
				}
				
				Invoke("shape-param-filled");
				Check(!D.Values.Flag("filled"), "The plugin flag control did not change shell mode.");
				Set("shape-value-wall", "3");
				Check(D.Values.Int("wall") == 3 && D.Error.Length == 0, "The plugin integer control did not apply wall thickness.");
				Invoke("shape-param-axis");
				Check(D.Values.Choice("axis") == "X", "The plugin choice control did not change axis.");
				
				for (var Pane = 0; Pane < 4; Pane++)
				{
					mVoxelQuadView.Activate(S, Pane);
					S.Mouse = null;
					S.Editor.MousePos = V2(-1);
					Draw();
					NativeCapture.Read(S);
					
					if (Native) { Check(Expected[Pane.ToString()].SequenceEqual(S.Pixels), "Procedural preview pixels differ between software and GPU in pane " + Pane); }
					else { Expected[Pane.ToString()] = S.Pixels.ToArray(); }
				}
				
				mVoxelDocuments.Add(S, mVoxelSprite.Create(16), null);
				Draw();
				Check(S.Procedural.Draft == null, "A new document inherited another document's procedural draft.");
				mVoxelDocuments.Activate(S, 0);
				Draw();
				Check(S.Procedural.Draft == D, "Switching documents lost the procedural draft.");
				Key(SDL.Keycode.F11);
				Key(SDL.Keycode.F11);
				Check(S.Procedural.Draft == D && !S.History.CanUndo, "Changing the UI layout changed the procedural draft.");
				Capture();
				Context.QueueUIAutomationRequest(new(new("shape-param-axis"), mUIAutomationShared.tAction.Focus, null));
				Draw();
				var AxisChoice = D.Values.Choice("axis");
				Key(SDL.Keycode.KpEnter);
				Check(D.Values.Choice("axis") == AxisChoice, "Keypad Enter also activated the previously focused axis button.");
				var FinalCount = Count(S.Editor.TargetBlock);
				Check(S.Procedural.Draft == null && FinalCount > 1 && S.History.Index == 1 && S.Editor.TargetBlock[1, 1, 1] == Source[1, 1, 1], "Applying the shape failed to preserve the base model as one undo step.");
				Key(SDL.Keycode.Z, SDL.Keymod.Ctrl);
				Check(Count(S.Editor.TargetBlock) == 1 && S.History.Index == 0, "Undo did not remove the entire procedural addition.");
				Key(SDL.Keycode.Z, SDL.Keymod.Ctrl | SDL.Keymod.Shift);
				Check(Count(S.Editor.TargetBlock) == FinalCount, "Redo did not restore the procedural addition.");
				Invoke("shape-item-cone");
				Check(S.Procedural.Draft?.Values.Int("tip") == 0 && Context.UIAutomation.Nodes.Any(N => N.Id == new tUIId("shape-value-tip")), "Plugin-specific parameters were not generated from the descriptor.");
				Context.QueueUIAutomationRequest(new(new("shape-value-tip"), mUIAutomationShared.tAction.Focus, null));
				Draw();
				Set("shape-value-tip", "10");
				Key(SDL.Keycode.Escape);
				Check(S.Procedural.Draft?.Values.Int("tip") == 0, "Escape did not restore the value at the start of the field edit.");
				Context.QueueUIAutomationRequest(new(new("shape-value-tip"), mUIAutomationShared.tAction.Focus, null));
				Draw();
				Set("shape-value-tip", "10");
				Key(SDL.Keycode.A, SDL.Keymod.Ctrl);
				Key(SDL.Keycode.Return);
				Check(S.Procedural.Draft != null && S.Procedural.Draft.Values.Int("tip") == 10, "Global shape commands stole parameter text input.");
				Key(SDL.Keycode.Escape);
				Key(SDL.Keycode.Escape);
				Check(S.Procedural.Draft == null && Count(S.Editor.TargetBlock) == FinalCount && S.History.Index == 1, "Canceling a draft changed document geometry or history.");
				Invoke("shape-item-box");
				Key(SDL.Keycode.A, SDL.Keymod.Ctrl);
				Check(S.Procedural.Draft == null && mVoxelSelection.HasSelection(S) && mVoxelSelection.Merged(S)[1, 1, 1] == Source[1, 1, 1], "Selection commands lost the base model or an active procedural draft.");
				mVoxelSelection.Release(S);
				Invoke("shape-item-cylinder");
				S.File.Path = Path.Combine(Folder, "shape_Result.van");
				mVoxelEditorFiles.Save(S, Context);
				Check(S.Procedural.Draft == null && File.Exists(S.File.Path) && Count(mVoxelSprite.Load(S.File.Path)) == Count(S.Editor.TargetBlock), "Saving did not commit and serialize the visible shape draft.");
				if (S.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer Gpu) { Check(Gpu.Statistics.MetadataReadBytes == 0 && Gpu.BufferCopyBytes == 0, "Procedural previews used forbidden GPU transfers."); }
				
				void Capture()
				{
					if (Screenshots == null) { return; }
					Directory.CreateDirectory(Screenshots);
					SDL.GetCurrentRenderOutputSize(Context.Renderer, out var W, out var H);
					var Target = SDL.CreateTexture(Context.Renderer, SDL.PixelFormat.ARGB8888, SDL.TextureAccess.Target, W, H);
					
					try
					{
						if (Target == IntPtr.Zero || !SDL.SetRenderTarget(Context.Renderer, Target)) { throw new Exception(SDL.GetError()); }
						SDL.SetRenderScale(Context.Renderer, Context.Scale, Context.Scale);
						Draw();
						var Surface = SDL.RenderReadPixels(Context.Renderer, null);
						
						try { Check(Surface != IntPtr.Zero && SDL.SaveBMP(Surface, Path.Combine(Screenshots, "shapes-" + Native + ".bmp")), "Shape UI screenshot failed."); }
						finally { if (Surface != IntPtr.Zero) { SDL.DestroySurface(Surface); } }
					}
					finally { SDL.SetRenderTarget(Context.Renderer, IntPtr.Zero); SDL.DestroyTexture(Target); }
				}
			}
		}
		finally { SDL.SetWindowSize(Context.Window, Width, Height); Directory.Delete(Folder, true); }
		
		return Checks;
		static tInt32 Count(tColor[,,] Voxels) => Voxels.Cast<tColor>().Count(C => !C.IsEmpty());
		void Check(tBool Value, tText Message) { if (!Value) { throw new Exception(Message); } Checks++; }
	}
}