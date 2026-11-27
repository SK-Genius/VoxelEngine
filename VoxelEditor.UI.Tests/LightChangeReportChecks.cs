using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using ImGUI.SDL3;
using static mV2;
using static mV3;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class LightChangeReportChecks
{
	internal static tInt32 Run(mUIContext.tUIContext Context, tText Folder)
	{
		var SourceFolder = Path.Combine(Path.GetFullPath(Folder), "documents", "001");
		var CopyFolder = Path.Combine(Path.GetTempPath(), "VoxelLightReport-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(CopyFolder);
		using var Cleanup = new tTemporary(CopyFolder);
		
		foreach (var PathName in Directory.EnumerateFiles(SourceFolder))
		{
			var Target = Path.Combine(CopyFolder, Path.GetFileName(PathName));
			var Bytes = File.ReadAllBytes(PathName);
			
			if (mVoxelSprite.IsFile(PathName))
			{
				try { mVoxelSprite.Decode(Bytes); }
				catch (InvalidDataException)
				{
					var N = (int)Math.Round(Math.Cbrt(Bytes.Length - 2));
					if (!mVoxelSprite.IsEdge(N) || N * N * N + 2 != Bytes.Length) { throw; }
					var Voxels = mVoxelSprite.Create(N);
					for (var Z = 0; Z < N; Z++) for (var Y = 0; Y < N; Y++) for (var X = 0; X < N; X++) { Voxels[X, Y, Z] = new() { Value = Bytes[X + N * (Y + N * Z)] }; }
					var Colors = CustomColors(Voxels);
					Colors.First = new() { Value = (tNat8)(Bytes[^2] & 127) };
					Colors.Second = new() { Value = Bytes[^1] };
					Colors.Smoothing = (Bytes[^2] & 128) != 0;
					Bytes = mVoxelSprite.Encode(Voxels);
				}
			}
			
			File.WriteAllBytes(Target, Bytes);
		}
		
		var ScenePath = Path.Combine(CopyFolder, "Schule_Japan.venv");
		using var S = new tWindowState { ActiveDocument = -1, Editor = mVoxelEditor.Create(V2(720, 640), 1), UIRenderer = Context.Renderer, ShowAssets = false };
		S.File.AssetsDirectory = Path.GetDirectoryName(ScenePath)!;
		InitializeRenderer(S, []);
		mVoxelDocuments.Add(S, mVoxelSprite.Create(1), ScenePath, new() { Data = mVoxelEnvironment.Load(ScenePath), Center = V3(606, 439, 40), Zoom = .25063398f, NeedsFit = false, BaseHeight = 0, ShowAll = false });
		S.Editor.ZoomMode = mVoxelZoom.tZoomMode.Pixel;
		S.Editor.RenderEnv._LoadPatterns(new FileInfo(Path.Combine(AppContext.BaseDirectory, "Patterns4_6x9.txt")))._SetScale(1)._Update();
		S.Editor.RenderEnv.Dir = 10;
		S.Editor.RenderEnv.Angle = 2;
		S.Editor.RenderEnv._SetLightDirection(V3(-9, -3, -7))._Update();
		
		void Frame()
		{
			S.Scene!.LastScan = S.Clock.ElapsedMilliseconds;
			RenderFrame(S, Context, V2(1952, 1211));
		}
		
		Frame();
		if (S.Editor.RenderEnv.Renderer is not mGpuResidentRenderer.tRenderer Gpu) { throw new Exception(S.RendererError); }
		Gpu.ReadPixel(S.Editor.Canvas.Size / 2);
		for (var Warm = 0; Warm < 4; Warm++) { Frame(); Gpu.ReadPixel(S.Editor.Canvas.Size / 2); }
		if (S.Scene!.Error.Length != 0 || Gpu.Statistics.VisibleInstances == 0 || Gpu.Statistics.ShadowBuilds == 0) { throw new Exception("The report fixture did not render: " + S.Scene.Error); }
		Console.WriteLine($"Report: {S.Scene!.Data.Instances.Count} instances; canvas {S.Editor.Canvas.Size}; {Gpu.Name}");
		
		foreach (var Light in new[] { V3(-9, -3, -7), V3(-9, -2, -7), V3(-9, -1, -7), V3(-9, 0, -7), V3(-8, 1, -9), V3(-7, 2, -9), V3(-6, 3, -9), V3(-9, -3, -7) })
		{
			var Contexts = Counter(Gpu, "ContextActivations");
			var ShadowBuilds = Gpu.Statistics.ShadowBuilds;
			var SpriteBuilds = Gpu.Statistics.SpriteBuilds;
			var Uploads = Gpu.Statistics.VoxelUploadBytes;
			var Reads = Gpu.Statistics.ValidationReadBytes;
			S.Editor.RenderEnv._SetLightDirection(Light);
			var Start = Stopwatch.GetTimestamp();
			Frame();
			var Submit = Stopwatch.GetElapsedTime(Start).TotalMilliseconds;
			Gpu.ReadPixel(S.Editor.Canvas.Size / 2);
			var Complete = Stopwatch.GetElapsedTime(Start).TotalMilliseconds;
			Console.WriteLine($"Light {Light}: submit {Submit:F2} ms; complete {Complete:F2} ms; work {Counter(Gpu.Statistics, "FrameSpriteThreads") / 1000000d:F1}M sprite/{Counter(Gpu.Statistics, "FrameShadowThreads") / 1000000d:F1}M shadow; contexts +{Counter(Gpu, "ContextActivations") - Contexts}; shadows +{Gpu.Statistics.ShadowBuilds - ShadowBuilds}; sprites +{Gpu.Statistics.SpriteBuilds - SpriteBuilds}; upload +{Gpu.Statistics.VoxelUploadBytes - Uploads}; validation reads +{Gpu.Statistics.ValidationReadBytes - Reads}");
			if (Gpu.Statistics.SpriteBuilds != SpriteBuilds || Gpu.Statistics.VoxelUploadBytes != Uploads) { throw new Exception("Changing the light rebuilt camera sprites or uploaded voxel sources."); }
			if (Counter(Gpu, "ContextActivations") - Contexts > 2) { throw new Exception("Light changes switched graphics contexts per shadow entry."); }
			if (Gpu.Statistics.ValidationReadBytes != Reads || Gpu.Statistics.MetadataReadBytes != 0 || Gpu.BufferCopyBytes != 0) { throw new Exception("Light rotation introduced a GPU readback or copy."); }
		}
		
		return 8;
		static long Counter(object Value, string Name) => Convert.ToInt64(Value.GetType().GetField(Name)?.GetValue(Value) ?? Value.GetType().GetProperty(Name)?.GetValue(Value) ?? 0L);
	}
	private sealed class tTemporary(tText Folder) : IDisposable
	{
		public void Dispose() => Directory.Delete(Folder, true);
	}
}