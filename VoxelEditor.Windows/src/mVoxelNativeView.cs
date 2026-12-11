using System;
using System.Diagnostics;
using System.Linq;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mV3;
using static mVoxelEditorWin;
using static mVoxelRenderer;
using static mVoxelFrameTimings.tPhase;

internal static class mVoxelNativeView
{
	internal static void Prepare(tWindowState aState, mGpuResidentRenderer.tRenderer aRenderer)
	{
		var Scene = aState.Scene!;
		Scene.ViewEnvironment = aState.Editor.RenderEnv;
		
		if (aState.Clock.ElapsedMilliseconds - Scene.LastScan > 1000)
		{
			mVoxelSceneEditor.Reload(aState);
		}

		foreach (var Linked in Scene.Linked.Values)
		{
			if (Linked.Group != null || Linked.Bounds.Count == 96) { continue; }
			var Info = aRenderer.GetAsset(Linked.Voxels, Linked.Modified);
			
			for (var R = 0; R < 96; R += 1)
			{
				Linked.Bounds[R] = Info.Bounds(R);
			}
		}

		foreach (var Item in mVoxelSceneEditor.RenderInstances(Scene))
		{
			if (mVoxelSceneEditor.VisibleAsset(Scene, Item) is not { } Linked || Linked.Bounds.Count > 0)
			{
				continue;
			}
			
			var Info = aRenderer.GetAsset(Linked.Voxels, Linked.Modified);
			
			for (var R = 0; R < 96; R++)
			{
				Linked.Bounds[R] = Info.Bounds(R);
			}
		}
	}

