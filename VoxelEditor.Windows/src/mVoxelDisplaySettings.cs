using System;
using System.IO;
using ImGUI;
using ImGUI.SDL3;
using static mVoxelEditorWin;
using static mPixelUpscale;

internal static class mVoxelDisplaySettings
{
	internal enum tKind { Voxel, Scene, Thumbnails, Preview, VoxelSpace }
	internal readonly record struct tOptions(
		tText Pattern,
		mVoxelZoom.tZoomMode ZoomMode,
		mVoxelRenderer.tShadowMode ShadowMode,
		tBool DepthOutlines = false,
		tBool Smoothing = true,
		tBool PointLights = true,
		tFilter PixelFilter = tFilter.Block
	);
	internal sealed class tProfile
	{
		internal tText Pattern = "Patterns4_6x9.txt";
		internal mVoxelZoom.tZoomMode ZoomMode;
		internal mVoxelRenderer.tShadowMode ShadowMode = mVoxelRenderer.tShadowMode.Soft;
		internal tBool DepthOutlines;
		internal tBool Smoothing = true;
		internal tBool PointLights = true;
		internal tFilter PixelFilter;
		internal tOptions Snapshot(tText aDirectory) => new(Path.GetFullPath(Path.Combine(aDirectory, Pattern)), ZoomMode, ShadowMode, DepthOutlines, Smoothing, PointLights, PixelFilter);

		internal void CopyFrom(tProfile aSource)
		{
			Pattern = aSource.Pattern;
			ZoomMode = aSource.ZoomMode;
			ShadowMode = aSource.ShadowMode;
			DepthOutlines = aSource.DepthOutlines;
			Smoothing = aSource.Smoothing;
			PointLights = aSource.PointLights;
			PixelFilter = aSource.PixelFilter;
		}
	}

	internal static tKind Document(tWindowState aState) => aState.Scene == null ? tKind.Voxel : tKind.Scene;

	internal static tProfile Active(tWindowState aState) =>
	aState.Scene != null ? aState.Settings.Scene : aState.HeldScaling.HasValue ? aState.Settings.VoxelSpace : aState.Settings.Voxel;

	internal static void DrawDocument(mRef.tRef<tUIPanel> aPanel, tWindowState aState)
	{
		var Kind = Document(aState);
		
		if (Kind == tKind.Voxel)
		{
			aPanel.AddListH(
				S => S with { MinSpacing = 6 },
				Row =>
				{
					foreach (var (Space, Label) in new[] { (false, "Editing"), (true, "Space preview") })
					{
						if (Row.AddButton(new(Space ? "display-profile-space" : "display-profile-editing"), Label, S => S with { BackgroundStyle = S.BackgroundStyle with { Color = aState.EditSpaceDisplay == Space ? new(30, 131, 188) : new(35, 50, 63) } })) { aState.EditSpaceDisplay = Space; }
					}
				}
			);
			
			if (aState.EditSpaceDisplay) { Kind = tKind.VoxelSpace; }
		}

		DrawProfile(aPanel, aState, Kind);
	}

	internal static void Draw(mRef.tRef<tUIPanel> aPanel, tWindowState aState)
	{
		var Settings = aState.Settings;
		aPanel.AddText("DISPLAY BY AREA", a => a with { Color = new(248, 216, 105) });
		
		aPanel.AddListWrappedH(
			a => a with { ListStyle = a.ListStyle with { MinSpacing = 6, Padding = new(0, 0, 32, 0) } },
			Row =>
			{
				foreach (var (Kind, Label) in new[] { (tKind.Voxel, "Voxel editor"), (tKind.VoxelSpace, "Voxel editor (Space)"), (tKind.Scene, "Scenes / Groups"), (tKind.Thumbnails, "Thumbnails"), (tKind.Preview, "Preview") })
				{
					if (Row.AddButton(new("settings-profile-" + Kind), Label, Style => Style with { BackgroundStyle = Style.BackgroundStyle with { Color = Settings.DisplayContext == Kind ? new(30, 131, 188) : new(35, 50, 63) } })) { Settings.DisplayContext = Kind; }
				}
			}
		);
		
		var Selected = Settings.DisplayContext;
		DrawProfile(aPanel, aState, Selected);

		aPanel.AddText(
			Selected switch
			{
				tKind.Voxel => "Applies while editing a voxel item.",
				tKind.VoxelSpace => "Applies while holding Space in a voxel tab.",
				tKind.Scene => "Applies to all open and new scene/group tabs.",
				tKind.Thumbnails => "Applies to small images in the library, file picker, and item lists.",
				_ => "Applies to the large item preview in both sidebars.",
			}
		);

		if (Selected is tKind.Thumbnails or tKind.Preview)
		{
			aPanel.AddText("Pixel: fit image. Voxel: fixed zoom levels.");
		}
	}

