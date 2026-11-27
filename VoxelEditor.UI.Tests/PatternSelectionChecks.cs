using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mV3;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class PatternSelectionChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext, tText? aScreenshots = null)
	{
		var Checks = 0;
		
		void Check(tBool aValue, tText aMessage)
		{
			if (!aValue)
			{
				throw new Exception(aMessage);
			}
			
			Checks++;
		}
		
		var Folder = Path.Combine(Path.GetTempPath(), "VoxelPatternSelection-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);
		
		var Software =
		new Dictionary<
			(tBool Scene, tText File),
			(tColor[] Colors, tInt16[] Depth, (tInt8, tInt8)[] Normals, tInt32[] Pixels)
		>();

		try
		{
			foreach (var Native in new[] { false, true })
			{
				foreach (var Scene in new[] { false, true })
				{
					Console.WriteLine(
						$"Pattern selection SDL: {(Native ? "GPU" : "Software")}, {(Scene ? "scene" : "model")}"
					);
					
					var Source = mVoxelSprite.Create(8);
					
					for (var X = 2; X <= 6; X++)
					{
						for (var Y = 2; Y <= 6; Y++)
						{
							for (var Z = 2; Z <= 6; Z++)
							{
								Source[X, Y, Z] = RGB((tNat8)(X % 4 + 1), (tNat8)(Y % 4 + 1), (tNat8)(Z % 4 + 1));
							}
						}
					}
					
					var PathName = Path.Combine(Folder, "fixture_Test.vxx");
					mVoxelSprite.Save(PathName, Source);
					
					using var State = new tWindowState
					{
						Editor = mVoxelEditor.Create(V2(720, 640), 1),
						UIRenderer = aContext.Renderer,
						ShowAssets = false,
						ShowView = true,
					};
					
					State.File.AssetsDirectory = Folder;
					mVoxelDocuments.Add(State, Source, PathName);
					
					if (Scene)
					{
						mVoxelDocuments.Add(
							State,
							mVoxelSprite.Create(1),
							null,
							new()
							{
								NeedsFit = false,
								Zoom = 1,
								Data = new()
								{
									Assets = ["fixture"],
									Instances =
									[
										new()
										{
											AssetIndex = 0,
											Rotation = 1,
											MirrorX = true,
											Position = [1, 1, 0],
										},
									],
								},
							}
						);
					}
					
					State.Editor.ZoomMode = mVoxelZoom.tZoomMode.Voxel;
					State.Editor.RenderEnv._SetScale(2)._Update();
					State.Editor.MousePos = V2(-1);
					
					if (Native)
					{
						ToggleRenderer(State);
					}
					
					void Draw()
					{
						mVoxelEditorUI.Draw(State, aContext, mUIInput.tSnapshot.Empty);
						NativeCapture.Read(State);
					}
					
					void Click(tText aId)
					{
						if (EditorTestCommands.TryInvoke(State, aContext, aId, () => Draw())) { return; }
						aContext.QueueUIAutomationRequest(new(new(aId), mUIAutomationShared.tAction.Invoke, null));
						Draw();
						Draw();
					}
					
					Draw();
					var Available = mVoxelPatternUI.Files(State);
					
					Check(
						Available
						.Select(a => a.Name)
						.SequenceEqual(
							new[]
							{
								"Patterns1_2x5.txt",
								"Patterns2_3x7.txt",
								"Patterns3_4x7.txt",
								"Patterns4_6x9.txt",
							}
						),
						"The view panel did not discover all four distributed pattern files."
					);
					
					var Geometry = State.Editor.TargetBlock;
					var View = mVoxelNavigation.Center(State);
					var Zoom = State.ViewZoom;
					var Light = State.Editor.RenderEnv.LightDirection;
					var Shadow = State.Editor.Shadow.Deep.Cast<tInt16>().ToArray();
					var StartingCamera = State.Editor.RenderEnv.Camera.M;
					
					var StartingDirection =
					State.Editor.RenderEnv.Dir / (tReal64)State.Editor.RenderEnv.Matrixes.GetLength(0);
					
					var StartingAngle =
					State.Editor.RenderEnv.Angle / (tReal64)(State.Editor.RenderEnv.Matrixes.GetLength(1) - 1);

					foreach (var File in Available)
					{
						Click("view-pattern-" + File.Name);
						ref var Env = ref State.Editor.RenderEnv;
						
						Check(
							Env.PatternFileWatcher.File.FullName == File.FullName && State.Patterns.Error.Length == 0,
							"Pattern UI selection did not reach the active renderer."
						);
						
						var Header = System.IO.File.ReadLines(File.FullName).First().Split('x');
						
						Check(
							Env.Matrixes.GetLength(0) == tInt32.Parse(Header[0])
							&& Env.Matrixes.GetLength(1) == tInt32.Parse(Header[1]),
							"The selected projection matrices were not loaded."
						);
						
						Check(
							Env.Dir == (tInt32)Math.Round(StartingDirection * Env.Matrixes.GetLength(0))
							&& Env.Angle == (tInt32)Math.Round(StartingAngle * (Env.Matrixes.GetLength(1) - 1)),
							"Pattern switching did not preserve the intended camera direction and pitch."
						);
						
						Check(
							Env.PatternScale == 2
							&& State.ViewZoom == Zoom
							&& mVoxelNavigation.Center(State) == View
							&& Env.LightDirection == Light,
							"Pattern switching changed zoom, view center or light."
						);
						
						Check(
							ReferenceEquals(Geometry, State.Editor.TargetBlock)
							&& State.Editor.Revision == 0
							&& !State.History.CanUndo
							&& !mVoxelEditorFiles.IsDirty(State),
							"A projection change edited the document."
						);
						
						Check(
							Shadow.SequenceEqual(State.Editor.Shadow.Deep.Cast<tInt16>()),
							"A projection change altered original-voxel shadows."
						);
						
						Check(
							!Native
							|| State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer
							&& State.RendererError.Length == 0,
							"Pattern selection fell back from the native GPU renderer."
						);
						
						var Colors = State.Editor.Canvas.Color.Cast<tColor>().ToArray();
						var Depth = State.Editor.Canvas.Deep.Cast<tInt16>().ToArray();
						var Normals = State.Editor.Canvas.Normal.Cast<(tInt8, tInt8)>().ToArray();
						Check(Colors.Any(a => !a.IsEmpty()), "The selected pattern produced no object pixels.");

						if (Native)
						{
							var Expected = Software[(Scene, File.Name)];
							
							Check(
								Expected.Colors.SequenceEqual(Colors) && Expected.Depth.SequenceEqual(Depth),
								"Software and GPU disagree on the selected pattern's visible geometry."
							);

							for (var X = 0; X < State.Editor.Canvas.Size.X; X++)
							{
								for (var Y = 0; Y < State.Editor.Canvas.Size.Y; Y++)
								{
									if (State.Editor.Canvas.Color[X, Y].IsEmpty())
									{
										continue;
									}
									
									Check(
										Expected.Normals[X * State.Editor.Canvas.Size.Y + Y]
										== State.Editor.Canvas.Normal[X, Y]
										&& Expected.Pixels[Y * State.Editor.Canvas.Size.X + X]
										== State.Pixels[Y * State.Editor.Canvas.Size.X + X],
										"Software and GPU disagree on selected-pattern normals or surface colors."
									);
								}
							}
						}
						else
						{
							Software.Add((Scene, File.Name), (Colors, Depth, Normals, State.Pixels.ToArray()));
						}

						var Visible = Enumerable
						.Range(0, State.Editor.Canvas.Size.X)
						.SelectMany(x => Enumerable.Range(0, State.Editor.Canvas.Size.Y).Select(y => V2(x, y)))
						.Where(a => !State.Editor.Canvas.Color[a.X, a.Y].IsEmpty())
						.ToArray();

						foreach (var Pixel in Visible)
						{
							var Picked = State.Editor.Pick(Pixel) + (Scene ? State.Scene!.Center : V3(4));
							
							Check(
								Picked.IsInRange(V3(2), V3(6)),
								$"Pattern switching broke picking against the original voxels: {File.Name}, native={Native}, scene={Scene}, pixel={Pixel}, picked={Picked}, center={State.Editor.ViewCenter}, dir={Env.Dir}, angle={Env.Angle}."
							);
						}

						Env._SetScale(3)._Update();
						Draw();
						
						Check(
							Env.PatternFileWatcher.File.FullName == File.FullName,
							"Zoom replaced the selected pattern file."
						);
						
						Env._SetScale(2)._Update();
						Draw();
					}

					Check(
						State.Editor.RenderEnv.Camera.M.Equals(StartingCamera),
						"A pattern round trip accumulated camera rounding."
					);

					mVoxelPatternUI.Select(State, Available[0]);
					Draw();
					var FirstTab = State.ActiveDocument;
					mVoxelDocuments.Add(State, mVoxelSprite.Create(16), null);
					Draw();
					Click("view-pattern-" + Available[1].Name);
					var SecondTab = State.ActiveDocument;
					mVoxelDocuments.Activate(State, FirstTab);
					Draw();
					
					Check(
						State.Editor.RenderEnv.PatternFileWatcher.File.Name == Available[Scene ? 0 : 1].Name,
						"Pattern selection did not respect the voxel versus scene profile."
					);
					
					mVoxelDocuments.Activate(State, SecondTab);
					Draw();
					
					Check(
						State.Editor.RenderEnv.PatternFileWatcher.File.Name == Available[1].Name,
						"The active tab lost the shared pattern selection."
					);
					
					ToggleRenderer(State);
					Draw();
					ToggleRenderer(State);
					Draw();
					
					Check(
						State.Editor.RenderEnv.PatternFileWatcher.File.Name == Available[1].Name,
						"Renderer switching reset the pattern selection."
					);
					
					var Broken = new FileInfo(Path.Combine(Folder, "PatternsInvalid.txt"));
					System.IO.File.WriteAllText(Broken.FullName, "invalid");
					var Before = State.Editor.RenderEnv.Camera.M;
					var Errors = Console.Error;
					using var ExpectedError = new StringWriter();
					
					try
					{
						Console.SetError(ExpectedError);
						mVoxelPatternUI.Select(State, Broken);
					}
					finally
					{
						Console.SetError(Errors);
					}
					
					Draw();
					
					Check(
						State.Patterns.Error.Length > 0
						&& State.Editor.RenderEnv.Camera.M.Equals(Before)
						&& State.Editor.RenderEnv.PatternFileWatcher.File.Name == Available[1].Name,
						"A failed pattern load discarded the working projection."
					);
					
					Click("view-pattern-" + Available[0].Name);
					
					Check(
						State.Patterns.Error.Length == 0,
						"Selecting a valid pattern did not recover after a load error."
					);

					if (Native && aScreenshots != null)
					{
						mVoxelDocuments.Activate(State, FirstTab);
						Draw();
						mVoxelWorkspace.Show(State, mVoxelWorkspace.tTab.Settings);
						
						Draw();
						Capture("pattern-selection-" + (Scene ? "scene" : "model"), Draw);
					}
				}
			}
		}
		finally
		{
			Directory.Delete(Folder, true);
		}

		return Checks;

		void Capture(tText aName, Action aDraw)
		{
			Directory.CreateDirectory(aScreenshots!);
			SDL.GetCurrentRenderOutputSize(aContext.Renderer, out var W, out var H);
			var Target = SDL.CreateTexture(aContext.Renderer, SDL.PixelFormat.ARGB8888, SDL.TextureAccess.Target, W, H);

			try
			{
				if (Target == IntPtr.Zero || !SDL.SetRenderTarget(aContext.Renderer, Target))
				{
					throw new Exception(SDL.GetError());
				}
				
				SDL.SetRenderScale(aContext.Renderer, aContext.Scale, aContext.Scale);
				aDraw();
				var Surface = SDL.RenderReadPixels(aContext.Renderer, null);

				try
				{
					if (Surface == IntPtr.Zero || !SDL.SaveBMP(Surface, Path.Combine(aScreenshots!, aName + ".bmp")))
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
			finally
			{
				SDL.SetRenderTarget(aContext.Renderer, IntPtr.Zero);
				SDL.DestroyTexture(Target);
			}
		}
	}
}