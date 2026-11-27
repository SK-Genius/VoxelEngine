using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ImGUI.SDL3;
using static mV2;
using static mV3;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class ShadowOffsetChecks
{
	internal static unsafe tInt32 Run(mUIContext.tUIContext aContext)
	{
		var Checks = 0;
		var Scratch = Path.Combine(Path.GetTempPath(), "VoxelShadowOffset-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Scratch);

		try
		{
			var Data = mVoxelSprite.Create(16);

			for (var X = 1; X < 8; X += 1)
			{
				for (var Y = 2; Y < 7; Y += 1)
				{
					for (var Z = 0; Z < 9; Z += 1)
					{
						if (Z < 3 || X < 4 || Y == 4)
						{
							Data[X, Y, Z] = RGB(3, 3, 2);
						}
					}
				}
			}

			mVoxelSprite.Save(Path.Combine(Scratch, "caster_Shadow.vxx"), Data);
			
			using var State = new tWindowState
			{
				ShowView = true,
				ShowLighting = true,
				ShowDebug = true,
				ShowObjects = true,
				ShowColorDefaults = true,
				Editor = mVoxelEditor.Create(V2(257, 239), 1),
				UIRenderer = aContext.Renderer,
			};
			
			State.File.AssetsDirectory = Scratch;
			State.Editor.MousePos = V2(-1);
			SetIsometricView(State);

			mVoxelDocuments.Add(
				State,
				mVoxelSprite.Create(1),
				null,
				new()
				{
					NeedsFit = false,
					Data = new()
					{
						Assets = ["caster"],
						Instances =
						[
							new() { AssetIndex = 0, Position = [-7, -5, 4] },
							new()
							{
								AssetIndex = 0,
								Position = [12, 8, 11],
								Rotation = 1,
							},
						],
					},
				}
			);

			mVoxelSceneEditor.Reload(State);
			
			var Centers = new[]
			{
				V3(),
				V3(1, 0, 0),
				V3(-1, 0, 0),
				V3(0, 1, 0),
				V3(0, -1, 0),
				V3(0, 0, 1),
				V3(0, 0, -1),
				V3(10, -11, 8),
				V3(-13, 14, -10),
				V3(),
			};
			
			var Lights = new[] { V3(5, -3, -9), V3(2, 3, 9), V3(9, 2, 3), V3(-9, 3, -2), V3(2, 9, 3), V3(2, -9, 3) };
			var Expected = new tInt32[Lights.Length][];
			var SoftFrames = new Dictionary<(tInt32 Scale, tInt32 Direction, tInt32 Angle, tInt32 Light), tInt32[]>();

			tInt64 DrawFrame()
			{
				if (State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer Gpu)
				{
					mVoxelNativeView.Prepare(State, Gpu);
					mVoxelNativeView.Render(State, aContext, Gpu, V2(257, 239));
					NativeCapture.Read(State);
					return Gpu.Statistics.ShadowBuilds;
				}

				State.Editor.Canvas = CreateSprite(V2(257, 239));
				mVoxelSceneEditor.Render(State, V2(257, 239));
				State.Pixels = Enumerable.Repeat(-1, 257 * 239).ToArray();
				
				fixed (tInt32* Pixels = State.Pixels)
				{
					State.Editor.RenderEnv._RenderToBuffer(
						State.Editor.Canvas,
						State.Editor.Shadow,
						(IntPtr)Pixels,
						V2(257, 239),
						tDebugRenderMode.None
					);
				}
				
				mVoxelSceneEditor.DrawOverlays(State);
				return State.Editor.RenderEnv.ShadowBuffer.Count;
			}

			foreach (var Backend in new[] { "serial", "tiled", "GPU" })
			{
				State.Editor.RenderEnv.ParallelSoftware = Backend != "serial";
				
				if (Backend == "GPU")
				{
					ToggleRenderer(State);
					
					Check(
						State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer,
						"GPU renderer unavailable: " + State.RendererError
					);
				}

				foreach (var ShadowMode in new[] { tShadowMode.Hard, tShadowMode.Soft })
				{
					State.Scene!.ShadowMode = ShadowMode;

					foreach (
						var View in new[] { (Scale: 1, Direction: 18, Angle: 3), (Scale: 3, Direction: 5, Angle: 2) }
					)
					{
						State.Editor.RenderEnv.Dir = View.Direction;
						State.Editor.RenderEnv.Angle = View.Angle;
						State.Editor.RenderEnv._SetScale(View.Scale)._Update();

						for (var L = 0; L < Lights.Length; L += 1)
						{
							State.Editor.RenderEnv._SetLightDirection(Lights[L]);
							tInt64 Builds = -1;
							tInt32[]? ReferencePixels = null;

							foreach (var Center in Centers)
							{
								State.Scene!.Center = Center;
								var CurrentBuilds = DrawFrame();
								var Distances = Sample(State.Editor.Shadow, Lights[L], Center, V3());
								Expected[L] ??= Distances;
								Check(Expected[L].Any(a => a < -1), "The offset fixture contains no cast shadows.");
								
								Check(
									Expected[L].SequenceEqual(Distances),
									$"{Backend}: scene offset {Center} changed shadows for light {Lights[L]}."
								);

								if (ReferencePixels == null)
								{
									ReferencePixels = State.Pixels.ToArray();

									if (ShadowMode == tShadowMode.Soft)
									{
										var Key = (View.Scale, View.Direction, View.Angle, L);

										if (Backend == "serial")
										{
											SoftFrames.Add(Key, ReferencePixels);
										}
										else
										{
											var Baseline = SoftFrames[Key];

											for (var I = 0; I < Baseline.Length; I += 1)
											{
												if (
													Baseline[I] == unchecked((tInt32)0xffe3e9ed)
													|| ReferencePixels[I] == unchecked((tInt32)0xffe3e9ed)
												)
												{
													continue;
												}
												
												if (Baseline[I] != ReferencePixels[I])
												{
													throw new Exception(
														$"Soft {Backend}/CPU mismatch: scale={View.Scale}, light={Lights[L]}, pixel={I % 257},{I / 257}: {Baseline[I]:X8}/{ReferencePixels[I]:X8}."
													);
												}
											}

											Checks += 1;
										}
									}
								}

								var Shift = -(Center * State.Editor.RenderEnv.Camera.M).XY();

								for (var Y = 2; Y < 237; Y += 1)
								{
									for (var X = 2; X < 255; X += 1)
									{
										var P = V2(X, Y) + Shift;
										
										if (!P.IsInRange(V2(2), V2(254, 236)))
										{
											continue;
										}
										
										// The editor intentionally draws only a view-centered section of the grid.
										if (
											ReferencePixels[Y * 257 + X] == unchecked((tInt32)0xffe3e9ed)
											|| State.Pixels[P.Y * 257 + P.X] == unchecked((tInt32)0xffe3e9ed)
										)
										{
											continue;
										}
										
										if (ReferencePixels[Y * 257 + X] != State.Pixels[P.Y * 257 + P.X])
										{
											throw new Exception(
												$"{Backend}: offset {Center}, light {Lights[L]} changed the pixel at {X},{Y}: {ReferencePixels[Y * 257 + X]:X8} -> {State.Pixels[P.Y * 257 + P.X]:X8}, voxel={State.Editor.Canvas.Color[P.X, P.Y].Value}."
											);
										}
									}
								}

								Checks += 1;
								
								if (Builds < 0)
								{
									Builds = CurrentBuilds;
								}
								
								Check(CurrentBuilds == Builds, $"Panning rebuilt cached {Backend} shadows.");
							}

							// Store depths near the scene even when its world coordinates exceed Int16.
							// Whole light periods preserve the shadow phase for this translated fixture.
							var Translation = V3(99999, -199998, 299997);
							
							foreach (var Item in State.Scene!.Data.Instances)
							{
								Item.Position[0] += Translation.X;
								Item.Position[1] += Translation.Y;
								Item.Position[2] += Translation.Z;
							}
							
							State.Scene.Center = Translation;
							var TranslatedBuilds = DrawFrame();
							
							Check(
								Expected[L]
								.SequenceEqual(Sample(State.Editor.Shadow, Lights[L], Translation, Translation)),
								$"{Backend}: shadow depths overflowed at large world coordinates."
							);
							
							Check(
								TranslatedBuilds == Builds,
								$"{Backend}: a whole-period translation changed shadow cache phases."
							);
							
							foreach (var Item in State.Scene.Data.Instances)
							{
								Item.Position[0] -= Translation.X;
								Item.Position[1] -= Translation.Y;
								Item.Position[2] -= Translation.Z;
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

	private static tInt32[] Sample(tShadow aShadow, tV3 aLight, tV3 aCenter, tV3 aTranslation) =>
	(
		from Z in new[] { 0, 5, 14, 23 }
		from Y in Enumerable.Range(-20, 55)
		from X in Enumerable.Range(-20, 60)
		select ShadowDistance(aShadow, aLight, V3(X, Y, Z) + aTranslation - aCenter)
	).ToArray();
}