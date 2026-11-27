using System;
using System.IO;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using static mV2;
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
			
			mVoxelSprite.Save(Path.Combine(Scratch, "shadow_Mode.vxx"), Voxels);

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
				
				mVoxelDocuments.Add(
					State,
					mVoxelSprite.Create(1),
					null,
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
				var First = State.ActiveDocument;
				mVoxelDocuments.Add(State, mVoxelSprite.Create(16), null);
				Draw();
				
				Check(
					State.Editor.Shadow.Mode == tShadowMode.Soft
					&& (State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer) == Native,
					"New voxel documents lost the soft default or startup renderer."
				);
				
				mVoxelDocuments.Activate(State, First);
				Draw();
				Draw();
				
				Check(
					State.Scene!.ShadowMode == tShadowMode.Soft && State.Editor.Shadow.Mode == tShadowMode.Soft,
					"Switching tabs lost the scene's shadow mode."
				);
				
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