	internal static void DrawProfile(mRef.tRef<tUIPanel> aPanel, tWindowState aState, tKind aKind)
	{
		var Settings = aState.Settings;
		var Profile = Settings.Profile(aKind);
		var InDocument = aState.WorkspaceTab == mVoxelWorkspace.tTab.Document;
		var Prefix = InDocument ? "display-" : "settings-";
		if (InDocument && aKind == tKind.Scene) { aPanel.AddText("All scene / group tabs"); }
		aPanel.AddText("Shadows");
		
		aPanel.AddListH(
			a => a with { MinSpacing = 6 },
			Row =>
			{
				foreach (var (Mode, Label) in new[] { (mVoxelRenderer.tShadowMode.Off, "Off"), (mVoxelRenderer.tShadowMode.Hard, "Hard"), (mVoxelRenderer.tShadowMode.Soft, "Soft") })
				{
					if (Row.AddButton(new(Prefix + "shadow-" + Mode), Label, Style => Style with { BackgroundStyle = Style.BackgroundStyle with { Color = Profile.ShadowMode == Mode ? new(30, 131, 188) : new(35, 50, 63) } })) { mVoxelWorkspace.SetShadowMode(aState, Mode, aKind); }
				}
			}
		);
		
		if (mVoxelChrome.Button(aPanel, aState, Prefix + "zoom", mVoxelIcons.tIcon.ZoomIn, "Zoom mode", "Change zoom mode", false, aCaption: Profile.ZoomMode.ToString(), aHeight: 28))
		{
			mVoxelWorkspace.SetZoomMode(aState, Profile.ZoomMode == mVoxelZoom.tZoomMode.Pixel ? mVoxelZoom.tZoomMode.Voxel : mVoxelZoom.tZoomMode.Pixel, aKind);
		}

		if (Profile.ZoomMode == mVoxelZoom.tZoomMode.Pixel)
		{
			aPanel.AddText("Pixel upscale");
			
			aPanel.AddListWrappedH(
				S => S with { ListStyle = S.ListStyle with { MinSpacing = 6, Padding = new(0, 0, InDocument ? 24 : 32, 0) } },
				Row =>
				{
					foreach (var Filter in Enum.GetValues<tFilter>())
					{
						var Label = Filter == tFilter.Hq3x ? "HQ3x" : Filter.ToString();
						if (Row.AddButton(new(Prefix + "pixel-filter-" + Filter), Label, S => S with { BackgroundStyle = S.BackgroundStyle with { Color = Profile.PixelFilter == Filter ? new(30, 131, 188) : new(35, 50, 63) } })) { Profile.PixelFilter = Filter; }
					}
				}
			);
		}
		
		if (mVoxelChrome.Button(aPanel, aState, Prefix + "depth-outlines", mVoxelIcons.tIcon.Outline, "Depth outlines", "Toggle depth outlines", Profile.DepthOutlines, aCaption: "Outlines", aHeight: 28))
		{
			Profile.DepthOutlines = !Profile.DepthOutlines;
		}

		if (mVoxelChrome.Button(aPanel, aState, Prefix + "smoothing", mVoxelIcons.tIcon.Smoothing, "Smoothing", "Toggle voxel smoothing", Profile.Smoothing, aCaption: "Smoothing", aHeight: 28))
		{
			Profile.Smoothing = !Profile.Smoothing;
		}

		if (aKind is not (tKind.Voxel or tKind.VoxelSpace) && mVoxelChrome.Button(aPanel, aState, Prefix + "point-lights", mVoxelIcons.tIcon.Light, "Point lights", "Toggle scene point lights", Profile.PointLights, aCaption: "Point lights", aHeight: 28))
		{
			Profile.PointLights = !Profile.PointLights;
		}
		
		if (aKind == tKind.Voxel && mVoxelChrome.Button(aPanel, aState, Prefix + "quad-view", mVoxelIcons.tIcon.QuadView, "Four views", "Toggle four views | Ctrl+Alt+Q", Settings.QuadView, aCaption: "Four views", aHeight: 28))
		{
			if (InDocument) { mVoxelQuadView.Toggle(aState); }
			else { Settings.QuadView = !Settings.QuadView; }
		}
		
		aPanel.AddText("Pattern");
		
		aPanel.AddListWrappedH(
			a => a with { ListStyle = a.ListStyle with { MinSpacing = 6, Padding = new(0, 0, InDocument ? 24 : 32, 0) } },
			Row =>
			{
				foreach (var File in mVoxelPatternUI.Files(aState))
				{
					if (Row.AddButton(new(Prefix + "pattern-" + File.Name), Path.GetFileNameWithoutExtension(File.Name).Replace("Patterns", "").Replace("_", ": "), Style => Style with { BackgroundStyle = Style.BackgroundStyle with { Color = Path.GetFileName(Profile.Pattern) == File.Name ? new(30, 131, 188) : new(35, 50, 63) } })) { mVoxelWorkspace.SetPattern(aState, File, aKind); }
				}
			}
		);
		
		if (aState.Patterns.Error.Length > 0) { aPanel.AddText(aState.Patterns.Error, a => a with { Color = new(255, 128, 128) }); }
	}
}