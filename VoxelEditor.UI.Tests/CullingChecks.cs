using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using ImGUI.SDL3;
using static mV2;
using static mV3;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class CullingChecks
{
	internal static tInt32 Benchmark(mUIContext.tUIContext aContext, tInt32 aScale = 6, tBool aFitted = false)
	{
		var Assets = EditorTestCommands.AssetDirectory("Wohnhaus.venv");

		foreach (var Native in new[] { false, true })
		{
			using var State = new tWindowState
			{
				ShowView = true,
				ShowLighting = true,
				ShowDebug = true,
				ShowObjects = true,
				ShowColorDefaults = true,
				Editor = mVoxelEditor.Create(V2(640, 480), 1),
				UIRenderer = aContext.Renderer,
			};
			
			State.File.AssetsDirectory = Assets;
			State.Editor.MousePos = V2(-1);
			SetIsometricView(State);
			
			mVoxelDocuments.Add(
				State,
				mVoxelSprite.Create(1),
				null,
				new()
				{
					NeedsFit = false,
					Center = V3(105, 293, 28),
					Data = mVoxelEnvironment.Load(Path.Combine(Assets, "Wohnhaus.venv")),
				}
			);
			
			if (Native)
			{
				ToggleRenderer(State);
			}
			
			var Gpu = State.Editor.RenderEnv.Renderer as mGpuResidentRenderer.tRenderer;
			
			void Draw()
			{
				RenderFrame(State, aContext, V2(640, 480));
				
				if (State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer Active)
				{
					Active.ReadPixel(V2(320, 240));
				}
			}
			
			Draw();
			
			if (aFitted)
			{
				State.Scene!.Zoom = .125f;
				State.Editor.ZoomMode = mVoxelZoom.tZoomMode.Voxel;
			}
			
			var Before = Gpu?.Statistics.SpriteBuilds ?? 0;
			var Start = Stopwatch.GetTimestamp();
			State.Editor.RenderEnv._SetScale(aScale)._Update();
			var Patterns = Stopwatch.GetElapsedTime(Start).TotalMilliseconds;
			Start = Stopwatch.GetTimestamp();
			Draw();
			var Cold = Stopwatch.GetElapsedTime(Start).TotalMilliseconds;
			var FrameSize = State.Editor.Canvas.Size;
			var VirtualFrame = FrameSize * State.Editor.RenderEnv.Camera.Step;

			var Visible = State
			.Scene!.Data.Instances.Where(
				a =>
				{
					var Bounds = mVoxelSceneEditor.AssetBounds(
						State.Scene.Linked[State.Scene.Data.Assets[a.AssetIndex]],
						mVoxelEnvironment.Orientation(a)
					);
					
					var Span = Bounds.Max - Bounds.Min;
					var D = Span + V3(1 - Span.X % 2, 1 - Span.Y % 2, 1 - Span.Z % 2);
					var Size = GetSpriteSize(D, State.Editor.RenderEnv.Camera.M);
					var P = V3(a.Position[0], a.Position[1], a.Position[2]) + Bounds.Min + D / 2 - State.Scene.Center;
					var Min = ((VirtualFrame - Size) >> 1) + (P * State.Editor.RenderEnv.Camera.M).XY();
					return Min.X < VirtualFrame.X && Min.Y < VirtualFrame.Y && Min.X + Size.X > 0 && Min.Y + Size.Y > 0;
				}
			)
			.ToArray();

			var Builds =
			Native && State.Editor.RenderEnv.Renderer != null
			? Gpu!.Statistics.SpriteBuilds - Before
			: State.Editor.RenderEnv.SpriteBuffer.Count + State.Editor.RenderEnv.SpriteClips.Count;
			
			var Times = new tReal64[5];
			
			for (var I = 0; I < Times.Length; I += 1)
			{
				Start = Stopwatch.GetTimestamp();
				Draw();
				Times[I] = Stopwatch.GetElapsedTime(Start).TotalMilliseconds;
			}
			
			Array.Sort(Times);
			
			Console.WriteLine(
				$"Zoom {aScale}x {(Native ? "GPU" : "software")}: {State.Scene.Data.Instances.Count} instances, {Visible.Length} intersecting, {Visible.Select(a => (a.AssetIndex, mVoxelEnvironment.Orientation(a))).Distinct().Count()} visible asset/rotations; render scale {State.Editor.RenderEnv.PatternScale}, frame {FrameSize}; patterns {Patterns:F2} ms; cold {Cold:F2} ms, warm median {Times[2]:F2} ms; sprite builds {Builds}; fallback={State.RendererError}."
			);
			
			if (Builds > Visible.Length)
			{
				throw new Exception("Zoom rasterized sprites outside the visible bounding boxes.");
			}
			
			if (
				Native
				&& (
					State.Editor.RenderEnv.Renderer is not mGpuResidentRenderer.tRenderer
					|| State.RendererError.Length > 0
				)
			)
			{
				throw new Exception("Zoom fell back to software: " + State.RendererError);
			}
		}

		return 0;
	}
}