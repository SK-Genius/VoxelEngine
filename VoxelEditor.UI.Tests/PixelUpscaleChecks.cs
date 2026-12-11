using System;
using System.Collections.Generic;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using static mV2;
using static mVoxelEditorWin;
using static mVoxelRenderer;
using static mPixelUpscale;

internal static class PixelUpscaleChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext)
	{
		var Checks = 0;
		void Check(tBool aValue, tText aMessage) { if (!aValue) { throw new Exception(aMessage); } Checks++; }
		var Source = mVoxelSprite.Create(8);

		for (var X = 0; X < 6; X++)
		for (var Y = 0; Y <= X; Y++)
		for (var Z = 0; Z <= (Y + X) % 3; Z++) { Source[X, Y, Z] = RGB(4, (tNat8)(X % 5), (tNat8)(Y % 3)); }

		var Screens = new Dictionary<(tFilter, tReal32), tInt32[]>();
		var Previews = new Dictionary<tFilter, tInt32[]>();
		var Filters = Enum.GetValues<tFilter>();
		var HqBuffer = Array.Empty<tInt32>();
		const tInt32 Black = unchecked((tInt32)0xff000000);
		const tInt32 White = -1;
		var Diagonal = new[] { Black, White, White, White, Black, White, White, White, Black };
		var Full = new tInt32[81];
		var Reduced = new tInt32[36];
		mPixelUpscale.Draw(Diagonal, V2(3), V2(), V2(3), Full, V2(9), V2(), V2(9), tFilter.Hq3x, false, ref HqBuffer);
		mPixelUpscale.Draw(Diagonal, V2(3), V2(), V2(3), Reduced, V2(6), V2(), V2(6), tFilter.Hq3x, false, ref HqBuffer);
		Check(Full[4 * 9 + 4] == Black && Full.Any(C => C != Black && C != White), "HQ3x did not preserve the centre and generate interpolated diagonal edges.");

		for (var Y = 0; Y < 6; Y++)
		for (var X = 0; X < 6; X++)
		{
			// A 2x output sample overlaps two 3x pixels per axis in a 2:1 ratio.
			var U = X * 3 / 2;
			var V = Y * 3 / 2;
			var A = X % 2 == 0 ? 2 : 1;
			var B = Y % 2 == 0 ? 2 : 1;
			
			var Sum = (Full[V * 9 + U] & 255) * A * B + (Full[V * 9 + U + 1] & 255) * (3 - A) * B
			+ (Full[(V + 1) * 9 + U] & 255) * A * (3 - B) + (Full[(V + 1) * 9 + U + 1] & 255) * (3 - A) * (3 - B);
			
			Check(Math.Abs((Reduced[Y * 6 + X] & 255) - (Sum + 4) / 9) <= 1, "HQ3x 2x output did not average the 3x samples.");
		}

		foreach (var Native in new[] { false, true })
		{
			Console.WriteLine("Pixel upscale: " + (Native ? "GPU" : "Software"));
			using var State = new tWindowState { Editor = mVoxelEditor.Create(V2(192, 144), 1), UIRenderer = aContext.Renderer, ShowAssets = false };
			mVoxelDocuments.Add(State, Source, null);
			InitializeRenderer(State, Native ? ["--renderer=gpu"] : ["--renderer=software"]);
			var Gpu = State.Editor.RenderEnv.Renderer as mGpuResidentRenderer.tRenderer;
			Check((Gpu != null) == Native, "Unexpected renderer: " + State.RendererError);
			State.ShowDisplaySettings = true;
			State.Settings.Voxel.ZoomMode = State.Editor.ZoomMode = mVoxelZoom.tZoomMode.Pixel;
			State.Settings.Voxel.DepthOutlines = false;
			State.Editor.MousePos = V2(-1);
			State.Editor.RenderEnv._SetScale(1)._Update();
			var Profile = State.Settings.Voxel;
			mVoxelEditorUI.Draw(State, aContext, mUIInput.tSnapshot.Empty);
			aContext.QueueUIAutomationRequest(new(new("display-pixel-filter-Hq3x"), mUIAutomationShared.tAction.Invoke, null));
			mVoxelEditorUI.Draw(State, aContext, mUIInput.tSnapshot.Empty);
			Check(Profile.PixelFilter == tFilter.Hq3x && State.History.Index == 0, "The display control did not select HQ3x independently of history.");

			foreach (var Zoom in new[] { 1.25f, 2f, 3f, 4f })
			{
				State.VoxelViewScale = Zoom;

				foreach (var Filter in Filters)
				{
					Profile.PixelFilter = Filter;
					var Reads = Gpu?.BufferReadBytes;
					var Validation = Gpu?.Statistics.ValidationReadBytes;
					var Copies = Gpu?.BufferCopyBytes;
					mVoxelQuadView.Render(State, aContext, V2(191, 149));
					var Surface = State.FilteredViews[4];
					Check(Surface.Active == (Filter != tFilter.Block), $"Unexpected presentation surface at {Zoom}x for {Filter}.");
					Check(Reads == Gpu?.BufferReadBytes && Validation == Gpu?.Statistics.ValidationReadBytes && Copies == Gpu?.BufferCopyBytes, "Pixel filtering copied or read back resident buffers.");
					Check(ReferenceEquals(State.Editor.RenderEnv.Renderer, Gpu) && State.History.Index == 0, "Pixel filtering changed renderer or document history.");
					if (Filter == tFilter.Block) { continue; }
					var Pixels = Gpu == null ? Surface.Pixels.ToArray() : Gpu.ReadTextureForValidation(mVoxelPixelPresentation.TextureHandle(Surface.Texture), Surface.Size);
					
					if (Native) { Check(Screens[(Filter, Zoom)].SequenceEqual(Pixels), $"CPU/GPU pixel filter mismatch for {Filter} at {Zoom}x."); }
					else { Screens.Add((Filter, Zoom), Pixels); }
				}
			}

			Check(!Screens[(tFilter.Hq3x, 2)].SequenceEqual(Screens[(tFilter.Bilinear, 2)]) && !Screens[(tFilter.Bicubic, 2)].SequenceEqual(Screens[(tFilter.Bilinear, 2)]), "Distinct filters produced the same image.");

			// Configure each fit path through its normal thumbnail cache.
			using var Cache = new mVoxelThumbnails.tCache();
			Cache.UseGpu(Native);
			
			foreach (var Filter in Filters)
			{
				Cache.Configure(new(System.IO.Path.Combine(AppContext.BaseDirectory, "Patterns4_6x9.txt"), mVoxelZoom.tZoomMode.Pixel, tShadowMode.Soft, PixelFilter: Filter));
				var Image = Cache.GetCurrent(aContext.Renderer, Source, 0);
				var Pixels = Image.ReadPixelsForValidation();
				Check(Pixels.Length == mVoxelThumbnails.cSize * mVoxelThumbnails.cSize, "Filtered preview did not produce the configured output.");
				
				if (Native) { Check(Previews[Filter].SequenceEqual(Pixels), $"CPU/GPU thumbnail fit mismatch for {Filter}."); }
				else { Previews.Add(Filter, Pixels); }
			}

			Check(!Previews[tFilter.Block].SequenceEqual(Previews[tFilter.Hq3x]), "HQ3x did not change fitted preview pixels.");
			Profile.PixelFilter = tFilter.Hq3x;
			mVoxelQuadView.Toggle(State);
			mVoxelQuadView.Layout(State, V2(392, 322));
			mVoxelQuadView.Render(State, aContext, V2(392, 322));
			Check(State.FilteredViews.Take(4).Any(View => View.Active), "Pixel filter did not reach the four-view editor.");
			mVoxelWorkspace.SetZoomMode(State, mVoxelZoom.tZoomMode.Voxel, mVoxelDisplaySettings.tKind.Voxel);
			mVoxelQuadView.Render(State, aContext, V2(392, 322));
			Check(State.FilteredViews.Take(4).All(View => !View.Active), "The filter affected voxel zoom.");
		}

		return Checks;
	}
}