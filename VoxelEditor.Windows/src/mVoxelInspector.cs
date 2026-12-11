using System;
using ImGUI;
using ImGUI.SDL3;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class mVoxelInspector
{
	internal static void Properties(mRef.tRef<tUIPanel> aP, tWindowState aState, mUIContext.tUIContext Context)
	{
		aP.AddText(mVoxelDocuments.TypeLabel(aState), S => S with { Color = new(160, 190, 211) });
		mVoxelEditorFiles.DrawToolbar(aP, aState, Context);
		if (aState.Scene != null) { return; }
		if (aState.Procedural.Draft != null) { aP.AddText("Apply or cancel the shape draft."); if (mVoxelChrome.Button(aP, aState, "shape-properties", mVoxelIcons.tIcon.Shapes, "Shape parameters", "Shape parameters")) { mVoxelPanels.Select(aState, mVoxelPanels.tPanel.Shapes); } return; }
		if (aState.MeshImport != null) { aP.AddText("Mesh import draft"); return; }
		if (!mVoxelEditorCommands.IsVoxelItem(aState)) { return; }
		mVoxelThumbnails.Draw(aP, aState.Previews.GetCurrent(Context.Renderer, aState.Editor.TargetBlock, aState.Editor.Revision), "sprite-preview", "Preview of the current voxel model", 280, 280);
		var Tags = mVoxelMetadata.Identity(aState.File.Path is { } Path ? mVoxelLibrary.Info(Path) : null);
		mVoxelMetadata.Draw(aP, "asset-metadata", Tags, 280, mVoxelMetadata.Height(Tags, 280, aP.RequireOpenPanel()), aState.PreviewTags);
		var Mode = CustomColors(aState.Editor.TargetBlock).SmoothMode;
		if (mVoxelChrome.Button(aP, aState, "model-smoothing", mVoxelIcons.tIcon.Smoothing, "Change smoothing mode", "Change smoothing mode of this voxel item", Mode != tSmoothingMode.Off, aCaption: "Smooth: " + SmoothingName(Mode))) { mVoxelEditorCommands.ToggleSmoothing(aState); }
		aState.ShowScale = mVoxelEditorUI.Section(aP, "upscale", "Scale", aState.ShowScale);
		if (aState.ShowScale) { DrawScale(aP, aState); }
	}

	internal static void Lighting(mRef.tRef<tUIPanel> aP, tWindowState aState)
	{
		aP.AddText("Direction");

		aP.AddListH(
			aS => aS with { MinSpacing = 4 },
			aRow =>
			{
				if (mVoxelChrome.Button(aRow, aState, "light-left", mVoxelIcons.tIcon.Left, "Rotate light left", "Rotate light left | Middle-drag: rotate light"))
				{
					aState.LightDirection -= 1f / 37;
					SetLight(aState);
				}
				
				if (mVoxelChrome.Button(aRow, aState, "light-right", mVoxelIcons.tIcon.Right, "Rotate light right", "Rotate light right | Middle-drag: rotate light"))
				{
					aState.LightDirection += 1f / 37;
					SetLight(aState);
				}
				
				if (mVoxelChrome.Button(aRow, aState, "light-up", mVoxelIcons.tIcon.Up, "Raise light", "Raise light"))
				{
					aState.LightHeight = Math.Clamp(aState.LightHeight + 1f / 18, -1, 1);
					SetLight(aState);
				}
				
				if (mVoxelChrome.Button(aRow, aState, "light-down", mVoxelIcons.tIcon.Down, "Lower light", "Lower light"))
				{
					aState.LightHeight = Math.Clamp(aState.LightHeight - 1f / 18, -1, 1);
					SetLight(aState);
				}
			}
		);

		mVoxelLightingUI.Draw(aP, aState);
	}

	internal static void Diagnostics(mRef.tRef<tUIPanel> aP, tWindowState aState)
	{
		mVoxelBugReports.DrawTools(aP, aState);
		var Renderer = aState.Editor.RenderEnv.Renderer?.Name ?? "Software";
		
		for (var Start = 0; Start < Renderer.Length; Start += 34)
		{
			aP.AddText(Renderer.Substring(Start, Math.Min(34, Renderer.Length - Start)));
		}
		
		mVoxelTimingPanel.Draw(aP, aState);

		var Modes = new[]
		{
			(tDebugRenderMode.None, "F1 Image"),
			(tDebugRenderMode.Deep, "F2 Depth"),
			(tDebugRenderMode.Normal, "F3 Normals"),
			(tDebugRenderMode.Pos, "F4 Position"),
			(tDebugRenderMode.PosBits, "F5 PosBits"),
			(tDebugRenderMode.Pattern, "F6 Pattern"),
			(tDebugRenderMode.Lightmap, "F8 Lightmap"),
		};

		for (var Row = 0; Row < (Modes.Length + 1) / 2; Row += 1)
		{
			var RowIndex = Row;

			aP.AddListH(
				aS => aS with { MinSpacing = 4 },
				aRow =>
				{
					for (var Column = 0; Column < 2; Column += 1)
					{
						if (RowIndex * 2 + Column >= Modes.Length)
						{
							break;
						}
						
						var (Mode, Label) = Modes[RowIndex * 2 + Column];

						if (
							aRow.AddButton(
								new($"debug-{Mode}"),
								Label,
								aS =>
								aS with
								{
									MinWidth = 136,
									BackgroundStyle = aS.BackgroundStyle with
									{
										Color =
										aState.Editor.DebugRenderMode == Mode
										? new(30, 131, 188)
										: new(35, 50, 63),
									},
								}
							)
						)
						{
							aState.Editor.DebugRenderMode = Mode;
						}
					}
				}
			);
		}

		var Mouse = aState.Editor.MousePos;
		aP.AddText($"Pixel: {Mouse.X}, {Mouse.Y}");

		if (aState.Scene == null && Mouse.IsInRange(mV2.V2(), aState.Editor.Canvas.Size - mV2.V2(1)))
		{
			var Pos = aState.Editor.Pick(Mouse);
			aP.AddText($"Voxel: {Pos.X}, {Pos.Y}, {Pos.Z}");
			var Pixel = aState.Editor.RenderEnv.GetPixel(aState.Editor.Canvas, Mouse);
			aP.AddText($"Depth: {Pixel.Depth}");
			aP.AddText($"Color value: {Pixel.Color.Value}");
		}

		for (var Start = 0; Start < aState.RendererError.Length; Start += 34)
		{
			aP.AddText(
				aState.RendererError.Substring(Start, Math.Min(34, aState.RendererError.Length - Start)),
				aS => aS with { Color = new(255, 128, 128) }
			);
		}
	}

	private static void DrawScale(mRef.tRef<tUIPanel> aPanel, tWindowState aState)
	{
		var Factor = 0;
		
		aPanel.AddListH(
			S => S with { MinSpacing = 6 },
			Row =>
			{
				Row.AddText("N");
				Row.AddTextInput(new("model-blocky-factor"), ref aState.ScaleFactor, "Factor", S => S with { Length = 56, FieldHeight = 32 });
				tInt32.TryParse(aState.ScaleFactor, out Factor);
				UpscaleButton(Row, "model-scale-blocky", "Nx Blocky", tSmoothingMode.Off, Factor);
			}
		);
		
		UpscaleButton(aPanel, "model-scale2-shrink", "2x Smooth Shrink", tSmoothingMode.Shrink2);
		UpscaleButton(aPanel, "model-scale2-extend", "2x Smooth Extend", tSmoothingMode.Expand2);
		UpscaleButton(aPanel, "model-scale3-smooth", "3x Smooth Shrink", tSmoothingMode.Shrink3);
		UpscaleButton(aPanel, "model-scale3-stay", "3x Smooth Stay", tSmoothingMode.Stay3);
		UpscaleButton(aPanel, "model-scale3-extend", "3x Smooth Extend", tSmoothingMode.Expand3);

		aPanel.AddText("Downscale by N");
		
		aPanel.AddListH(
			S => S with { MinSpacing = 4 },
			Row =>
			{
				DownscaleButton(Row, "model-downscale-shrink", mVoxelDownscale.tMode.Shrink);
				DownscaleButton(Row, "model-downscale-stay", mVoxelDownscale.tMode.Stay);
				DownscaleButton(Row, "model-downscale-expand", mVoxelDownscale.tMode.Expand);
			}
		);

		void UpscaleButton(mRef.tRef<tUIPanel> aRow, tText aId, tText aLabel, tSmoothingMode aMode, tInt32 aFactor = 2)
		{
			var Edge = aState.Editor.TargetBlock.GetLength(0);
			var Target = mVoxelEditorCommands.UpscaleEdge(aState, aMode, aFactor);
			
			var Hint = Target > 0
			? ScaleHint(aLabel, Edge, Target)
			: aMode == tSmoothingMode.Off && mVoxelSprite.cMaxEdge / Edge >= 2
			? $"Enter a whole number from 2 to {mVoxelSprite.cMaxEdge / Edge} for N."
			: $"Upscaling would exceed {mVoxelSprite.cMaxEdge} voxels per edge.";
			
			var Icon = aMode == tSmoothingMode.Off ? mVoxelIcons.tIcon.Voxel : mVoxelIcons.tIcon.Smoothing;
			
			if (mVoxelChrome.Button(aRow, aState, aId, Icon, aLabel, Hint, aEnabled: Target > 0, aCaption: aLabel))
			{
				mVoxelEditorCommands.Upscale(aState, aMode, aFactor);
			}
		}

		void DownscaleButton(mRef.tRef<tUIPanel> aRow, tText aId, mVoxelDownscale.tMode aMode)
		{
			var Edge = aState.Editor.TargetBlock.GetLength(0);
			var Target = mVoxelEditorCommands.DownscaleEdge(aState, Factor);
			var Label = $"Downscale {aMode}";
			
			var Hint = Target > 0
			? ScaleHint(Label, Edge, Target)
			: Edge == 1
			? "The model is already one voxel wide."
			: "Enter a whole number of 2 or greater for N.";

			if (mVoxelChrome.Button(aRow, aState, aId, mVoxelIcons.tIcon.Down, Label, Hint, aEnabled: Target > 0, aCaption: aMode.ToString()))
			{
				mVoxelEditorCommands.Downscale(aState, Factor, aMode);
			}
		}

		tText ScaleHint(tText aLabel, tInt32 aFrom, tInt32 aTo) =>
		$"{aLabel} | {aFrom} -> {aTo} voxels per edge" + (aState.Animation is { Clip.Frames.Count: > 1 } ? " (all frames)" : "");
	}

}