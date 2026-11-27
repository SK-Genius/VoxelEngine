using System;
using System.IO;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mV3;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class MirrorChecks
{
	internal static unsafe tInt32 Run(mUIContext.tUIContext aContext)
	{
		var Checks = 0;
		var Folder = Path.Combine(Path.GetTempPath(), "VoxelMirror-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);

		try
		{
			var Source = mVoxelSprite.Create(128);

			for (var Z = 0; Z < 42; Z++)
			{
				for (var Y = 3; Y < 24; Y++)
				{
					for (var X = 3; X < 51; X++)
					{
						if (Z < 6 && X < 42 && Y < 18 || X < 9 || X > 33 && Y > 15 && Z < 18)
						{
							Source[X, Y, Z] = new()
							{
								Value = (tNat8)(
									Z >= 24 ? 255
									: X < 9 ? 126
									: 127
								),
							};
						}
					}
				}
			}

			CustomColors(Source).First = RGB(4, 2, 1);
			CustomColors(Source).Second = RGB(1, 3, 4);
			var SourceFile = Path.Combine(Folder, "shape_Form.vxx");
			var RefFile = Path.Combine(Folder, "reference_Referenz.vxx");
			mVoxelSprite.Save(SourceFile, Source);
			mVoxelSprite.Save(RefFile, Source);
			var OriginalBytes = File.ReadAllBytes(SourceFile);
			
			File.WriteAllText(
				Path.Combine(Folder, "Haus_Set.json"),
				"""{"voxelsPerMeter":27,"gridStep":9,"roomHeight":128,"storeyHeight":128,"assets":[{"id":"shape","placement":{"kind":"floor","footprint":[54,27],"anchor":[0,0,0],"step":27,"surfaces":[]}}]}"""
			);
			
			var PlainFile = Path.Combine(Folder, "defaults.venv");
			
			File.WriteAllText(
				PlainFile,
				"assets:\n|0=shape\ninstances:\n|0:\n||assetIndex=0\n||position=0,0,0\n||rotation=1\n"
			);
			
			var Plain = mVoxelEnvironment.Load(PlainFile);
			
			Check(
				!Plain.Instances[0].MirrorX && !Plain.Instances[0].MirrorY,
				"Missing mirror flags must default to false."
			);

			foreach (var Native in new[] { false, true })
			{
				using var State = new tWindowState
				{
					Editor = mVoxelEditor.Create(V2(329, 293), 1),
					UIRenderer = aContext.Renderer,
					ShowAssets = false,
				};
				
				State.File.AssetsDirectory = Folder;
				
				mVoxelDocuments.Add(
					State,
					mVoxelSprite.Create(1),
					null,
					new()
					{
						NeedsFit = false,
						Center = V3(64, 64, 64),
						Data = new() { Assets = ["shape", "reference"], Instances = [new()] },
					}
				);
				
				if (Native)
				{
					InitializeRenderer(State, []);
					
					Check(
						State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer,
						"Native mirror renderer unavailable: " + State.RendererError
					);
				}
				
				var Scene = State.Scene!;
				var Size = V2(329, 293);
				var Shape = Scene.Linked["shape"];

				void Frame()
				{
					Scene.LastScan = State.Clock.ElapsedMilliseconds;

					if (State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer Gpu)
					{
						mVoxelNativeView.Prepare(State, Gpu);
						mVoxelNativeView.Render(State, aContext, Gpu, Size);
						NativeCapture.Read(State);
					}
					else
					{
						State.Editor.Canvas = CreateSprite(Size);
						mVoxelSceneEditor.PrepareSoftware(State);
						mVoxelSceneEditor.Render(State, Size);
						State.Pixels = Enumerable.Repeat(-1, Size.X * Size.Y).ToArray();
						
						fixed (tInt32* P = State.Pixels)
						{
							State.Editor.RenderEnv._RenderToBuffer(
								State.Editor.Canvas,
								State.Editor.Shadow,
								(IntPtr)P,
								Size,
								tDebugRenderMode.None
							);
						}
						
						mVoxelSceneEditor.DrawOverlays(State);
					}
				}

				if (State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer BoundsGpu)
				{
					mVoxelNativeView.Prepare(State, BoundsGpu);
				}

				for (var Orientation = 0; Orientation < 96; Orientation++)
				{
					var Expected = Physical(Orientation);
					
					var Case = new mVoxelEnvironment.tInstance
					{
						Rotation = Orientation & 3,
						Tilt = Orientation >> 4,
						MirrorX = (Orientation & 4) != 0,
						MirrorY = (Orientation & 8) != 0,
						CustomColor1 = 97,
						CustomColor2 = 19,
					};

					foreach (var Cut in new[] { false, true })
					{
						foreach (var Mode in new[] { tShadowMode.Hard, tShadowMode.Soft })
						{
							var OrientedBounds = mVoxelSceneEditor.AssetBounds(Shape, Orientation);
							Scene.ShowAll = !Cut;
							
							Scene.BaseHeight = Cut
							? (OrientedBounds.Min.Z + OrientedBounds.Max.Z) / 2 - Scene.Metrics.RoomHeight
							: 0;
							
							Scene.ShadowMode = Mode;
							
							Scene.Center =
							(
								OrientedBounds.Min
								+ V3(
									OrientedBounds.Max.X,
									OrientedBounds.Max.Y,
									Cut ? Scene.BaseHeight + Scene.Metrics.RoomHeight : OrientedBounds.Max.Z
								)
							) / 2;
							
							State.Editor.RenderEnv._SetScale(1 + (Orientation & 1))._Update();
							Scene.Data.Instances = [Case.Copy()];
							Frame();
							var Pixels = State.Pixels.ToArray();
							var Depths = State.Editor.Canvas.Deep.Cast<tInt16>().ToArray();
							var Normals = State.Editor.Canvas.Normal.Cast<(tInt8, tInt8)>().ToArray();
							var Bits = State.Editor.Canvas.PosBits.Cast<tNat8>().ToArray();
							var Shadows = State.Editor.Shadow.Deep.Cast<tInt16>().ToArray();
							var Message = $"native={Native}, orientation={Orientation}, cut={Cut}, shadow={Mode}";
							
							Check(
								Pixels.Any(a => a != -1 && a != unchecked((tInt32)0xffe3e9ed)),
								"Invisible mirror fixture: " + Message
							);
							
							var Pick = Enumerable
							.Range(0, Size.X * Size.Y)
							.FirstOrDefault(a => !State.Editor.Canvas.Color[a % Size.X, a / Size.X].IsEmpty(), -1);
							
							Check(Pick >= 0, "No geometry visible: " + Message);
							
							Check(
								mVoxelSceneEditor.Pick(State, V2(Pick % Size.X, Pick / Size.X)) == 0,
								"Picking missed mirrored geometry: " + Message
							);
							
							if (State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer Gpu)
							{
								var Upload = Gpu.Statistics.VoxelUploadBytes;
								Frame();
								
								Check(
									Gpu.Statistics.VoxelUploadBytes == Upload,
									"Warm mirror frames uploaded voxel copies: " + Message
								);
							}
							
							Scene.Linked["reference"] = new()
							{
								Asset = Scene.Linked["reference"].Asset,
								Voxels = Expected,
								Modified = Orientation + 1,
							};
							
							var Reference = Case.Copy();
							Reference.AssetIndex = 1;
							Reference.Rotation = Reference.Tilt = 0;
							Reference.MirrorX = Reference.MirrorY = false;
							Scene.Data.Instances = [Reference];
							Frame();
							
							Check(
								Pixels.SequenceEqual(State.Pixels)
								&& Depths.SequenceEqual(State.Editor.Canvas.Deep.Cast<tInt16>())
								&& Normals.SequenceEqual(State.Editor.Canvas.Normal.Cast<(tInt8, tInt8)>())
								&& Bits.SequenceEqual(State.Editor.Canvas.PosBits.Cast<tNat8>())
								&& Shadows.SequenceEqual(State.Editor.Shadow.Deep.Cast<tInt16>()),
								"Mirror differs from physically reflected geometry: " + Message
							);
						}
					}
				}

				if (Native)
				{
					Check(
						Shape.Blocks.Count == 0 && Shape.RenderBlocks.Count == 0,
						"Native mirrors created CPU rotation/raster copies."
					);
				}
				
				Check(File.ReadAllBytes(SourceFile).SequenceEqual(OriginalBytes), "Mirroring modified the asset file.");
				
				// Thumbnail paths must use the same orientation, including custom/alpha materials.
				var ThumbInstance = new mVoxelEnvironment.tInstance
				{
					Rotation = 1,
					MirrorX = true,
					CustomColor1 = 97,
					CustomColor2 = 19,
				};
				
				var MirroredFile = Path.Combine(Folder, "mirrored.venv");
				var ReferenceFile = Path.Combine(Folder, "reference.venv");
				mVoxelSprite.Save(RefFile, Physical(5));
				mVoxelEnvironment.Save(MirroredFile, new() { Assets = ["shape"], Instances = [ThumbInstance] });
				var ThumbRef = ThumbInstance.Copy();
				ThumbRef.AssetIndex = 0;
				ThumbRef.Rotation = 0;
				ThumbRef.MirrorX = false;
				mVoxelEnvironment.Save(ReferenceFile, new() { Assets = ["reference"], Instances = [ThumbRef] });
				State.Thumbnails.UseGpu(Native);
				var A = State.Thumbnails.GetFileForValidation(aContext.Renderer, MirroredFile);
				var B = State.Thumbnails.GetFileForValidation(aContext.Renderer, ReferenceFile);
				
				Check(
					A.Error == null
					&& B.Error == null
					&& A.ReadPixelsForValidation().SequenceEqual(B.ReadPixelsForValidation()),
					"Scene thumbnails ignored reflection flags."
				);
				
				void Draw(mUIInput.tSnapshot? aInput = null)
				{
					Scene.LastScan = State.Clock.ElapsedMilliseconds;
					mVoxelEditorUI.Draw(State, aContext, aInput ?? mUIInput.tSnapshot.Empty);
					NativeCapture.Read(State);
				}
				
				void Invoke(tText aId)
				{
					aContext.QueueUIAutomationRequest(new(new(aId), mUIAutomationShared.tAction.Invoke, null));
					Draw();
					Draw();
				}
				
				void Key(SDL.Keycode aKey, SDL.Keymod aMod = SDL.Keymod.None)
				{
					var E = new SDL.Event { Type = (tNat32)SDL.EventType.KeyDown };
					E.Key.Key = aKey;
					E.Key.Mod = aMod;
					State.Events.Enqueue(E);
					Draw();
				}
				
				Scene.ShowAll = true;
				Scene.BaseHeight = 0;
				Scene.BaseHeightText = "0";
				State.Editor.RenderEnv._SetScale(1)._Update();
				var Logical = V3(108, 162, 9);

				for (var O = 0; O < 16; O++)
				{
					var Item = new mVoxelEnvironment.tInstance
					{
						Rotation = O & 3,
						MirrorX = (O & 4) != 0,
						MirrorY = (O & 8) != 0,
						CustomColor1 = 97,
						CustomColor2 = 19,
					};
					
					var Shift = CornerShift(Item);
					Item.Position = [Logical.X - Shift.X, Logical.Y - Shift.Y, Logical.Z];
					Scene.Data.Instances = [Item];
					Scene.PlaceMode = false;
					Scene.NeedsFit = true;
					mVoxelSceneEditor.Select(State, 0);
					Draw();
					var Before = Item.Copy();
					var Marker = World(Before, V3(3, 4, 5));
					Invoke("scene-mirror-x");
					var Width = (Item.Rotation & 1) == 0 ? 54 : 27;
					
					Check(
						Scene.X == "108"
						&& Scene.Y == "162"
						&& World(Item, V3(3, 4, 5)) == V3(2 * Logical.X + Width - 1 - Marker.X, Marker.Y, Marker.Z),
						"World-X reflection moved the logical cell or used local axes at rotation " + Item.Rotation
					);
					
					Invoke("scene-mirror-x");
					
					Check(
						Item.MirrorX == Before.MirrorX
						&& Item.MirrorY == Before.MirrorY
						&& Item.Position.SequenceEqual(Before.Position),
						"Double mirror did not restore the original transform."
					);
					
					Marker = World(Item, V3(40, 18, 5));
					Invoke("scene-mirror-y");
					var Height = (Item.Rotation & 1) == 0 ? 27 : 54;
					
					Check(
						Scene.X == "108"
						&& Scene.Y == "162"
						&& World(Item, V3(40, 18, 5))
						== V3(Marker.X, 2 * Logical.Y + Height - 1 - Marker.Y, Marker.Z),
						"Shift+M did not mirror in world Y."
					);
				}

				var Last = Scene.Data.Instances[0].Copy();
				Invoke("scene-mirror-x");
				var Changed = Scene.Data.Instances[0].Copy();
				Key(SDL.Keycode.Z, SDL.Keymod.LCtrl);
				Check(Same(Scene.Data.Instances[0], Last), "Undo lost mirror flags or the compensated origin.");
				Key(SDL.Keycode.Z, SDL.Keymod.LCtrl | SDL.Keymod.LShift);
				Check(Same(Scene.Data.Instances[0], Changed), "Redo lost mirror flags or the compensated origin.");
				mVoxelEnvironment.Save(MirroredFile, Scene.Data);
				
				Check(
					Same(mVoxelEnvironment.Load(MirroredFile).Instances[0], Changed),
					"Saving/loading lost the mirror transform."
				);
				
				Invoke("scene-duplicate");
				var Copy = Scene.Data.Instances[^1];
				
				Check(
					Copy.MirrorX == Changed.MirrorX
					&& Copy.MirrorY == Changed.MirrorY
					&& Copy.CustomColor1 == Changed.CustomColor1
					&& Copy.CustomColor2 == Changed.CustomColor2,
					"Duplication lost reflection/material overrides."
				);
				
				var Pending = mVoxelEnvironment.Orientation(Copy);
				aContext.QueueUIAutomationRequest(new(new("scene-x"), mUIAutomationShared.tAction.SetValue, "108"));
				Draw();
				Key(SDL.Keycode.M);
				
				Check(
					mVoxelEnvironment.Orientation(Copy) == Pending,
					"Typing M mirrored an item while a text field was focused."
				);
				
				Key(SDL.Keycode.Escape);
				mVoxelAssetDock.Choose(State, "shape");
				var Revision = State.Editor.Revision;
				Invoke("scene-mirror-x");
				Invoke("scene-mirror-y");
				
				Check(
					State.Editor.Revision == Revision && Scene.MirrorX && Scene.MirrorY,
					"Preparing a mirrored placement changed document history."
				);
				
				Scene.X = "270";
				Scene.Y = "0";
				Scene.Z = "0";
				mVoxelSceneEditor.Place(State);
				
				Check(
					Scene.Data.Instances[^1].MirrorX && Scene.Data.Instances[^1].MirrorY,
					"Placement dropped the reflection flags."
				);
				
				mVoxelEnvironment.Save(MirroredFile, Scene.Data);
				var Saved = mVoxelEnvironment.Load(MirroredFile).Instances[^1];
				Check(Saved.MirrorX && Saved.MirrorY, "True X/Y reflection flags were not saved.");
				Scene.PlaceMode = false;
				Key(SDL.Keycode.Right, SDL.Keymod.LCtrl);
				var Rotated = Scene.Data.Instances[^1];
				
				Check(
					Rotated.Rotation == (Saved.Rotation + 1) % 4
					&& Rotated.MirrorX
					&& Rotated.MirrorY
					&& Scene.X == "270"
					&& Scene.Y == "0",
					"Rotating a mirrored item lost its flags or logical origin."
				);
			}
		}
		finally
		{
			Directory.Delete(Folder, true);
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

		tColor[,,] Physical(tInt32 aO)
		{
			var ReferenceSource = mVoxelSprite.Load(Path.Combine(Folder, "shape_Form.vxx"));
			var Result = mVoxelSprite.Create(128);

			for (var Z = 0; Z < 128; Z++)
			{
				for (var Y = 0; Y < 128; Y++)
				{
					for (var X = 0; X < 128; X++)
					{
						var MX = (aO & 4) != 0 ? 127 - X : X;
						var MY = (aO & 8) != 0 ? 127 - Y : Y;

						var T = (aO >> 4) switch
						{
							1 => V3(MX, 127 - Z, MY),
							2 => V3(MX, 127 - MY, 127 - Z),
							3 => V3(MX, Z, 127 - MY),
							4 => V3(Z, MY, 127 - MX),
							5 => V3(127 - Z, MY, MX),
							_ => V3(MX, MY, Z),
						};

						var P = (aO & 3) switch
						{
							0 => T,
							1 => V3(127 - T.Y, T.X, T.Z),
							2 => V3(127 - T.X, 127 - T.Y, T.Z),
							_ => V3(T.Y, 127 - T.X, T.Z),
						};
						
						Result[P.X, P.Y, P.Z] = ReferenceSource[X, Y, Z];
					}
				}
			}

			ShareCustomColors(ReferenceSource, Result);
			return Result;
		}

		static tBool Same(mVoxelEnvironment.tInstance a, mVoxelEnvironment.tInstance b) =>
		a.Rotation == b.Rotation
		&& a.MirrorX == b.MirrorX
		&& a.MirrorY == b.MirrorY
		&& a.Position.SequenceEqual(b.Position);

		static tV3 World(mVoxelEnvironment.tInstance a, tV3 p)
		{
			var X = a.MirrorX ? 127 - p.X : p.X;
			var Y = a.MirrorY ? 127 - p.Y : p.Y;
			
			var XY = a.Rotation switch
			{
				0 => V2(X, Y),
				1 => V2(127 - Y, X),
				2 => V2(127 - X, 127 - Y),
				_ => V2(Y, 127 - X),
			};
			
			return V3(XY, p.Z) + V3(a.Position[0], a.Position[1], a.Position[2]);
		}

		static tV3 CornerShift(mVoxelEnvironment.tInstance a)
		{
			var Points = new[] { V2(0, 0), V2(54, 0), V2(0, 27), V2(54, 27) }
			.Select(
				p =>
				{
					var X = a.MirrorX ? 128 - p.X : p.X;
					var Y = a.MirrorY ? 128 - p.Y : p.Y;
					
					return a.Rotation switch
					{
						0 => V2(X, Y),
						1 => V2(128 - Y, X),
						2 => V2(128 - X, 128 - Y),
						_ => V2(Y, 128 - X),
					};
				}
			)
			.ToArray();

			return V3(Points.Min(p => p.X), Points.Min(p => p.Y), 0);
		}
	}
}