	internal static void Render(
		tWindowState aState,
		mUIContext.tUIContext aContext,
		mGpuResidentRenderer.tRenderer aRenderer,
		tV2 aSize
	)
	{
		var Timings = aState.FrameTimings;
		using (Timings.Measure(GpuFlush)) { SDL.FlushRenderer(aContext.Renderer); }
		var Setup = Stopwatch.GetTimestamp();
		var OutputSize = aSize / aState.Editor.RenderEnv.Camera.Samples;

		if (!aState.GpuSurface || aState.Texture == IntPtr.Zero || aState.TextureSize != OutputSize)
		{
			if (aState.Texture != IntPtr.Zero)
			{
				SDL.DestroyTexture(aState.Texture);
			}
			
			aState.Texture = SDL.CreateTexture(
				aContext.Renderer,
				SDL.PixelFormat.ARGB8888,
				SDL.TextureAccess.Static,
				OutputSize.X,
				OutputSize.Y
			);
			
			if (aState.Texture == IntPtr.Zero)
			{
				throw new InvalidOperationException(SDL.GetError());
			}
			
			SDL.SetTextureScaleMode(aState.Texture, SDL.ScaleMode.Nearest);
			aState.TextureSize = OutputSize;
			aState.GpuSurface = true;
		}

		var Texture = (tNat32)
		SDL.GetNumberProperty(SDL.GetTextureProperties(aState.Texture), SDL.Props.TextureOpenGLTextureNumber, 0);
		
		if (Texture == 0)
		{
			throw new NotSupportedException("The UI texture is not an OpenGL texture.");
		}
		
		ref var Editor = ref aState.Editor;
		Editor.Canvas = CreateSprite(aSize, false);
		aState.Pixels = Array.Empty<tInt32>();
		var Scene = aState.Scene;
		if (Scene != null) { Scene.ViewEnvironment = Editor.RenderEnv; }
		var ShadowSize = V2();
		var ShadowOffset = V2();
		var ShadowOrigin = V3();
		var Light = Editor.RenderEnv.LightDirection;
		var ShadowMode = Scene?.ShadowMode ?? Editor.Shadow.Mode;

		if (ShadowMode != tShadowMode.Off && Editor.RenderEnv.HasDirectionalLight)
		{
			if (Scene == null)
			{
				ShadowSize = GetShadowSize(V3(Editor.TargetBlock.GetLength(0)) * 3, Light);
				ShadowOrigin = Editor.ViewCenter;
			}
			else
			{
				var Bounds = mVoxelSceneEditor.Bounds(Scene, false);
				var Layout = GetShadowLayout(Bounds.Min, Bounds.Max, Light, Scene.Center);
				ShadowSize = Layout.Size;
				ShadowOffset = Layout.Offset;
				ShadowOrigin = Layout.Origin;
			}
		}

		Editor.Shadow = new()
		{
			Size = ShadowSize,
			Offset = ShadowOffset,
			Origin = ShadowOrigin,
			Mode = ShadowMode,
			Deep = new tInt16[0, 0],
		};
		
		var ReferenceLayers = Scene == null ? mVoxelReferencesView.PrepareGpu(aState, aRenderer, aSize) : 0;
		Timings.Add(GpuSetup, Setup);
		
		// Keep pattern uploads, cache misses, composition and final shading in
		// one compute scope. Render publishes the completed shared texture.
		var ContextStart = Stopwatch.GetTimestamp();
		using var Commands = Scene == null ? null : aRenderer.BeginCommands();
		Timings.Add(GpuContext, ContextStart);
		var QueryStart = Stopwatch.GetTimestamp();
		using var Profile = aRenderer.MeasureGpu(aState.ProfileGpu && Timings.Active ? Timings.FrameNumber : 0);
		Timings.Add(GpuTimingQueries, QueryStart);
		var QueueStart = Stopwatch.GetTimestamp();
		
		aRenderer.Begin(
			Editor.RenderEnv.Camera,
			Light,
			aSize,
			ShadowSize,
			ShadowOffset,
			ShadowOrigin,
			ShadowMode,
			Editor.RenderEnv.LightColors
		);
		
		if (Scene == null)
		{
			var Asset = aRenderer.GetAsset(Editor.TargetBlock, mVoxelSelection.RenderRevision(aState));
			var Smoothing = Editor.ShowSmoothing && Editor.RenderEnv.SmoothingEnabled;
			aRenderer.Queue(Asset, 0, -(Asset.Size / 2) - Editor.ViewCenter, 0, aSmoothing: Smoothing);
			var Selected = mVoxelSelection.HasSelection(aState);
			
			if (Selected)
			{
				var Selection = aRenderer.GetAsset(mVoxelSelection.Model(aState).Selected, mVoxelSelection.RenderRevision(aState));
				aRenderer.Queue(Selection, 0, -(Selection.Size / 2) - Editor.ViewCenter, 1, aSmoothing: Smoothing);
			}
			
			var Keys =
			(Editor.Keys.HasFlag(mEvents.tKeys.Shift) ? 1 : 0)
			| (Editor.Keys.HasFlag(mEvents.tKeys.Control) ? 2 : 0)
			| (Editor.Keys.HasFlag(mEvents.tKeys.Alt) ? 4 : 0)
			| (Editor.Keys.HasFlag(mEvents.tKeys.MouseLeft) ? 8 : 0)
			| (Editor.Keys.HasFlag(mEvents.tKeys.MouseRight) ? 16 : 0);
			
			Timings.Add(GpuQueue, QueueStart);
			using var Submit = Timings.Measure(GpuSubmit);

			aRenderer.Render(
				Texture,
				Editor.DebugRenderMode,
				false,
				Editor.ViewCenter,
				0,
				false,
				aCursor: Editor.MousePos,
				aBackground: mVoxelLightingUI.Packed(aState.Settings.BackgroundColor),
				aTool: aState.Procedural.Draft != null || Selected || mVoxelSelection.IsSelecting(aState) || Editor.EditMode is mVoxelEditor.tEditMode.Paint or mVoxelEditor.tEditMode.Pick
				? null
				: (
					Asset.Size,
					Editor.StartPos3D - Editor.ViewCenter,
					Editor.SelectionEnd() - Editor.ViewCenter,
					(tInt32)Editor.SelectedAxis,
					Keys
				),
				aDepthOutlineThreshold: Editor.RenderEnv.DepthOutlineThreshold,
				aDepthOutlineRadius256: Editor.RenderEnv.DepthOutlineRadius256,
				aSelectedInstance: Selected ? 1 : -1
			);
			
			aRenderer.CompositeReferences(ReferenceLayers, Selected ? 1 : -1, Editor.MousePos);
		}
		else
		{
			RenderScene(aState, aRenderer, Texture, QueueStart);
		}
	}

