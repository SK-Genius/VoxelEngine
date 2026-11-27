using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ImGUI.SDL3;
using static mV2;
using static mVoxelEditorWin;

// Exercise the production shared-texture path without a readback between views:
// the only difference between the runs is 99 unchanged frames per camera angle.
internal static class AtlasCadenceChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext)
	{
		var Assets = EditorTestCommands.AssetDirectory("Wohnhaus.venv");
		var Checks = 0;

		foreach (var Name in new[] { "Wohnhaus.venv" })
		{
			var Fast = Rotate(Name, 1);
			var Slow = Rotate(Name, 100);
			
			Check(
				Fast.Allocations.SequenceEqual(Slow.Allocations),
				$"Atlas allocation depends on unchanged frames: {Name}."
			);
			
			Check(Fast.Pixels.SequenceEqual(Slow.Pixels), $"Rendered pixels depend on unchanged frames: {Name}.");
		}

		return Checks;
		
		void Check(tBool aCondition, tText aMessage)
		{
			if (!aCondition)
			{
				throw new Exception(aMessage);
			}
			
			Checks++;
		}

		(List<tText> Allocations, tInt32[] Pixels) Rotate(tText aName, tInt32 aFrames)
		{
			using var State = new tWindowState
			{
				Editor = mVoxelEditor.Create(V2(640, 480), 1, false),
				UIRenderer = aContext.Renderer,
			};
			
			State.File.AssetsDirectory = Assets;
			State.Editor.MousePos = V2(-1);
			SetIsometricView(State);
			
			mVoxelDocuments.Add(
				State,
				mVoxelSprite.Create(1),
				null,
				new() { Data = mVoxelEnvironment.Load(Path.Combine(Assets, aName)) }
			);
			
			ToggleRenderer(State);
			Draw();
			State.Editor.RenderEnv._SetScale(6)._Update();
			State.Scene!.Zoom = 1;
			var Result = new List<tText>();

			for (var Dir = 0; Dir < State.Editor.RenderEnv.Matrixes.GetLength(0) * 8; Dir++)
			{
				State.Editor.RenderEnv.Dir = Dir;
				Draw();
				var First = Snapshot();
				
				for (var Frame = 1; Frame < aFrames; Frame++)
				{
					Draw();
				}
				
				var Last = Snapshot();
				
				Check(
					First == Last,
					$"Unchanged frames changed atlas allocations: {aName}, angle {Dir}, {First} -> {Last}."
				);
				
				Result.Add(Last);
				Console.WriteLine($"Atlas {aName}, {aFrames} frames/view, view {Dir}: {Last}");
			}

			var Native = (mGpuResidentRenderer.tRenderer)State.Editor.RenderEnv.Renderer!;
			
			Check(
				Native.Statistics.SpriteCompactions > 0,
				"The rotation fixture did not exercise atlas fragmentation."
			);
			
			Check(
				Native.Statistics.ValidationReadBytes == 0,
				"The cadence check synchronized its view changes with image readbacks."
			);
			
			var Output = Native.ReadbackForValidation();
			ToggleRenderer(State);
			RenderFrame(State, aContext, V2(640, 480));
			Check(Output.Pixels.SequenceEqual(State.Pixels), "The compacted scene differs from the software renderer.");
			return (Result, Output.Pixels);

			void Draw()
			{
				RenderFrame(State, aContext, V2(640, 480));
				
				if (State.Editor.RenderEnv.Renderer is not mGpuResidentRenderer.tRenderer)
				{
					throw new Exception(
						$"Atlas {aName}, direction {State.Editor.RenderEnv.Dir}: {State.RendererError}"
					);
				}
			}

			tText Snapshot()
			{
				var Gpu = (mGpuResidentRenderer.tRenderer)State.Editor.RenderEnv.Renderer!;
				return $"sprites={Gpu.SpriteEntries}/{Atlas("SpriteAtlas")}; shadows={Gpu.ShadowEntries}/{Atlas("ShadowAtlas")}; builds={Gpu.Statistics.SpriteBuilds}/{Gpu.Statistics.ShadowBuilds}; compactions={Gpu.Statistics.SpriteCompactions}/{Gpu.Statistics.ShadowCompactions}";

				tText Atlas(tText aField)
				{
					var Value = Field(Gpu, aField);
					
					var Free = ((IEnumerable)Field(Value, "Free"))
					.Cast<(tInt32 Offset, tInt32 Count)>()
					.OrderBy(a => a.Offset);
					
					return $"{Field(Value, "Used")}/{Field(Value, "Capacity")}/[{tText.Join(',', Free)}]";
				}
			}
		}
	}

	private static System.Object Field(System.Object aValue, tText aName) =>
	aValue
	.GetType()
	.GetField(aName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!
	.GetValue(aValue)!;
}