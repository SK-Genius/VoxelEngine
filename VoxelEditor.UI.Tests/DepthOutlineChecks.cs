using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mV3;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class DepthOutlineChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext, tText? aScreenshots)
	{
		var Checks = DepthOutlineKernelChecks.Run();
		var Expected = new Dictionary<tText, tInt32[]>();
		var Folder = Path.Combine(Path.GetTempPath(), "VoxelDepthEdges-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);
		
		try
		{
			var Source = mVoxelSprite.Create(32);
			Source[0, 0, 0] = RGB(3, 3, 3);
			
			for (var X = 1; X < 20; X++)
			{
				for (var Y = 1; Y < 20; Y++)
				{
					var Top = X is >= 7 and <= 12 && Y is >= 7 and <= 12 ? 12 : X < 10 ? 2 : 3;
					for (var Z = 1; Z <= Top; Z++) { Source[X, Y, Z] = RGB(3, 3, 3); }
				}
			}
			
			CustomColors(Source).Smoothing = true;
			var ItemPath = Path.Combine(Folder, "edge_Item.van");
			mVoxelSprite.Save(ItemPath, Source);
			
			foreach (var Native in new[] { false, true })
			{
				Console.WriteLine("Depth outlines: " + (Native ? "GPU" : "Software"));
				using var State = new tWindowState { ActiveDocument = -1, Editor = mVoxelEditor.Create(V2(720, 640), 1), UIRenderer = aContext.Renderer, ShowAssets = false };
				State.File.AssetsDirectory = Folder;
				mVoxelDocuments.Add(State, CloneVoxels(Source), ItemPath);
				if (Native) { ToggleRenderer(State); }
				State.Editor.MousePos = V2(-1);
				State.Editor.RenderEnv.Dir = 0;
				State.Editor.RenderEnv.Angle = 0;
				State.Editor.Shadow.Mode = tShadowMode.Off;
				State.Editor.Zoom = 6;
				void Draw() { mVoxelEditorUI.Draw(State, aContext, mUIInput.tSnapshot.Empty); NativeCapture.Read(State); }
				void Space(tBool Down) { var E = new SDL.Event { Type = (tNat32)(Down ? SDL.EventType.KeyDown : SDL.EventType.KeyUp) }; E.Key.Key = SDL.Keycode.Space; State.Events.Enqueue(E); Draw(); }
				
				State.Settings.DepthOutlines = false;
				Draw();
				var Plain = State.Pixels.ToArray();
				var Depth = State.Editor.Canvas.Deep.Cast<tInt16>().ToArray();
				var Colors = State.Editor.Canvas.Color.Cast<tColor>().ToArray();
				var Normals = State.Editor.Canvas.Normal.Cast<(tInt8, tInt8)>().ToArray();
				var Picking = State.Editor.Canvas.PosBits.Cast<tNat8>().ToArray();
				if (Native && aScreenshots != null) { Capture("depth-outlines-off"); }
				State.Settings.DepthOutlines = true;
				Draw();
				var Outlined = State.Pixels.ToArray();
				var Canvas = State.Editor.Canvas;
				var Changed = Enumerable.Range(0, Plain.Length).Where(I => Plain[I] != Outlined[I]).ToArray();
				Check(Changed.Length > 0 && Changed.All(I => (Outlined[I] & 0xffffff) < (Plain[I] & 0xffffff) && !Canvas.Color[I % Canvas.Size.X, I / Canvas.Size.X].IsEmpty()), "Depth outlines must darken visible boundary pixels while preserving the background.");
				Check(Depth.SequenceEqual(Canvas.Deep.Cast<tInt16>()) && Colors.SequenceEqual(Canvas.Color.Cast<tColor>()) && Normals.SequenceEqual(Canvas.Normal.Cast<(tInt8, tInt8)>()) && Picking.SequenceEqual(Canvas.PosBits.Cast<tNat8>()), "Outlines changed depth, material, normals or picking information.");
				var BigStep = 0;
				var SmallStep = 0;
				var Interior = 0;
				tV2[] Neighbors = [V2(0, -2), V2(-1, -1), V2(1, -1), V2(-2, 0), V2(2, 0), V2(-1, 1), V2(1, 1), V2(0, 2)];
				
				for (var X = 2; X < Canvas.Size.X - 2; X++)
				{
					for (var Y = 2; Y < Canvas.Size.Y - 2; Y++)
					{
						var D = Canvas.Deep[X, Y];
						var NeighborDepths = Neighbors.Select(P => Canvas.Deep[X + P.X, Y + P.Y]).ToArray();
						if (D == tInt16.MaxValue || NeighborDepths.Contains(tInt16.MaxValue)) { continue; }
						var I = Y * Canvas.Size.X + X;
						
						if (NeighborDepths.Any(N => N - D > 20)) { Check(Plain[I] != Outlined[I], "A large internal depth jump has no foreground edge."); BigStep++; }
						else if (Neighbors.Any(P => Math.Abs(P.X) == 1 && Canvas.Deep[X + P.X, Y + P.Y] - D == 4)) { Check(Plain[I] != Outlined[I], "A one-voxel depth step at a diagonal sample has no foreground edge."); SmallStep++; }
						else if (NeighborDepths.All(N => N == D)) { Check(Plain[I] == Outlined[I], "Flat interiors acquired outlines."); Interior++; }
					}
				}
				
				Check(BigStep > 0 && SmallStep > 0 && Interior > 0, "The fixture must exercise large jumps, one-voxel steps and flat interiors.");
				if (Native && aScreenshots != null) { Capture("depth-outlines-on"); }
				var EdgePixel = Changed.First(I => I % Canvas.Size.X > 5 && I / Canvas.Size.X > 5 && I % Canvas.Size.X < Canvas.Size.X - 6 && I / Canvas.Size.X < Canvas.Size.Y - 6);
				State.Editor.EditMode = mVoxelEditor.tEditMode.Paint;
				State.Editor.MousePos = V2(EdgePixel % Canvas.Size.X, EdgePixel / Canvas.Size.X);
				State.Settings.DepthOutlines = false;
				Draw();
				var Cursor = State.Pixels.ToArray();
				State.Settings.DepthOutlines = true;
				Draw();
				Check(Enumerable.Range(-5, 11).All(D => Cursor[EdgePixel + D] == State.Pixels[EdgePixel + D] && Cursor[EdgePixel + D * Canvas.Size.X] == State.Pixels[EdgePixel + D * Canvas.Size.X]), "Outlines darkened the cursor overlay.");
				State.Editor.MousePos = V2(-1);
				State.Editor.EditMode = mVoxelEditor.tEditMode.Build;
				Space(true);
				var Smooth = State.Pixels.ToArray();
				State.Settings.DepthOutlines = false;
				Draw();
				Check(State.Editor.RenderEnv.DepthOutlineThreshold == 0 && Smooth.SequenceEqual(State.Pixels), "Depth outlines leaked into the held smoothing preview.");
				State.Settings.DepthOutlines = true;
				Space(false);
				Check(Outlined.SequenceEqual(State.Pixels), "Releasing Space did not restore the outlined editing view.");
				State.Editor.DebugRenderMode = tDebugRenderMode.Normal;
				Draw();
				var Debug = State.Pixels.ToArray();
				State.Settings.DepthOutlines = false;
				Draw();
				Check(Debug.SequenceEqual(State.Pixels), "Outlines altered a debug buffer view.");
				State.Editor.DebugRenderMode = tDebugRenderMode.None;
				
				foreach (var (Pattern, Angle, Scale) in new[] { ("Patterns1_2x5.txt", 0, 1), ("Patterns2_3x7.txt", 2, 3), ("Patterns3_4x7.txt", 1, 1), ("Patterns4_6x9.txt", 3, 3) })
				{
					mVoxelWorkspace.SetPattern(State, new(Path.Combine(AppContext.BaseDirectory, Pattern)));
					State.Editor.RenderEnv.Dir = 1;
					State.Editor.RenderEnv.Angle = Angle;
					State.Editor.ZoomMode = mVoxelZoom.tZoomMode.Voxel;
					State.Editor.RenderEnv._SetScale(Scale)._Update();
					State.Editor.Zoom = 1;
					State.VoxelViewScale = 1;
					State.Settings.DepthOutlines = true;
					Draw();
					
					if (Native) { Check(Expected[Pattern].SequenceEqual(State.Pixels), "Software and GPU outlines differ for " + Pattern); }
					else { Expected[Pattern] = State.Pixels.ToArray(); }
				}

				State.Editor.RenderEnv.Dir = 2;
				State.Editor.RenderEnv.Angle = 3;
				State.Editor.ViewCenter = V3(-7, -4, -2);
				
				foreach (var Scale in new[] { 6, 12, 36 })
				{
					State.Editor.RenderEnv._SetScale(Scale)._Update();
					State.Settings.DepthOutlines = false;
					Draw();
					var ZoomPlain = State.Pixels.ToArray();
					State.Settings.DepthOutlines = true;
					Draw();
					var Key = "zoom-" + Scale;
					Check(!ZoomPlain.SequenceEqual(State.Pixels), "Zoomed depth boundaries were not exercised at scale " + Scale);
					
					if (Native) { Check(Expected[Key].SequenceEqual(State.Pixels), "Software/GPU differ at outline radius " + State.Editor.RenderEnv.DepthOutlineRadius256 / 256f); }
					else { Expected[Key] = State.Pixels.ToArray(); }
				}
				
				Check(State.Editor.Revision == 0 && State.History.Index == 0 && Source.Cast<tColor>().SequenceEqual(State.Editor.TargetBlock.Cast<tColor>()), "Changing outlines modified the source or document history.");
				mVoxelDocuments.Add(State, mVoxelSprite.Create(1), null, new() { NeedsFit = false, Data = new() { Assets = ["edge"], Instances = [new()] } });
				Draw();
				var Scene = State.Pixels.ToArray();
				State.Settings.DepthOutlines = false;
				Draw();
				Check(State.Editor.RenderEnv.DepthOutlineThreshold == 0 && Scene.SequenceEqual(State.Pixels), "Voxel editing outlines leaked into the scene editor.");
				
				void Capture(tText Name)
				{
					Directory.CreateDirectory(aScreenshots!);
					SDL.GetCurrentRenderOutputSize(aContext.Renderer, out var W, out var H);
					var Target = SDL.CreateTexture(aContext.Renderer, SDL.PixelFormat.ARGB8888, SDL.TextureAccess.Target, W, H);
					
					try
					{
						if (Target == IntPtr.Zero || !SDL.SetRenderTarget(aContext.Renderer, Target)) { throw new Exception(SDL.GetError()); }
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
		finally { Directory.Delete(Folder, true); }
		
		return Checks;
		void Check(tBool Value, tText Message) { if (!Value) { throw new Exception(Message); } Checks++; }
	}
}