using System;
using System.IO;
using System.Linq;
using static mVoxelEditorWin;
using static mVoxelRenderer;
using static mVoxelZoom;

internal static class mVoxelZoomUI
{
	internal readonly record struct tScaling(
		tZoomMode Mode,
		tInt32 PatternScale,
		tInt32 PixelZoom,
		tReal32 VoxelViewScale,
		tReal32? SceneZoom
	);

	internal readonly record struct tSpaceView(
		tScaling Scaling,
		FileInfo Pattern,
		tShadowMode Shadow,
		tInt32 Direction,
		tInt32 Angle,
		mVoxelQuadView.tViewSettings[]? Panes
	);
	
	private static readonly tReal32[] cLevels = [1f / 81, 1f / 27, 1f / 9, 1f / 3, 1, 2, 3, 4, 6, 9, 12, 18, 27, 36];
	private const tInt32 cMinSceneLevel = -80;
	private const tInt32 cMaxSceneLevel = 35;

	// Level zero is 1:1. Each step changes the numerator or denominator by one.
	private static tReal32 SceneScale(tInt32 aLevel) => aLevel < 0 ? 1f / (1 - aLevel) : 1 + aLevel;

	private static tInt32 SceneLevel(tReal32 aScale, tBool aFit = false)
	{
		var Scale = Math.Clamp(aScale, SceneScale(cMinSceneLevel), SceneScale(cMaxSceneLevel));
		var Level = (tInt32)MathF.Round(Scale < 1 ? 1 - 1 / Scale : Scale - 1, MidpointRounding.AwayFromZero);
		return aFit && SceneScale(Level) > Scale ? Level - 1 : Level;
	}

	internal static void BeginSmooth(tWindowState aState)
	{
		if (!mVoxelEditorCommands.IsVoxelItem(aState) || aState.HeldScaling.HasValue)
		{
			return;
		}
		
		var Profile = aState.Settings.VoxelSpace;
		var Env = aState.Editor.RenderEnv;
		
		aState.HeldScaling = new(
			Capture(aState),
			Env.PatternFileWatcher.File,
			aState.Editor.Shadow.Mode,
			Env.Dir,
			Env.Angle,
			mVoxelQuadView.CaptureViewSettings(aState)
		);
		
		var Pattern = new FileInfo(Path.GetFullPath(Profile.Pattern, AppContext.BaseDirectory));
		mVoxelPatternUI.Select(aState, Pattern);
		aState.Editor.Shadow.Mode = Profile.ShadowMode;
		aState.Editor.ShowSmoothing = Profile.Smoothing;
		ApplySpaceZoom(aState);
	}

	internal static void ApplySpaceZoom(tWindowState aState)
	{
		var Mode = aState.Settings.VoxelSpace.ZoomMode;
		if (aState.Editor.ZoomMode != Mode) { Toggle(aState); }
		mVoxelQuadView.SetZoomMode(aState, Mode);
	}

	internal static void EndSmooth(tWindowState aState)
	{
		aState.Editor.ShowSmoothing = aState.Scene == null && aState.Settings.Voxel.Smoothing;
		
		if (aState.HeldScaling is not { } Original)
		{
			return;
		}
		
		aState.HeldScaling = null;
		var PatternChanged = !tText.Equals(aState.Editor.RenderEnv.PatternFileWatcher.File.FullName, Original.Pattern.FullName, StringComparison.OrdinalIgnoreCase);
		
		if (PatternChanged)
		{
			mVoxelPatternUI.Select(aState, Original.Pattern);
			aState.Editor.RenderEnv.Dir = Original.Direction;
			aState.Editor.RenderEnv.Angle = Original.Angle;
			aState.Editor.RenderEnv._Update();
		}

		mVoxelQuadView.RestoreViewSettings(aState, Original.Panes, PatternChanged);
		Restore(aState, Original.Scaling);
		aState.Editor.Shadow.Mode = Original.Shadow;
	}

	internal static tScaling Capture(tWindowState aState) => new(aState.Editor.ZoomMode, aState.Editor.RenderEnv.PatternScale, aState.Editor.Zoom, aState.VoxelViewScale, aState.Scene?.Zoom);

