using System;
using System.IO;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using static mV2;
using static mV3;
using static mVoxelEnvironment;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class ShadowModeChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext)
	{
		var Checks = 0;
		Check(UseGpu([]) && UseGpu(["--renderer=gpu"]), "GPU rendering must be the default startup backend.");
		Check(!UseGpu(["--renderer=software"]), "Software rendering was ignored.");
		var Scratch = Path.Combine(Path.GetTempPath(), "VoxelShadowModes-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Scratch);

		try
		{
			var Voxels = mVoxelSprite.Create(32);
			
			for (var Z = 2; Z < 23; Z += 1)
			{
				for (var Y = 8; Y < 18; Y += 1)
				{
					for (var X = 6; X < 21; X += 1)
					{
						Voxels[X, Y, Z] = RGB(3, 3, 3);
					}
				}
			}
			
			mVoxelSprite.Save(Path.Combine(Scratch, "shadow_Mode.van"), Voxels);

			foreach (var Native in new[] { false, true })
			{
				using var State = new tWindowState
				{
					ShowView = true,
					ShowLighting = true,
					ShowDebug = true,
					ShowObjects = true,
					ShowColorDefaults = true,
					Editor = mVoxelEditor.Create(V2(976, 768), 1),
					UIRenderer = aContext.Renderer,
				};
				
				State.File.AssetsDirectory = Scratch;
				State.Editor.MousePos = V2(-1);
				var PathName = Path.Combine(Scratch, Native ? "gpu.venv" : "software.venv");
				
				mVoxelDocuments.Add(
					State,
					mVoxelSprite.Create(1),
					PathName,
					new()
					{
						Data = new()
						{
							Assets = ["shadow"],
							Instances = [new() { AssetIndex = 0, Position = [0, 0, 0] }],
						},
					}
				);
				
				InitializeRenderer(State, Native ? [] : ["--renderer=software"]);
				
				Check(
					Native
					? State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer
					: State.Editor.RenderEnv.Renderer == null,
					"Startup renderer selection failed: " + State.RendererError
				);
				
				void Draw()
				{
					mVoxelEditorUI.Draw(State, aContext, mUIInput.tSnapshot.Empty);
					NativeCapture.Read(State);
				}
				
				void Click()
				{
					EditorTestCommands.TryInvoke(State, aContext, "scene-shadows", Draw);
				}
				
				Draw();
				Draw();
				
				Check(
					State.Scene!.ShadowMode == tShadowMode.Soft && State.Editor.Shadow.Mode == tShadowMode.Soft,
					"New scenes must start with soft shadows."
				);
				
				Click();
				Click();
				Check(State.Scene.ShadowMode == tShadowMode.Hard, "Soft must cycle through off to hard.");
				var Revision = State.Editor.Revision;
				var Hard = State.Pixels.ToArray();
				var Depths = State.Editor.Shadow.Deep.Cast<tInt16>().ToArray();
				var ShadowSize = State.Editor.Shadow.Size;
				var Gpu = State.Editor.RenderEnv.Renderer as mGpuResidentRenderer.tRenderer;
				var Builds = Gpu?.Statistics.ShadowBuilds ?? State.Editor.RenderEnv.ShadowBuffer.Count;
				Click();
				
				Check(
					State.Scene.ShadowMode == tShadowMode.Soft && State.Editor.Shadow.Mode == tShadowMode.Soft,
					"Hard must cycle to soft."
				);
				
				Check(!Hard.SequenceEqual(State.Pixels), "Soft shadows have no visible effect.");
				
				Check(
					ShadowSize == State.Editor.Shadow.Size
					&& Depths.SequenceEqual(State.Editor.Shadow.Deep.Cast<tInt16>()),
					"Soft mode changed the shadow map instead of sampling it."
				);
				
				Check(
					(Gpu?.Statistics.ShadowBuilds ?? State.Editor.RenderEnv.ShadowBuffer.Count) == Builds,
					"Changing hard to soft rebuilt shadow cache entries."
				);
				
				var Soft = State.Pixels.ToArray();

				Check(
					Soft.Where(
						(a, i) =>
						State
						.Editor
						.Canvas
						.Color[i % State.Editor.Canvas.Size.X, i / State.Editor.Canvas.Size.X]
						.Value == 0
					)
					.Any(
						a =>
						((a >> 16) & 255) > 196 && ((a >> 16) & 255) < 255 && a != unchecked((tInt32)0xffe3e9ed)
					),
					"Soft ground shadows contain no partial coverage."
				);

				Click();
				
				Check(
					State.Scene.ShadowMode == tShadowMode.Off && State.Editor.Shadow.Size == V2(),
					"Soft must cycle to off and release the frame shadow map."
				);
				
				Check(
					!Hard.SequenceEqual(State.Pixels) && !Soft.SequenceEqual(State.Pixels),
					"Off did not disable shadows."
				);
				
				Click();
				
				Check(
					State.Scene.ShadowMode == tShadowMode.Hard && Hard.SequenceEqual(State.Pixels),
					"Off must cycle back to the identical hard image."
				);
				
				Check(State.Editor.Revision == Revision, "Changing the shadow display marked the document dirty.");
				Click();
				SetSceneColors(new(V3(24, 56, 96), V3()));
				Draw();
				var AmbientPixel = unchecked((tInt32)0xff112946);
				Check(State.Pixels.Count(Color => Color == AmbientPixel) > 10, "Blue ambient light did not shade neutral voxels.");
				Check(State.Scene.ShadowMode == tShadowMode.Soft && State.Editor.Shadow.Size == V2(), "Black directional light did not suppress the scene shadow map.");
				Check(Gpu == null || Gpu.Statistics.FrameShadowThreads == 0, "Black directional light still dispatched shadow batches.");
				SetSceneColors(new(V3(24, 56, 96), V3(255, 128, 48)));
				Draw();
				Check(State.Editor.Shadow.Size != V2(), "Restoring directional light did not restore the scene shadow map.");

				Check(
					State.Pixels.Any(Color => mSpriteSmoothing.Decode(Color) is var C && C.X > C.Z && C.X > C.Y),
					"Warm directional light did not reach any lit surface."
				);

				State.Scene.ShadowMode = tShadowMode.Hard;
				State.Editor.DebugRenderMode = tDebugRenderMode.Lightmap;
				Draw();
				Check(State.Pixels.Contains(unchecked((tInt32)0xff17375f)), "Directional light changed the RGB lightmap in full shadow.");
				State.Editor.DebugRenderMode = tDebugRenderMode.None;
				State.Scene.ShadowMode = tShadowMode.Soft;
				var Lamp = new mVoxelEnvironment.tInstance { AssetIndex = -1, Position = [10, 10, 20], Light = new() { Brightness = 1, Color = [0, 0, 255] } };
				State.Scene.Data.Instances.Add(Lamp);
				Draw();
				Check(State.Editor.RenderEnv.PointLighting is { Lights.Length: > 0 }, "The point light fixture did not illuminate the scene.");
				var Lit = State.Pixels.ToArray();
				State.Settings.Scene.PointLights = false;
				Draw();
				Check(State.Scene.Lighting == null && State.Scene.LightCache == null && !Lit.SequenceEqual(State.Pixels), "Disabled point lights retained shading or shadow field work.");
				Check(State.Scene.Data.Instances.Contains(Lamp) && State.Editor.Shadow.Size != V2(), "Disabling point lights removed scene data or directional shadows.");
				State.Settings.Scene.PointLights = true;
				Draw();
				Check(Lit.SequenceEqual(State.Pixels), "Re-enabling point lights did not restore the image.");
				State.Scene.Data.Instances.Remove(Lamp);
				State.Settings.LightColors = tLightColors.Default;
				var First = State.ActiveDocument;
				mVoxelDocuments.Add(State, Voxels, null);
				Draw();
				
				Check(
					State.Editor.Shadow.Mode == tShadowMode.Soft
					&& (State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer) == Native,
					"New voxel documents lost the soft default or startup renderer."
				);

				State.Settings.LightColors = tLightColors.Default with { Directional = V3() };
				Draw();
				Check(State.Editor.Shadow.Size == V2(), "Black directional light still allocated a voxel shadow map.");
				State.Settings.LightColors = tLightColors.Default;
				Draw();
				Check(State.Editor.Shadow.Mode == tShadowMode.Soft && State.Editor.Shadow.Size != V2(), "Restoring directional light lost the voxel shadow preference.");

				var Light = V3(7, -7, -9);
				State.Editor.RenderEnv._SetLightDirection(Light);
				var Quarter = State.Editor.RenderEnv.Matrixes.GetLength(0);
				var LastAngle = State.Editor.RenderEnv.Matrixes.GetLength(1) - 1;
				tInt32? FaceColor = null;
				
				foreach (var (Dir, Angle) in new[] { (0, 0), (0, LastAngle / 2), (Quarter, LastAngle / 2), (0, LastAngle) })
				{
					State.Editor.RenderEnv.Dir = Dir;
					State.Editor.RenderEnv.Angle = Angle;
					Draw();
					var Size = State.Editor.Canvas.Size;
					var Pixel = State.Pixels[Size.Y / 2 * Size.X + Size.X / 2];
					FaceColor ??= Pixel;
					Check(Pixel == FaceColor && (Pixel & 255) > 100 && Pixel != -1, $"Face ({Dir}, {Angle}) lost its directional light: {Pixel:X8}, expected {FaceColor:X8}, light {mVoxelView.LightForCamera(State.Editor.RenderEnv.Camera, Light)}.");
					Check(State.Editor.RenderEnv.LightDirection == Light && State.Editor.Shadow.Size != V2(), "The camera rotation changed the light controls or disabled shadows.");
				}
				
				mVoxelDocuments.Activate(State, First);
				Draw();
				Draw();
				
				Check(
					State.Scene!.ShadowMode == tShadowMode.Soft && State.Editor.Shadow.Mode == tShadowMode.Soft,
					"Switching tabs lost the scene's shadow mode."
				);

				var BeforeLighting = State.Scene.Data.Lighting!.Value;
				var Global = new tLightColors(V3(100), V3(20));
				State.Settings.LightColors = Global;
				Draw();
				Check(State.Editor.RenderEnv.LightColors == BeforeLighting.Colors, "Global colors leaked into an open scene.");
				aContext.QueueUIAutomationRequest(new(new("lighting-ambient"), mUIAutomationShared.tAction.Invoke, null));
				Draw();
				aContext.QueueUIAutomationRequest(new(new("lighting-hex"), mUIAutomationShared.tAction.SetValue, "#163050"));
				Draw();
				aContext.QueueUIAutomationRequest(new(new("lighting-apply"), mUIAutomationShared.tAction.Invoke, null));
				Draw();
				aContext.QueueUIAutomationRequest(new(new("light-right"), mUIAutomationShared.tAction.Invoke, null));
				Draw();
				var Edited = State.Scene.Data.Lighting!.Value;
				Check(Edited.Colors.Ambient == V3(22, 48, 80) && Edited.Direction != BeforeLighting.Direction && State.Settings.LightColors == Global, "The scene controls did not edit lighting independently.");
				mVoxelHistory.Step(State);
				Check(State.Scene.Data.Lighting?.Direction == BeforeLighting.Direction && State.Editor.RenderEnv.LightDirection == BeforeLighting.Direction, "Undo did not restore the scene light direction.");
				mVoxelHistory.Step(State);
				Check(State.Scene.Data.Lighting == BeforeLighting, "Undo did not restore the scene light colors.");
				mVoxelHistory.Step(State, true);
				mVoxelHistory.Step(State, true);
				Check(State.Scene.Data.Lighting == Edited && mVoxelEditorFiles.IsDirty(State), "Redo did not restore the unsaved scene lighting.");
				mVoxelEditorFiles.Save(State, aContext);
				var Saved = Load(PathName);
				Check(Saved.Lighting == Edited && !mVoxelEditorFiles.IsDirty(State), "Saving did not persist the scene lighting.");

				var Thumbnail = State.Thumbnails.GetFileForValidation(aContext.Renderer, PathName).ReadPixelsForValidation();
				var Legacy = Path.Combine(Scratch, Native ? "gpu-legacy.venv" : "software-legacy.venv");
				Saved.Lighting = null;
				Save(Legacy, Saved);
				Check(!Thumbnail.SequenceEqual(State.Thumbnails.GetFileForValidation(aContext.Renderer, Legacy).ReadPixelsForValidation()), "The thumbnail ignored the saved lighting.");
				mVoxelDocuments.Add(State, mVoxelSprite.Create(1), Legacy, new() { Data = Load(Legacy) });
				Draw();
				Check(State.Scene!.Data.Lighting?.Colors == Global && State.Editor.RenderEnv.LightColors == Global, "An older scene did not inherit the global colors when opened.");
				mVoxelDocuments.Activate(State, First);
				Draw();
				Check(State.Editor.RenderEnv.LightColors == Edited.Colors && State.Editor.RenderEnv.LightDirection == Edited.Direction, "Switching scenes lost their independent lighting.");

				var Reopened = Path.Combine(Scratch, Native ? "gpu-reopen.venv" : "software-reopen.venv");
				File.Copy(PathName, Reopened);
				mVoxelDocuments.Add(State, mVoxelSprite.Create(1), Reopened, new() { Data = Load(Reopened) });
				Draw();
				Check(State.Editor.RenderEnv.LightColors == Edited.Colors && State.Editor.RenderEnv.LightDirection == Edited.Direction, "Opening a saved scene did not apply its lighting.");

				var GroupPath = Path.Combine(Scratch, Native ? "gpu_Lighting.vgrp" : "cpu_Lighting.vgrp");
				Save(GroupPath, Saved);
				mVoxelDocuments.Add(State, mVoxelSprite.Create(1), GroupPath, new() { Data = Load(GroupPath) });
				Draw();
				Check(State.Scene!.Data.Lighting == null && State.Editor.RenderEnv.LightColors == Global, "Voxel groups must still use global lighting colors.");
				mVoxelDocuments.Activate(State, First);
				Draw();

				void SetSceneColors(tLightColors aColors) =>
				mVoxelSceneEditor.SetLighting(State, State.Scene!.Data.Lighting!.Value with { Colors = aColors });
				
				ToggleRenderer(State);
				Draw();
				Draw();
				
				Check(
					State.Scene.ShadowMode == tShadowMode.Soft && State.Editor.Shadow.Mode == tShadowMode.Soft,
					"Switching renderers lost the shadow mode."
				);
			}
		}
		finally
		{
			Directory.Delete(Scratch, true);
		}

		return Checks;
		
		void Check(tBool aCondition, tText aMessage)
		{
			if (!aCondition)
			{
				throw new Exception(aMessage);
			}
			
			Checks += 1;
		}
	}
}