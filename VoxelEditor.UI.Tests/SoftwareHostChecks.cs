using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class SoftwareHostChecks
{
	internal static unsafe tInt32 Run(mUIContext.tUIContext aContext, tBool aBenchmark, tText? aScreenshots)
	{
		var Checks = 0;
		var Scratch = Path.Combine(Path.GetTempPath(), "VoxelSoftware-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Scratch);

		try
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
			
			State.Editor.MousePos = V2(-1);
			SetIsometricView(State);
			mVoxelEnvironment.tEnvironment Scene;

			if (aBenchmark)
			{
				SDL.SetWindowSize(aContext.Window, 1600, 1000);
				State.File.AssetsDirectory = EditorTestCommands.AssetDirectory("Wohnhaus.venv");
				Scene = mVoxelEnvironment.Load(Path.Combine(State.File.AssetsDirectory, "Wohnhaus.venv"));
			}
			else
			{
				State.File.AssetsDirectory = Scratch;

				foreach (var N in new[] { 8, 32, 128 })
				{
					var Data = mVoxelSprite.Create(N);
					
					for (var X = N / 3; X < N / 3 + 5; X += 1)
					{
						for (var Y = 1; Y < 6; Y += 1)
						{
							for (var Z = 0; Z < N / 2; Z += 1)
							{
								Data[X, Y, Z] = RGB((tNat8)(X % 5), (tNat8)(Y % 5), (tNat8)(Z % 5));
							}
						}
					}
					
					mVoxelSprite.Save(Path.Combine(Scratch, $"s{N}_Test.vxx"), Data);
				}

				Scene = new()
				{
					Assets = ["s8", "s32", "s128"],
					Instances = Enumerable
					.Range(0, 100)
					.Select(
						a => new mVoxelEnvironment.tInstance
						{
							AssetIndex = a % 3,
							Rotation = a % 4,
							Position = [(a % 10 - 4) * 27, (a / 10 - 4) * 27, a % 9],
						}
					)
					.ToList(),
				};
			}

			mVoxelDocuments.Add(State, mVoxelSprite.Create(1), null, new() { Data = Scene });
			void Draw() => mVoxelEditorUI.Draw(State, aContext, mUIInput.tSnapshot.Empty);
			Draw();
			tInt32[]? Expected = null;
			tInt16[]? ExpectedDepth = null;
			tInt16[]? ExpectedShadow = null;
			tReal64 Baseline = 0;

			foreach (var Parallel in new[] { false, true })
			{
				State.Editor.RenderEnv.ParallelSoftware = Parallel;
				State.Editor.RenderEnv.SpriteBuffer.Clear();
				State.Editor.RenderEnv.ShadowBuffer.Clear();
				
				foreach (var Asset in State.Scene!.Linked.Values)
				{
					Asset.Blocks.Clear();
					Asset.Bounds.Clear();
					Asset.RenderBlocks.Clear();
				}
				
				var Start = Stopwatch.GetTimestamp();
				Draw();
				var Cold = Stopwatch.GetElapsedTime(Start).TotalMilliseconds;
				var Pixels = State.Pixels.ToArray();

				if (!Parallel)
				{
					Expected = Pixels;
					ExpectedDepth = State.Editor.Canvas.Deep.Cast<tInt16>().ToArray();
					ExpectedShadow = State.Editor.Shadow.Deep.Cast<tInt16>().ToArray();
				}
				else
				{
					Check(
						Expected!.SequenceEqual(Pixels),
						"Serial/tiled editor output differs, including ground shadows/grid."
					);
					
					Check(
						ExpectedDepth!.SequenceEqual(State.Editor.Canvas.Deep.Cast<tInt16>()),
						"Serial/tiled editor depths differ."
					);
					
					Check(
						ExpectedShadow!.SequenceEqual(State.Editor.Shadow.Deep.Cast<tInt16>()),
						"Serial/tiled editor shadow maps differ."
					);
				}

				var SpriteCount = State.Editor.RenderEnv.SpriteBuffer.Count;
				var ShadowCount = State.Editor.RenderEnv.ShadowBuffer.Count;
				var Times = new tReal64[aBenchmark ? 24 : 3];
				
				for (var I = aBenchmark ? -8 : 0; I < Times.Length; I += 1)
				{
					Start = Stopwatch.GetTimestamp();
					Draw();
					
					if (I >= 0)
					{
						Times[I] = Stopwatch.GetElapsedTime(Start).TotalMilliseconds;
					}
				}
				
				Array.Sort(Times);
				Check(Pixels.SequenceEqual(State.Pixels), "Software tiles produced nondeterministic frames.");
				
				Check(
					SpriteCount == State.Editor.RenderEnv.SpriteBuffer.Count
					&& ShadowCount == State.Editor.RenderEnv.ShadowBuffer.Count,
					"A warm scene grew its software caches."
				);

				if (aBenchmark)
				{
					var Median = Times[Times.Length / 2];
					
					if (!Parallel)
					{
						Baseline = Median;
					}
					
					Console.WriteLine(
						$"Software {(Parallel ? "tiled" : "serial")}: {Scene.Instances.Count} instances, {State.Editor.Canvas.Size}; cold {Cold:F2} ms, median {Median:F2} ms, p95 {Times[(tInt32)(Times.Length * .95)]:F2} ms; speedup {Baseline / Median:F2}x."
					);
					
					Start = Stopwatch.GetTimestamp();
					mVoxelSceneEditor.PrepareSoftware(State);
					mVoxelSceneEditor.Render(State, State.ViewportSize);
					var ComposeEnd = Stopwatch.GetTimestamp();
					Array.Fill(State.Pixels, -1);
					
					fixed (tInt32* P = State.Pixels)
					{
						State.Editor.RenderEnv._RenderToBuffer(
							State.Editor.Canvas,
							State.Editor.Shadow,
							(IntPtr)P,
							State.Editor.Canvas.Size,
							State.Editor.DebugRenderMode
						);
					}
					
					var ShadeEnd = Stopwatch.GetTimestamp();
					mVoxelSceneEditor.DrawOverlays(State);
					var OverlayEnd = Stopwatch.GetTimestamp();
					
					Console.WriteLine(
						$"  warm compose/clear {(ComposeEnd - Start) * 1000.0 / Stopwatch.Frequency:F2} ms, shade/fill {(ShadeEnd - ComposeEnd) * 1000.0 / Stopwatch.Frequency:F2} ms, overlays {(OverlayEnd - ShadeEnd) * 1000.0 / Stopwatch.Frequency:F2} ms."
					);

					if (Parallel && aScreenshots != null)
					{
						Draw();
						Directory.CreateDirectory(aScreenshots);
						var Surface = SDL.RenderReadPixels(aContext.Renderer, null);

						try
						{
							if (
								Surface == IntPtr.Zero
								|| !SDL.SaveBMP(Surface, Path.Combine(aScreenshots, "software-environment.bmp"))
							)
							{
								throw new Exception(SDL.GetError());
							}
						}
						finally
						{
							if (Surface != IntPtr.Zero)
							{
								SDL.DestroySurface(Surface);
							}
						}
					}
				}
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