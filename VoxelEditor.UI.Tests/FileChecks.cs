using System;
using System.IO;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mVoxelEditorFiles;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class FileChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext, tText? aScreenshotDirectory)
	{
		var Checks = 0;
		var Scratch = Path.Combine(Path.GetTempPath(), "VoxelFiles-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Scratch);

		try
		{
			var Output = Path.Combine(Scratch, "output.van");
			mVoxelSprite.Save(Output, mVoxelSprite.Create(4));
			var WithDefaults = File.ReadAllBytes(Output);
			Reject(() => mVoxelSprite.Save(Output, new tColor[2, 3, 2]));
			Check(File.ReadAllBytes(Output).SequenceEqual(WithDefaults), "Invalid save damaged an existing VAN.");
			Reject(() => mVoxelSprite.Create(3));
			var Blocked = Path.Combine(Scratch, "blocked.van");
			Directory.CreateDirectory(Blocked);
			Reject(() => mVoxelSprite.Save(Blocked, mVoxelSprite.Create(4)));
			Check(!Directory.EnumerateFiles(Scratch, "*.tmp").Any(), "Failed save left temporary files.");

			foreach (var Gpu in new[] { false, true })
			{
				using var State = new tWindowState
				{
					ShowView = true,
					ShowLighting = true,
					ShowDebug = true,
					ShowObjects = true,
					ShowColorDefaults = true,
					Editor = mVoxelEditor.Create(V2(976, 800), 1),
				};
				
				State.Editor.MousePos = V2(-1);
				State.Editor.RenderEnv.Angle = 3;
				State.Editor.RenderEnv._Update();
				State.File.AssetsDirectory = Path.Combine(Scratch, Gpu ? "GPU" : "CPU");
				
				void Draw(mUIInput.tSnapshot? aInput = null)
				{
					mVoxelEditorUI.Draw(State, aContext, aInput ?? mUIInput.tSnapshot.Empty);
					NativeCapture.Read(State);
				}

				void Capture(tText aName)
				{
					if (Gpu || aScreenshotDirectory == null)
					{
						return;
					}
					
					Directory.CreateDirectory(aScreenshotDirectory);
					SDL.GetCurrentRenderOutputSize(aContext.Renderer, out var Width, out var Height);
					
					var Target = SDL.CreateTexture(
						aContext.Renderer,
						SDL.PixelFormat.ARGB8888,
						SDL.TextureAccess.Target,
						Width,
						Height
					);

					try
					{
						if (Target == IntPtr.Zero || !SDL.SetRenderTarget(aContext.Renderer, Target))
						{
							throw new Exception(SDL.GetError());
						}
						
						SDL.SetRenderScale(aContext.Renderer, aContext.Scale, aContext.Scale);
						Draw();
						var Surface = SDL.RenderReadPixels(aContext.Renderer, null);
						
						if (Surface == IntPtr.Zero)
						{
							throw new Exception(SDL.GetError());
						}

						try
						{
							if (!SDL.SaveBMP(Surface, Path.Combine(aScreenshotDirectory, aName + ".bmp")))
							{
								throw new Exception(SDL.GetError());
							}
						}
						finally
						{
							SDL.DestroySurface(Surface);
						}
					}
					finally
					{
						SDL.SetRenderTarget(aContext.Renderer, IntPtr.Zero);
						SDL.DestroyTexture(Target);
					}
				}

				void Invoke(tText aId)
				{
					if (EditorTestCommands.TryInvoke(State, aContext, aId, () => Draw())) { return; }
					aContext.QueueUIAutomationRequest(new(new(aId), mUIAutomationShared.tAction.Invoke, null));
					Draw();
				}

				void SetValue(tText aId, tText aValue)
				{
					aContext.QueueUIAutomationRequest(new(new(aId), mUIAutomationShared.tAction.SetValue, aValue));
					Draw();
				}

				void Key(SDL.Keycode aKey, SDL.Keymod aMod = SDL.Keymod.None, tBool aRepeat = false)
				{
					var Event = new SDL.Event { Type = (tNat32)SDL.EventType.KeyDown };
					Event.Key.Key = aKey;
					Event.Key.Mod = aMod;
					Event.Key.Repeat = aRepeat;
					State.Events.Enqueue(Event);
					Draw();
				}

				void ClickVoxel(tNat8 aButton = 1, tV2? aPixel = null)
				{
					if (aButton == 3)
					{
						Invoke("edit-mode-Erase");
					}
					
					var Size = State.Editor.Canvas.Size;
					var Pixel = aPixel ?? Size / 2;
					var P = CanvasInput.At(aContext, State, Pixel);
					SDL.RenderCoordinatesToWindow(aContext.Renderer, P.X, P.Y, out var X, out var Y);
					Key(SDL.Keycode.LCtrl, SDL.Keymod.LCtrl);

					foreach (var Type in new[] { SDL.EventType.MouseButtonDown, SDL.EventType.MouseButtonUp })
					{
						var Event = new SDL.Event { Type = (tNat32)Type };
						Event.Button.Button = 1;
						Event.Button.X = X;
						Event.Button.Y = Y;
						State.Events.Enqueue(Event);
					}

					Draw();
					
					if (aButton == 3)
					{
						Invoke("edit-mode-Build");
					}
				}

				Draw();
				
				if (Gpu)
				{
					Invoke("renderer-toggle");
					Check(State.Editor.RenderEnv.Renderer != null, "File checks require the GPU renderer.");
				}
				
				Invoke("file-new");
				Check(State.File.Dialog == tDialog.New, "New did not open the cube dialog.");
				Capture("new");
				var Original = State.Editor.TargetBlock;
				SetValue("file-edge", "0");
				Invoke("file-create");
				
				Check(
					ReferenceEquals(Original, State.Editor.TargetBlock) && State.File.Error.Length > 0,
					"Invalid new size replaced the document."
				);
				
				SetValue("file-edge", "4");
				Invoke("file-create");
				
				Check(
					State.Editor.TargetBlock.Length == 64
					&& State.Editor.TargetBlock.Cast<tColor>().All(aColor => aColor.Value == 0)
					&& State.File.Path == null,
					"New did not create an empty 4x4x4 sprite."
				);
				
				ClickVoxel(3);
				Check(!IsDirty(State), "Deleting from an empty sprite marked it modified.");
				State.Editor.SelectedColor = RGB(4, 1, 2);
				ClickVoxel();
				
				Check(
					State.Editor.TargetBlock[2, 2, 2] == State.Editor.SelectedColor && IsDirty(State),
					"Cannot place the first voxel in an empty sprite."
				);
				
				Draw();
				
				var CurrentPreview = State.Thumbnails.GetCurrent(
					aContext.Renderer,
					State.Editor.TargetBlock,
					State.Editor.Revision
				);
				
				Check(
					!CurrentPreview.Empty && aContext.State.ElementRectsPrev.ContainsKey(new("sprite-preview")),
					"The sidebar did not show the edited sprite preview."
				);
				
				Invoke("camera-right");
				
				Check(
					ReferenceEquals(
						CurrentPreview,
						State.Thumbnails.GetCurrent(aContext.Renderer, State.Editor.TargetBlock, State.Editor.Revision)
					),
					"The thumbnail followed the main camera instead of keeping its isometric view."
				);
				
				Invoke("camera-left");
				Invoke("file-save");
				Check(State.File.Dialog == tDialog.SaveAs, "Saving an unnamed document did not ask for a name.");
				SetValue("file-name", "First");
				Capture("save-as");
				
				Draw(
					mUIInput.tSnapshot.Empty with
					{
						KeysPressed = System.Collections.Immutable.ImmutableHashSet.Create(SDL.Keycode.Return),
					}
				);
				
				var First = Path.Combine(State.File.AssetsDirectory, "First.van");
				
				Check(
					State.File.Path == First && mVoxelSprite.Load(First).GetLength(0) == 4 && !IsDirty(State),
					"Save did not write into Assets or clear the modified state."
				);
				
				Capture("editor");
				State.SidebarScroll = State.SidebarScrollMax;
				Capture("sidebar-scrolled");
				State.SidebarScroll = 0;
				ClickVoxel(3);
				Check(IsDirty(State), "Deleting a voxel did not mark the document modified.");
				var Angle = State.Editor.RenderEnv.Angle;
				Key(SDL.Keycode.S, SDL.Keymod.Ctrl);
				Key(SDL.Keycode.S, SDL.Keymod.Ctrl, aRepeat: true);
				
				Check(
					State.Editor.RenderEnv.Angle == Angle
					&& !IsDirty(State)
					&& mVoxelSprite.Load(First).Cast<tColor>().All(aColor => aColor.Value == 0),
					"Ctrl+S changed the camera or failed to save the current file."
				);
				
				ClickVoxel();
				Invoke("file-save-as");
				Check(State.File.Dialog == tDialog.SaveAs, "The Save As command did not open its dialog.");
				SetValue("file-name", "Copy.van");
				Invoke("file-save-confirm");
				var Copy = Path.Combine(State.File.AssetsDirectory, "Copy.van");
				
				Check(
					State.File.Path == Copy
					&& File.Exists(Copy)
					&& !File.ReadAllBytes(Copy).SequenceEqual(File.ReadAllBytes(First)),
					"Save As used the wrong dimension suffix or changed the original."
				);
				
				Invoke("file-save-as");
				SetValue("file-name", "First");
				Invoke("file-save-confirm");
				Check(State.File.Dialog == tDialog.Overwrite, "Save As overwrote an existing file without asking.");
				Invoke("file-cancel");
				
				Check(
					State.File.Path == Copy && !File.ReadAllBytes(Copy).SequenceEqual(File.ReadAllBytes(First)),
					"Cancelling overwrite changed either file."
				);
				
				Invoke("file-save-as");
				SetValue("file-name", "First");
				Invoke("file-save-confirm");
				Invoke("file-overwrite");
				
				Check(
					State.File.Path == First && File.ReadAllBytes(Copy).SequenceEqual(File.ReadAllBytes(First)),
					"Confirmed overwrite failed."
				);
				
				State.Editor.RenderEnv.Dir = 0;
				State.Editor.RenderEnv.Angle = State.Editor.RenderEnv.Matrixes.GetLength(1) - 1;
				State.Editor.DebugRenderMode = tDebugRenderMode.Normal;
				State.LightHeight = State.LightDirection = 0;
				SetLight(State);
				Invoke("file-open");
				Check(State.File.Entries.Contains("Copy.van"), "Open did not list sprites from Assets.");
				var PreviewRect = aContext.State.ElementRectsPrev[new("preview-Copy.van")];
				
				Draw(
					mUIInput.tSnapshot.Empty with
					{
						Mouse = (
							PreviewRect.Pos.X + PreviewRect.Size.X / 2,
							PreviewRect.Pos.Y + PreviewRect.Size.Y / 2
						),
						MouseLeftPressed = true,
						MouseLeftReleased = true,
					}
				);
				
				Check(State.File.Name == "Copy.van", "Clicking a thumbnail did not select the asset.");
				var SavedPreview = State.Thumbnails.GetFileForValidation(aContext.Renderer, Copy);
				Capture("open");
				var Direction = State.Editor.RenderEnv.Dir;
				SetValue("file-name", "Copy.van");
				Key(SDL.Keycode.A);
				Invoke("camera-right");
				
				Check(
					State.Editor.RenderEnv.Dir == Direction,
					"A file dialog leaked keyboard or automation input into the editor."
				);
				
				Invoke("file-open-confirm");
				
				Check(
					State.File.Path == Copy
					&& State.Editor.TargetBlock[2, 2, 2] == State.Editor.SelectedColor
					&& (State.Editor.RenderEnv.Renderer != null) == Gpu,
					"Open did not restore the sprite or retain the renderer."
				);
				
				Check(
					State.Editor.RenderEnv.Dir == State.Editor.RenderEnv.Matrixes.GetLength(0) / 2
					&& State.Editor.RenderEnv.Angle == (State.Editor.RenderEnv.Matrixes.GetLength(1) - 1) / 3
					&& State.Editor.RenderEnv.LightDirection == mV3.V3(5, -3, -9)
					&& State.Editor.DebugRenderMode == tDebugRenderMode.None,
					"Open did not restore the preview camera, lighting and normal color mode."
				);
				
				var LightAngle = State.LightDirection * 2 * MathF.PI;
				var LightHeight = State.LightHeight * MathF.PI;
				
				Check(
					MathF.Abs(MathF.Sin(LightAngle) / MathF.Cos(LightAngle) + 5f / 3) < .001f
					&& MathF.Abs(MathF.Tan(LightHeight) - 9f / MathF.Sqrt(34)) < .001f,
					"Light controls no longer describe the light applied when opening a sprite."
				);
				
				Original = State.Editor.TargetBlock;
				File.WriteAllBytes(Path.Combine(State.File.AssetsDirectory, "Broken.van"), new tNat8[8]);
				Invoke("file-open");
				SetValue("file-name", "Broken.van");
				Invoke("file-open-confirm");
				
				Check(
					State.File.Dialog == tDialog.Open
					&& State.File.Error.Length > 0
					&& ReferenceEquals(Original, State.Editor.TargetBlock)
					&& State.File.Path == Copy,
					"A failed Open changed the current document."
				);
				
				Invoke("file-cancel");
				Invoke("file-save-as");
				SetValue("file-name", "../outside");
				Invoke("file-save-confirm");
				
				Check(
					State.File.Error.Length > 0
					&& State.File.Path == Copy
					&& !File.Exists(Path.Combine(Scratch, "outside.van")),
					"A filename escaped Assets."
				);
				
				Invoke("file-cancel");
				ClickVoxel(3);
				Directory.CreateDirectory(Path.Combine(State.File.AssetsDirectory, "Denied.van"));
				Invoke("file-save-as");
				SetValue("file-name", "Denied");
				Invoke("file-save-confirm");
				
				Check(
					State.File.Error.Length > 0 && State.File.Path == Copy && IsDirty(State),
					"Failed Save As changed document identity or cleared unsaved changes."
				);
				
				Invoke("file-cancel");
				Key(SDL.Keycode.F4, SDL.Keymod.Ctrl);
				Check(State.File.Dialog == tDialog.Unsaved, "Closing a tab discarded unsaved changes.");
				Capture("unsaved");
				Invoke("file-cancel");
				
				Check(
					IsDirty(State) && State.Editor.TargetBlock.Cast<tColor>().All(aColor => aColor.Value == 0),
					"Cancel did not retain the edited document."
				);
				
				Invoke("file-open");
				
				Check(
					State.File.Dialog == tDialog.Open && IsDirty(State),
					"Opening the browser changed the current tab's unsaved edits."
				);
				
				Invoke("file-cancel");
				Key(SDL.Keycode.S, SDL.Keymod.Ctrl);
				Invoke("file-open");
				
				Check(
					State.File.Dialog == tDialog.Open
					&& !IsDirty(State)
					&& mVoxelSprite.Load(Copy).Cast<tColor>().All(aColor => aColor.Value == 0),
					"Saving the active tab did not preserve its contents."
				);
				
				Check(
					ReferenceEquals(SavedPreview, State.Thumbnails.GetFileForValidation(aContext.Renderer, Copy))
					&& SavedPreview.Empty,
					"Saving retained the previous file thumbnail."
				);
				
				Invoke("file-cancel");
				Invoke("file-new");
				var Escape = new SDL.Event { Type = (tNat32)SDL.EventType.KeyDown };
				Escape.Key.Key = SDL.Keycode.Escape;
				SDL.PushEvent(ref Escape);
				var InputState = aContext.PollInput();
				Check(aContext.Running, "GUI_Lib closed the editor before it could handle Escape.");
				State.Events.Enqueue(Escape);
				Draw(InputState);
				Check(State.File.Dialog == tDialog.None && aContext.Running, "Escape in a dialog closed the editor.");
				Invoke("file-new");
				SetValue("file-edge", "4");
				Invoke("file-create");
				ClickVoxel();
				Request(State, aContext, tAction.Close);
				Draw();
				Check(State.File.Dialog == tDialog.Unsaved && aContext.Running, "Closing discarded an unsaved sprite.");
				Invoke("file-unsaved-save");
				SetValue("file-name", "Close");
				Invoke("file-save-confirm");
				
				Check(
					!aContext.Running
					&& File.Exists(Path.Combine(State.File.AssetsDirectory, "Close.van"))
					&& !IsDirty(State),
					"Saving before Close did not finish the pending action."
				);
				
				aContext.Running = true;

				var Layered = mVoxelSprite.Create(8);

				for (var X = 0; X < 8; X += 1)
				{
					for (var Y = 0; Y < 8; Y += 1)
					{
						for (var Z = 0; Z < 8; Z += 1)
						{
							Layered[X, Y, Z] = Z == 7 ? RGB(0, 4, 0) : RGB(4, 1, 0);
						}
					}
				}

				mVoxelSprite.Save(Path.Combine(State.File.AssetsDirectory, "Above.van"), Layered);
				Invoke("file-open");
				SetValue("file-name", "Above.van");
				Invoke("file-open-confirm");
				State.Editor.Zoom = 2;
				Draw();
				
				var PreviewPixels = State
				.Thumbnails.GetCurrent(aContext.Renderer, State.Editor.TargetBlock, State.Editor.Revision)
				.ReadPixelsForValidation();
				
				var TopColor = PreviewPixels
				.Where(aPixel => ((aPixel >> 8) & 255) > 0 && (aPixel & 0xff00ff) == 0)
				.Max();
				
				Capture("opened-from-above");
				
				Check(
					State.Pixels.Contains(TopColor),
					"The opened object's top face has different lighting from its thumbnail."
				);
				
				var Canvas = State.Editor.Canvas;
				var TopCenter = Canvas.Size / 2 + (mV3.V3(0, 0, 3) * State.Editor.RenderEnv.Camera.M).XY();

				var TopPixel = Enumerable
				.Range(0, State.Pixels.Length)
				.Where(aIndex => State.Pixels[aIndex] == TopColor)
				.MinBy(
					aIndex =>
					Math.Abs(aIndex % Canvas.Size.X - TopCenter.X) + Math.Abs(aIndex / Canvas.Size.X - TopCenter.Y)
				);

				var TopPoint = V2(TopPixel % Canvas.Size.X, TopPixel / Canvas.Size.X);
				var TopVoxel = State.Editor.Pick(TopPoint) + mV3.V3(4);
				Check(TopVoxel.Z == 7, "The apparent top face does not pick the highest voxel layer.");
				ClickVoxel(3, TopPoint);
				
				Check(
					State.Editor.TargetBlock[TopVoxel.X, TopVoxel.Y, TopVoxel.Z].Value == 0,
					"The display transform deleted a voxel outside the clicked top face."
				);
				
				ClickVoxel(1, TopPoint);
				
				Check(
					State.Editor.TargetBlock[TopVoxel.X, TopVoxel.Y, TopVoxel.Z] == State.Editor.SelectedColor,
					"Adding to the visible +Z face did not place the voxel above the surface."
				);
			}
		}
		finally
		{
			Directory.Delete(Scratch, recursive: true);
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

		void Reject(Action aAction)
		{
			try
			{
				aAction();
			}
			catch (Exception Error)
			when (Error is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException)
			{
				Checks += 1;
				return;
			}

			throw new Exception("Invalid voxel file operation was accepted.");
		}
	}
}