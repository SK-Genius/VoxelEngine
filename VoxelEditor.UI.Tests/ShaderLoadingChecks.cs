using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mVoxelEditorWin;

internal static class ShaderLoadingChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext, tText? aScreenshots)
	{
		var Progress = new List<mGpuResidentRenderer.tShaderProgress>();
		using var State = new tWindowState { Editor = mVoxelEditor.Create(V2(720, 640), 1), UIRenderer = aContext.Renderer, ShowAssets = false };
		
		State.ShaderLoading = P =>
		{
			Progress.Add(P);
			State.ShaderProgress = P;
			mVoxelShaderLoading.Draw(aContext, P, false);
			if (aScreenshots == null || P.Current != "SmoothRaster") { return; }
			Directory.CreateDirectory(aScreenshots);
			SDL.GetCurrentRenderOutputSize(aContext.Renderer, out var W, out var H);
			var Target = SDL.CreateTexture(aContext.Renderer, SDL.PixelFormat.ARGB8888, SDL.TextureAccess.Target, W, H);
			
			try
			{
				if (Target == IntPtr.Zero || !SDL.SetRenderTarget(aContext.Renderer, Target)) { throw new Exception(SDL.GetError()); }
				mVoxelShaderLoading.Draw(aContext, P, false);
				var Surface = SDL.RenderReadPixels(aContext.Renderer, null);
				
				try { if (Surface == IntPtr.Zero || !SDL.SaveBMP(Surface, Path.Combine(aScreenshots, "shader-loading.bmp"))) { throw new Exception(SDL.GetError()); } }
				finally { if (Surface != IntPtr.Zero) { SDL.DestroySurface(Surface); } }
			}
			finally { SDL.SetRenderTarget(aContext.Renderer, IntPtr.Zero); SDL.DestroyTexture(Target); }
		};
		
		var Clock = Stopwatch.StartNew();
		ToggleRenderer(State);
		if (State.Editor.RenderEnv.Renderer is not mGpuResidentRenderer.tRenderer || State.RendererError.Length != 0) { throw new Exception("Loading progress broke GPU initialization: " + State.RendererError); }
		if (Progress.Count < 3 || Progress[0].Completed != 0 || Progress[^1].Completed != Progress[^1].Total || Progress[^1].Current.Length != 0 || State.RendererLoading) { throw new Exception("Shader loading progress did not complete."); }
		var Names = new HashSet<tText>();
		
		for (var I = 1; I < Progress.Count; I++)
		{
			var P = Progress[I];
			if (P.Completed < Progress[I - 1].Completed || P.Total != Progress[0].Total || P.Completed > P.Total) { throw new Exception("Shader loading counters are inconsistent."); }
			if (P.Current.Length > 0) { Names.Add(P.Current); }
		}
		
		if (Names.Count != Progress[^1].Total || !Names.Contains("SmoothRaster")) { throw new Exception("The loading screen omitted a shader name."); }
		Console.WriteLine($"Shader loading: {Progress[^1].Completed}/{Progress[^1].Total} compiled, {Clock.Elapsed.TotalMilliseconds:F0} ms, {Progress.Count} displayed progress states.");
		return Progress.Count + 3;
	}
}