	internal static void Restore(tWindowState aState, tScaling Scaling)
	{
		aState.Editor.ZoomMode = Scaling.Mode;
		aState.Editor.Zoom = Scaling.PixelZoom;
		aState.VoxelViewScale = Scaling.VoxelViewScale;
		
		if (aState.Scene is { } Scene && Scaling.SceneZoom is { } Zoom)
		{
			Scene.Zoom = Zoom;
		}
		
		if (aState.Editor.RenderEnv.PatternScale != Scaling.PatternScale)
		{
			aState.Editor.RenderEnv._SetScale(Scaling.PatternScale)._Update();
		}

		if (aState.Scene != null) { Normalize(aState); }
	}

	internal static void Toggle(tWindowState aState)
	{
		var Total = aState.ViewZoom * aState.Editor.RenderEnv.PatternScale;
		aState.Editor.ZoomMode = aState.Editor.ZoomMode == tZoomMode.Pixel ? tZoomMode.Voxel : tZoomMode.Pixel;

		if (aState.Scene != null || aState.Editor.ZoomMode == tZoomMode.Voxel)
		{
			SetSceneScale(aState, Total);
		}
		else
		{
			aState.Editor.RenderEnv._SetScale(1)._Update();
			SetViewZoom(aState, Total);
		}
	}

	private static void SetViewZoom(tWindowState aState, tReal32 aZoom)
	{
		aState.Editor.Zoom = 1;

		if (aState.Scene is { } Scene)
		{
			Scene.Zoom = aZoom;
		}
		else
		{
			aState.VoxelViewScale = aZoom;
		}
	}

	internal static void SetSceneScale(tWindowState aState, tReal32 aTotal, tBool aFit = false)
	{
		var Total = Math.Clamp(aTotal, cLevels[0], cLevels[^1]);
		
		var Level = aState.Scene != null ? SceneScale(SceneLevel(Total, aFit))
		: aFit ? cLevels.Last(a => a <= Total) : cLevels.First(a => a >= Total - .000001f);
		
		var Scale = aState.Editor.ZoomMode == tZoomMode.Voxel ? (tInt32)MathF.Max(1, Level) : 1;
		
		if (aState.Editor.RenderEnv.PatternScale != Scale)
		{
			aState.Editor.RenderEnv._SetScale(Scale)._Update();
		}
		
		SetViewZoom(aState, Level / Scale);
	}

	internal static void StepScene(tWindowState aState, tInt32 aCount)
	{
		Normalize(aState);

		if (aState.Scene != null)
		{
			var Level = SceneLevel(aState.ViewZoom * aState.Editor.RenderEnv.PatternScale);
			SetSceneScale(aState, SceneScale((tInt32)Math.Clamp((tInt64)Level + aCount, cMinSceneLevel, cMaxSceneLevel)));
		}
		else if (aState.Editor.ZoomMode == tZoomMode.Pixel)
		{
			SetViewZoom(aState, Math.Clamp(aState.ViewZoom * MathF.Pow(1.25f, aCount), cLevels[0], 36));
		}
		else
		{
			var Total = aState.ViewZoom * aState.Editor.RenderEnv.PatternScale;
			var Index = Enumerable.Range(0, cLevels.Length).MinBy(a => Math.Abs(cLevels[a] - Total));
			SetSceneScale(aState, cLevels[Math.Clamp(Index + aCount, 0, cLevels.Length - 1)]);
		}
	}

	internal static void Normalize(tWindowState aState)
	{
		if (aState.Scene != null || aState.Editor.ZoomMode == tZoomMode.Voxel)
		{
			SetSceneScale(aState, aState.ViewZoom * aState.Editor.RenderEnv.PatternScale);
		}
		else
		{
			if (aState.Editor.RenderEnv.PatternScale != 1)
			{
				aState.Editor.RenderEnv._SetScale(1)._Update();
			}
			
			SetViewZoom(aState, Math.Clamp(aState.ViewZoom, cLevels[0], 36));
		}
	}
}