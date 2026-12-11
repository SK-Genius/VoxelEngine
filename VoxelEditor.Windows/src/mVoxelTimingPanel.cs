using ImGUI;
using ImGUI.SDL3;
using static mVoxelEditorWin;
using static mVoxelFrameTimings;
using static mVoxelFrameTimings.tPhase;

internal static class mVoxelTimingPanel
{
	internal static void Draw(mRef.tRef<tUIPanel> aPanel, tWindowState aState)
	{
		var Timings = aState.FrameTimings;
		var Last = Timings.Latest;
		if (Last.Number == 0) { return; }
		var Peak = Timings.Slowest;
		aPanel.AddText($"Frame {Last.TotalMs:F2} ms / peak {Peak.TotalMs:F2}");
		if (aPanel.AddButton(new("diagnostics-frame-timings"), aState.ShowFrameTimings ? "Hide frame timings" : "Show frame timings")) { aState.ShowFrameTimings = !aState.ShowFrameTimings; }
		if (!aState.ShowFrameTimings) { return; }
		var Cpu = Last.CpuMilliseconds;
		var PeakCpu = Peak.CpuMilliseconds;
		var R = Last.Renderer;
		var P = Peak.Renderer;
		aPanel.AddText("Wall ms   last / slowest frame");
		Show($"Frame #{Last.Number}", Last.TotalMs, Peak.TotalMs);
		Show("Start-to-start", Last.FrameIntervalMs, Peak.FrameIntervalMs);
		Phase("Idle (60 FPS limit)", Idle);
		Phase("SDL input", InputPoll);
		Phase("Open requests", ExternalOpen);
		Phase("UI preparation", UiPrepare);
		Phase("UI layout (incl. viewport)", UiPanel);
		Phase("Editor input", EditorInput);
		Phase("Viewport render calls", Render);
		Phase("  Animation", Animation);
		Phase("  Scene/view preparation", ScenePrepare);
		Phase("  Point-light preparation", PointLights);
		Phase("  SDL flush", GpuFlush);
		Phase("  GPU render setup", GpuSetup);
		Phase("  GPU context / driver", GpuContext);
		Phase("  GPU timing queries", GpuTimingQueries);
		Phase("  GPU queue / cache builds", GpuQueue);
		Phase("  GPU frame submission", GpuSubmit);
		Phase("  SW geometry and shadows", SoftwareGeometry);
		Phase("  SW shade and overlays", SoftwareShade);
		Phase("  SW resolve and upload", SoftwareOutput);
		Phase("  Layer view", Layers);
		Phase("SDL draw / present", SdlDrawAndPresent);
		Phase("Settings", Settings);
		Phase("Window title", WindowTitle);
		Show("Other frame work", Other(Last), Other(Peak));
		Show("GC pauses (overlap)", Last.GcPauseMs, Peak.GcPauseMs);
		Show("GPU asset load (CPU)", Milliseconds(R.AssetLoadTicks), Milliseconds(P.AssetLoadTicks));
		Show("GPU sprite build (CPU)", Milliseconds(R.SpriteBuildTicks), Milliseconds(P.SpriteBuildTicks));
		Show("  Smoothing (CPU)", Milliseconds(R.SmoothingTicks), Milliseconds(P.SmoothingTicks));
		Show("GPU shadow build (CPU)", Milliseconds(R.ShadowBuildTicks), Milliseconds(P.ShadowBuildTicks));
		Show("GPU picking (CPU)", Milliseconds(R.PickTicks), Milliseconds(P.PickTicks));
		aPanel.AddText($"Builds S/M/H  {R.SpriteBuilds}/{R.SmoothingBuilds}/{R.ShadowBuilds}");
		aPanel.AddText($"Peak S/M/H  {P.SpriteBuilds}/{P.SmoothingBuilds}/{P.ShadowBuilds}");
		aPanel.AddText($"Voxel upload {R.VoxelUploadBytes / 1024d:F1} KiB");
		aPanel.AddText($"Slowest frame #{Peak.Number}");
		
		if (aState.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer Gpu)
		{
			if (aPanel.AddButton(new("diagnostics-gpu-timing"), aState.ProfileGpu ? "GPU timings: On" : "GPU timings: Off")) { aState.ProfileGpu = !aState.ProfileGpu; }
			
			if (aState.ProfileGpu && Gpu.LatestGpuProfile is { } Result)
			{
				aPanel.AddText($"GPU #{Result.Frame}  {Result.TotalMs:F2} ms");
				aPanel.AddText($"  Queue/build  {Result.QueueMs:F2}");
				aPanel.AddText($"  Composition  {Result.CompositionMs:F2}");
				aPanel.AddText($"  Shading  {Result.ShadeMs:F2}");
				aPanel.AddText($"  Postprocessing  {Result.PostMs:F2}");
			}
		}

		static tReal64 Other(tFrame aFrame)
		{
			var C = aFrame.CpuMilliseconds;

			var Accounted = C[(tInt32)InputPoll] + C[(tInt32)ExternalOpen] + C[(tInt32)Idle] + C[(tInt32)UiPrepare]
			+ C[(tInt32)UiPanel] + C[(tInt32)SdlDrawAndPresent] + C[(tInt32)Settings] + C[(tInt32)WindowTitle];

			return System.Math.Max(0, aFrame.TotalMs - Accounted);
		}

		void Phase(tText aName, tPhase aPhase) => Show(aName, Cpu[(tInt32)aPhase], PeakCpu[(tInt32)aPhase]);
		void Show(tText aName, tReal64 aLast, tReal64 aPeak) => aPanel.AddText($"{aName} {aLast:F2} / {aPeak:F2}");
	}
}