using System;
using System.IO;
using ImGUI;
using ImGUI.SDL3;
using static mVoxelEditorWin;

internal static class mVoxelDisplaySettings
{
	internal enum tKind { Voxel, Scene, Thumbnails, Preview }
	internal readonly record struct tOptions(tText Pattern, mVoxelZoom.tZoomMode ZoomMode, mVoxelRenderer.tShadowMode ShadowMode, tBool DepthOutlines = false);
	internal sealed class tProfile
	{
		internal tText Pattern = "Patterns4_6x9.txt";
		internal mVoxelZoom.tZoomMode ZoomMode;
		internal mVoxelRenderer.tShadowMode ShadowMode = mVoxelRenderer.tShadowMode.Soft;
		internal tBool DepthOutlines;
		internal tOptions Snapshot(tText aDirectory) => new(Path.GetFullPath(Path.Combine(aDirectory, Pattern)), ZoomMode, ShadowMode, DepthOutlines);
	}

	internal static tKind Document(tWindowState aState) => aState.Scene == null ? tKind.Voxel : tKind.Scene;
	internal static void Draw(mRef.tRef<tUIPanel> aPanel, tWindowState aState)
	{
		var Settings = aState.Settings;
		aPanel.AddText("DISPLAY BY AREA", a => a with { Color = new(248, 216, 105) });
		
		aPanel.AddListH(
			a => a with { MinSpacing = 6 },
			Row =>
			{
				foreach (var (Kind, Label) in new[] { (tKind.Voxel, "Voxel editor"), (tKind.Scene, "Scenes / Groups"), (tKind.Thumbnails, "Thumbnails"), (tKind.Preview, "Preview") })
				{
					if (Row.AddButton(new("settings-profile-" + Kind), Label, Style => Style with { BackgroundStyle = Style.BackgroundStyle with { Color = Settings.DisplayContext == Kind ? new(30, 131, 188) : new(35, 50, 63) } })) { Settings.DisplayContext = Kind; }
				}
			}
		);
		
		var Profile = Settings.Profile(Settings.DisplayContext);
		
		aPanel.AddListH(
			a => a with { MinSpacing = 6 },
			Row =>
			{
				foreach (var (Mode, Label) in new[] { (mVoxelRenderer.tShadowMode.Off, "Off"), (mVoxelRenderer.tShadowMode.Hard, "Hard"), (mVoxelRenderer.tShadowMode.Soft, "Soft") })
				{
					if (Row.AddButton(new("settings-shadow-" + Mode), "Shadows: " + Label, Style => Style with { BackgroundStyle = Style.BackgroundStyle with { Color = Profile.ShadowMode == Mode ? new(30, 131, 188) : new(35, 50, 63) } })) { mVoxelWorkspace.SetShadowMode(aState, Mode); }
				}
			}
		);
		
		if (aPanel.AddButton(new("settings-zoom"), "Zoom mode: " + Profile.ZoomMode))
		{
			mVoxelWorkspace.SetZoomMode(aState, Profile.ZoomMode == mVoxelZoom.tZoomMode.Pixel ? mVoxelZoom.tZoomMode.Voxel : mVoxelZoom.tZoomMode.Pixel);
		}
		
		if (aPanel.AddButton(new("settings-depth-outlines"), "Outlines: " + (Profile.DepthOutlines ? "On" : "Off")))
		{
			Profile.DepthOutlines = !Profile.DepthOutlines;
		}
		
		if (Settings.DisplayContext == tKind.Voxel && aPanel.AddButton(new("settings-quad-view"), "Four views: " + (Settings.QuadView ? "On" : "Off")))
		{
			Settings.QuadView = !Settings.QuadView;
		}
		
		aPanel.AddText("Pattern");
		
		aPanel.AddListH(
			a => a with { MinSpacing = 6 },
			Row =>
			{
				foreach (var File in mVoxelPatternUI.Files(aState))
				{
					if (Row.AddButton(new("settings-pattern-" + File.Name), Path.GetFileNameWithoutExtension(File.Name).Replace("Patterns", "").Replace("_", ": "), Style => Style with { BackgroundStyle = Style.BackgroundStyle with { Color = Path.GetFileName(Profile.Pattern) == File.Name ? new(30, 131, 188) : new(35, 50, 63) } })) { mVoxelWorkspace.SetPattern(aState, File); }
				}
			}
		);
		
		aPanel.AddText(
			Settings.DisplayContext switch
			{
				tKind.Voxel => "Applies to all open and new voxel tabs.",
				tKind.Scene => "Applies to all open and new scene/group tabs.",
				tKind.Thumbnails => "Applies to small images in the library, file picker, and item lists.",
				_ => "Applies to the large item preview in both sidebars.",
			}
		);
		
		if (Settings.DisplayContext is tKind.Thumbnails or tKind.Preview)
		{
			aPanel.AddText("Pixel: fit image. Voxel: fixed zoom levels.");
		}
		
		if (aState.Patterns.Error.Length > 0) { aPanel.AddText(aState.Patterns.Error, a => a with { Color = new(255, 128, 128) }); }
	}
}