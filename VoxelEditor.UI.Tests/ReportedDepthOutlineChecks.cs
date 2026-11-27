using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mV3;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class ReportedDepthOutlineChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext, tText aReport, tText? aScreenshots)
	{
		var Checks = 0;
		var StatePath = Path.Combine(aReport, "state.jni");
		Dictionary<tText, mJNI.tEntry> Tree(mJNI.tEntry Entry) => mJNI.ParseTree(Entry.Lines, StatePath);
		tText Text(Dictionary<tText, mJNI.tEntry> Fields, tText Key) => mJNI.ToText(Fields[Key].Lines);
		tInt32 Integer(Dictionary<tText, mJNI.tEntry> Fields, tText Key) => tInt32.Parse(Text(Fields, Key), CultureInfo.InvariantCulture);
		tV3 Vector(mJNI.tEntry Entry) { var Fields = Tree(Entry); return V3(Integer(Fields, "x"), Integer(Fields, "y"), Integer(Fields, "z")); }
		var Fields = mJNI.ParseTree(mJNI.ToLines(File.ReadAllText(StatePath)), StatePath);
		var Active = Tree(Fields["documents"]).Values.Select(Tree).Single(Doc => Text(Doc, "active") == "true");
		var View = Tree(Active["view"]);
		var Window = Tree(Fields["window"]);
		var Snapshot = Path.Combine(aReport, Text(Active, "snapshot"));
		var Pattern = Path.Combine(Path.GetDirectoryName(Snapshot)!, Path.GetFileName(Text(View, "pattern")));
		var Source = mVoxelSprite.Load(Snapshot);
		var Report = mJNI.ParseTree(mJNI.ToLines(File.ReadAllText(Path.Combine(aReport, "report.jni"))), aReport);
		var Rectangle = Tree(Report["annotations"]).Values.Select(Tree).FirstOrDefault(Annotation => Text(Annotation, "tool") == "Rectangle");
		var Points = Rectangle == null ? [] : Tree(Rectangle["points"]).Values.Select(Tree).ToArray();
		tReal32 Coordinate(tInt32 Index, tText Axis) => tReal32.Parse(Text(Points[Index], Axis), CultureInfo.InvariantCulture);
		var Crop = Tree(Report["crop"]);
		var Left = Rectangle == null ? Integer(Crop, "x") : MathF.Min(Coordinate(0, "x"), Coordinate(1, "x"));
		var Right = Rectangle == null ? Left + Integer(Crop, "width") : MathF.Max(Coordinate(0, "x"), Coordinate(1, "x"));
		var Top = Rectangle == null ? Integer(Crop, "y") : MathF.Min(Coordinate(0, "y"), Coordinate(1, "y"));
		var Bottom = Rectangle == null ? Top + Integer(Crop, "height") : MathF.Max(Coordinate(0, "y"), Coordinate(1, "y"));
		SDL.GetWindowSize(aContext.Window, out var Width, out var Height);
		SDL.SetWindowSize(aContext.Window, Integer(Window, "windowWidth"), Integer(Window, "windowHeight"));
		tInt32[]? Software = null;
		tInt32[]? SoftwarePlain = null;
		
		try
		{
			foreach (var Native in new[] { false, true })
			{
				Console.WriteLine("Reported depth outlines: " + (Native ? "GPU" : "Software"));
				using var State = new tWindowState { ActiveDocument = -1, Editor = mVoxelEditor.Create(V2(720, 640), 1), UIRenderer = aContext.Renderer };
				mVoxelDocuments.Add(State, CloneVoxels(Source), Snapshot);
				if (Native) { ToggleRenderer(State); }
				mVoxelWorkspace.SetPattern(State, new(Pattern));
				State.Editor.RenderEnv.Dir = Integer(View, "dir");
				State.Editor.RenderEnv.Angle = Integer(View, "angle");
				State.Editor.RenderEnv._SetScale(Integer(View, "patternScale"))._SetLightDirection(Vector(View["lightDirection"]))._Update();
				State.Editor.ZoomMode = Enum.Parse<mVoxelZoom.tZoomMode>(Text(View, "zoomMode"));
				State.Editor.Zoom = Integer(View, "zoom");
				State.VoxelViewScale = tReal32.Parse(Text(View, "voxelViewScale"), CultureInfo.InvariantCulture);
				State.Editor.ViewCenter = Vector(View["viewCenter"]);
				State.Editor.MousePos = V2(-1);
				State.Editor.Shadow.Mode = tShadowMode.Off;
				void Draw() { mVoxelEditorUI.Draw(State, aContext, mUIInput.tSnapshot.Empty); NativeCapture.Read(State); }
				State.Settings.DepthOutlines = false;
				Draw();
				var Plain = State.Pixels.ToArray();
				State.Settings.DepthOutlines = true;
				Draw();
				var Canvas = State.Editor.Canvas;
				var DepthStep = State.Editor.RenderEnv.Camera.M.Z.Abs().Max();
				var ReportMatrix = Tree(Tree(View["camera"])["m"]);
				Check(State.Editor.RenderEnv.Camera.M.Z == Vector(ReportMatrix["z"]), "The report camera was not reconstructed.");
				var Found = 0;
				var Widened = 0;
				
				for (var X = 1; X < Canvas.Size.X - 1; X++)
				{
					for (var Y = 1; Y < Canvas.Size.Y - 1; Y++)
					{
						var DeviceX = (cSidebarWidth + (State.ViewportSize.X - Canvas.Size.X * State.DisplayZoom) / 2 + X * State.DisplayZoom) * aContext.Scale;
						var DeviceY = (cTabHeight + (State.ViewportSize.Y - Canvas.Size.Y * State.DisplayZoom) / 2 + (Canvas.Size.Y - 1 - Y) * State.DisplayZoom) * aContext.Scale;
						if (DeviceX < Left || DeviceX > Right || DeviceY < Top || DeviceY > Bottom || Canvas.Color[X, Y].IsEmpty()) { continue; }
						var Depth = Canvas.Deep[X, Y];
						var Neighbors = new[] { Canvas.Deep[X - 1, Y], Canvas.Deep[X + 1, Y], Canvas.Deep[X, Y - 1], Canvas.Deep[X, Y + 1] };
						var I = Y * Canvas.Size.X + X;
						
						if (Rectangle != null)
						{
							if (!Neighbors.Any(D => D != tInt16.MaxValue && D - Depth == DepthStep)) { continue; }
							Check(Plain[I] != State.Pixels[I], "A one-voxel edge inside the report annotation is missing.");
							Found++;
						}
						else if (Plain[I] != State.Pixels[I])
						{
							Found++;
							if (Neighbors.All(D => D != tInt16.MaxValue && Math.Abs(D - Depth) < DepthStep / 2)) { Widened++; }
						}
					}
				}
				
				Console.WriteLine($"Replay: scale={aContext.Scale}, canvas={Canvas.Size}, viewport={State.ViewportSize}, zoom={State.DisplayZoom}, radius={State.Editor.RenderEnv.DepthOutlineRadius256 / 256f}, depthStep={DepthStep}, annotatedEdges={Found}, widened={Widened}.");
				if (Rectangle == null) { Check(Widened > 0, "The reported high-zoom boundary is still only one pixel wide."); }
				
				if (Native)
				{
					var Differences = Enumerable.Range(0, Plain.Length).Where(I => Software![I] != State.Pixels[I]).ToArray();
					Console.WriteLine($"Pixel differences: plain={SoftwarePlain!.Zip(Plain).Count(P => P.First != P.Second)}, outlines={Differences.Length}.");
					foreach (var I in Differences.Take(4)) { Console.WriteLine($"At {I % Canvas.Size.X},{I / Canvas.Size.X}: plain {SoftwarePlain![I]:x8}/{Plain[I]:x8}, outlined {Software![I]:x8}/{State.Pixels[I]:x8}."); }
				}
				else { Software = State.Pixels.ToArray(); SoftwarePlain = Plain; }
				
				if (aScreenshots != null)
				{
					Directory.CreateDirectory(aScreenshots);
					SDL.GetCurrentRenderOutputSize(aContext.Renderer, out var W, out var H);
					var Target = SDL.CreateTexture(aContext.Renderer, SDL.PixelFormat.ARGB8888, SDL.TextureAccess.Target, W, H);
					
					try
					{
						if (Target == IntPtr.Zero || !SDL.SetRenderTarget(aContext.Renderer, Target)) { throw new Exception(SDL.GetError()); }
						SDL.SetRenderScale(aContext.Renderer, aContext.Scale, aContext.Scale);
						Draw();
						var Surface = SDL.RenderReadPixels(aContext.Renderer, null);
						
						try { Check(Surface != IntPtr.Zero && SDL.SaveBMP(Surface, Path.Combine(aScreenshots, "reported-outlines-" + (Native ? "GPU" : "Software") + ".bmp")), "Report verification screenshot failed."); }
						finally { if (Surface != IntPtr.Zero) { SDL.DestroySurface(Surface); } }
					}
					finally { SDL.SetRenderTarget(aContext.Renderer, IntPtr.Zero); SDL.DestroyTexture(Target); }
				}
				
				Check(Found > 0 && State.History.Index == 0 && State.Editor.Revision == 0, "The annotated depth boundary was not exercised or changed history.");
				if (Native) { Check(Software!.SequenceEqual(State.Pixels), "Software/GPU disagree on the reported depth outlines."); }
			}
		}
		finally { SDL.SetWindowSize(aContext.Window, Width, Height); }
		
		return Checks;
		void Check(tBool Value, tText Message) { if (!Value) { throw new Exception(Message); } Checks++; }
	}
}