	private static void RenderScene(
		tWindowState aState,
		mGpuResidentRenderer.tRenderer aRenderer,
		tNat32 aTexture,
		tInt64 aQueueStart
	)
	{
		var Scene = aState.Scene!;
		ref var Editor = ref aState.Editor;
		var Instances = mVoxelSceneEditor.RenderInstances(Scene);
		var CastShadows = Editor.Shadow.Size != V2();
		var Smoothing = Editor.RenderEnv.SmoothingEnabled;
		
		for (var I = 0; I < Instances.Count; I += 1)
		{
			var Instance = Instances[I];
			var Owner = Scene.ExpandedOwners?[I] ?? I;

			if (
				Instance.Light == null
				&& !Scene.ShowAll
				&& CastShadows
				&& mVoxelSceneEditor.FullAsset(Scene, Instance) is { } Full
			)
			{
				var Caster = aRenderer.GetAsset(Full.Voxels, Full.Modified);
				
				aRenderer.Queue(
					Caster,
					mVoxelEnvironment.Orientation(Instance),
					V3(Instance.Position[0], Instance.Position[1], Instance.Position[2]) - Scene.Center,
					Owner,
					aVisible: false,
					aView: mVoxelSceneEditor.View(Scene, Instance)
				);
			}

			if (mVoxelSceneEditor.VisibleAsset(Scene, Instance) is not { } Linked)
			{
				continue;
			}
			
			var Asset = aRenderer.GetAsset(Linked.Voxels, Linked.Modified);
			
			aRenderer.Queue(
				Asset,
				mVoxelEnvironment.Orientation(Instance),
				V3(Instance.Position[0], Instance.Position[1], Instance.Position[2]) - Scene.Center,
				Owner,
				mVoxelEnvironment.Colors(Instance, Linked.Voxels),
				aCastShadow: Scene.ShowAll && Instance.Light == null,
				aSmoothing: Smoothing,
				aView: mVoxelSceneEditor.View(Scene, Instance),
				aBounds: mVoxelSceneEditor.FullAsset(Scene, Instance) is { } FullAsset ? mVoxelSceneEditor.AssetBounds(FullAsset, mVoxelEnvironment.Orientation(Instance)) : null
			);
		}

		var Selected = mVoxelSceneEditor.SelectionBoxes(Scene)
		.Select(a => (a.Min - Scene.Center, a.Max - Scene.Center)).ToArray();
		
		aState.FrameTimings.Add(GpuQueue, aQueueStart);
		using var Submit = aState.FrameTimings.Measure(GpuSubmit);

		aRenderer.Render(
			aTexture,
			Editor.DebugRenderMode,
			true,
			Scene.Center,
			Scene.BaseHeight,
			CastShadows,
			Selected,
			aGridStep: Scene.Metrics.Meter,
			aBackground: mVoxelLightingUI.Packed(aState.Settings.BackgroundColor),
			aGridColor: aState.Settings.GridColor,
			aLighting: Editor.RenderEnv.PointLighting,
			aDepthOutlineThreshold: Editor.RenderEnv.DepthOutlineThreshold,
			aDepthOutlineRadius256: Editor.RenderEnv.DepthOutlineRadius256
		);
	}
}