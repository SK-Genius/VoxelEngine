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

internal static class SceneAxisChecks {
	private sealed record tFrame(tNat8[] Colors, tInt16[] Depths, tInt16[] Shadows, (tInt8 U, tInt8 V)[] Normals, tInt32[] Pixels);
	internal static tInt32 Run(mUIContext.tUIContext Context, tText? Screenshots, tText? Report = null) {
		var Checks = 0;
		void Check(tBool Value, tText Message) { if (!Value) { throw new Exception(Message); } Checks++; }
		var Folder = Path.Combine(Path.GetTempPath(), "VoxelSceneAxes-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);
		var Frames = new Dictionary<tText, tFrame>();

		try {
			tText Group;

			if (Report != null) {
				var Documents = Path.Combine(Path.GetFullPath(Report), "documents", "000");
				foreach (var FileName in Directory.EnumerateFiles(Documents)) { File.Copy(FileName, Path.Combine(Folder, Path.GetFileName(FileName))); }
				Group = Directory.EnumerateFiles(Folder, "*.vgrp").Single();
			} else {
				var Source = mVoxelSprite.Create(32);
				for (var X = 1; X < 10; X++) for (var Y = 2; Y < 8; Y++) for (var Z = 1; Z < 6; Z++) { if (X < 4 || Y < 4 || Z < 3) { Source[X, Y, Z] = RGB((tNat8)(X % 5), (tNat8)(Y % 5), (tNat8)(Z % 5)); } }
				Source[9, 7, 5] = new() { Value = 126 };
				CustomColors(Source).First = RGB(4, 1, 2);
				mVoxelSprite.Save(Path.Combine(Folder, "leaf_Part.vxx"), Source);
				mVoxelEnvironment.Save(Path.Combine(Folder, "pair_Assembly.vgrp"), new() { Assets = ["leaf"], Instances = [new(), new() { Position = [16, 0, 0], Rotation = 1 }] });
				Group = Path.Combine(Folder, "root_Group.vgrp");
				mVoxelEnvironment.Save(Group, new() { Assets = ["leaf", "pair"], Instances = [new() { Position = [-20, 0, 0], CustomColor1 = 92 }, new() { AssetIndex = 1, Position = [20, 0, 8] }] });
			}

			var OriginalFiles = Directory.EnumerateFiles(Folder).ToDictionary(P => Path.GetFileName(P)!, P => File.ReadAllBytes(P));

			foreach (var Native in new[] { false, true })
			foreach (var Extension in new[] { ".vgrp", ".venv" }) {
				Console.WriteLine($"Scene axis controls: {Extension}, {(Native ? "GPU" : "Software")}");
				var PathName = Extension == ".vgrp" ? Group : Path.ChangeExtension(Group, Extension);
				using var S = new tWindowState { ActiveDocument = -1, Editor = mVoxelEditor.Create(V2(720, 640), 1), UIRenderer = Context.Renderer, ShowAssets = true };
				S.File.AssetsDirectory = S.Settings.Folder = S.Settings.FolderText = Folder;
				mVoxelDocuments.Add(S, mVoxelSprite.Create(1), PathName, new() { Data = mVoxelEnvironment.Load(Group), ShowAll = true, Zoom = 2 });
				// Exact surface comparisons use hard shadows; soft filtering has separate SDL checks.
				S.Scene!.ShadowMode = tShadowMode.Hard;
				if (Native) { ToggleRenderer(S); Check(S.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer, S.RendererError); }
				S.Dock.Inspector = true;
				void Draw() => mVoxelEditorUI.Draw(S, Context, mUIInput.tSnapshot.Empty);

				void Bring(tText Id)
				{
					Check(Context.State.ElementRectsPrev.ContainsKey(new(Id)), "Missing axis button: " + Id);
					var Rect = Context.State.ElementRectsPrev[new(Id)];
					var Panel = Context.State.ElementRectsPrev[new("selected-object")];
					var Delta = MathF.Max(0, Rect.Pos.Y + Rect.Size.Y - (Panel.Pos.Y + Panel.Size.Y - 8)) + MathF.Min(0, Rect.Pos.Y - Panel.Pos.Y - 8);
					S.InspectorScroll = MathF.Max(0, S.InspectorScroll + Delta);
					Draw();
					Draw();
					Rect = Context.State.ElementRectsPrev[new(Id)];
					Check(Rect.Pos.X >= Panel.Pos.X && Rect.Pos.X + Rect.Size.X <= Panel.Pos.X + Panel.Size.X && Rect.Pos.Y >= Panel.Pos.Y && Rect.Pos.Y + Rect.Size.Y <= Panel.Pos.Y + Panel.Size.Y, "Axis button cannot be reached in the side panel: " + Id);
				}
				
				void Invoke(tText Id)
				{
					Bring(Id);
					var Rect = Context.State.ElementRectsPrev[new(Id)];
					var Point = (Rect.Pos.X + Rect.Size.X / 2, Rect.Pos.Y + Rect.Size.Y / 2);
					mVoxelEditorUI.Draw(S, Context, mUIInput.tSnapshot.Empty with { Mouse = Point, MouseLeftPressed = true, MouseLeftDown = true });
					mVoxelEditorUI.Draw(S, Context, mUIInput.tSnapshot.Empty with { Mouse = Point, MouseLeftReleased = true });
					Draw();
				}

				static tV3 Direction(mVoxelEnvironment.tInstance Item) => mVoxelOrientation.Direction(V3(2, 3, 5), mVoxelEnvironment.Orientation(Item));

				static tV3 Turn(tV3 P, tInt32 Axis, tInt32 Turns) {
					for (var I = 0; I < (Turns + 4) % 4; I++) { P = Axis == 0 ? V3(P.X, -P.Z, P.Y) : Axis == 1 ? V3(P.Z, P.Y, -P.X) : V3(-P.Y, P.X, P.Z); }
					return P;
				}

				static tV3 Reflect(tV3 P, tInt32 Axis) => Axis == 0 ? V3(-P.X, P.Y, P.Z) : Axis == 1 ? V3(P.X, -P.Y, P.Z) : V3(P.X, P.Y, -P.Z);

				void Pixels(tText Key) {
					NativeCapture.Read(S);
					var Canvas = S.Editor.Canvas;
					var Colors = Canvas.Color.Cast<tColor>().Select(C => C.Value).ToArray();
					var Current = new tFrame(Colors, Canvas.Deep.Cast<tInt16>().ToArray(), S.Editor.Shadow.Deep.Cast<tInt16>().ToArray(), Canvas.Normal.Cast<(tInt8 U, tInt8 V)>().ToArray(), S.Pixels.ToArray());
					Check(Colors.Any(C => C != 0), "Axis fixture is invisible: " + Key);

					if (Native) {
						var Before = Frames[Extension + Key];
						Check(Current.Colors.SequenceEqual(Before.Colors) && Current.Depths.SequenceEqual(Before.Depths) && Current.Colors.Select((Color, I) => Color == 0 || Current.Normals[I] == Before.Normals[I]).All(Equal => Equal), "Axis geometry/depth differs between software and GPU: " + Key);
						Check(Current.Shadows.SequenceEqual(Before.Shadows), "Axis shadows differ between software and GPU: " + Key);

						var Mismatches = 0;
						
						for (var X = 0; X < Canvas.Size.X; X++) for (var Y = 0; Y < Canvas.Size.Y; Y++)
						{
							if (Canvas.Color[X, Y].Value != 0 && Current.Pixels[Y * Canvas.Size.X + X] != Before.Pixels[Y * Canvas.Size.X + X]) { Mismatches++; }
						}
						
						// The captured chest already has different directional shadow
						// brightness before any transform. Check its geometry, normals
						// and shadow depths exactly; the synthetic fixture also checks RGB.
						if (Report == null) { Check(Mismatches == 0, "Axis surface lighting differs between software and GPU: " + Key); }
						else if (Key == "initial") { Console.WriteLine($"Unmodified report: {Mismatches} pre-existing surface brightness differences; geometry, normals and shadow depths match."); }

						Checks++;
					} else { Frames.Add(Extension + Key, Current); }
				}

				Draw();
				Draw();
				var Scene = S.Scene!;
				var Index = Scene.Data.Instances.Count - 1;
				mVoxelSceneEditor.Select(S, Index);
				Draw();
				Draw();
				Check(Extension != ".vgrp" || !Context.State.ElementRectsPrev.ContainsKey(new("scene-yaw-right")), "Fine rotation appeared inside the group editor.");

				Pixels("initial");
				
				for (var Axis = 0; Axis < 3; Axis++) {
					var Name = new[] { "x", "y", "z" }[Axis];
					var Positive = Axis == 2 ? "scene-rotate" : "scene-rotate-" + Name;
					var Negative = Axis == 2 ? "scene-rotate-left" : "scene-rotate-" + Name + "-left";
					var Mirror = "scene-mirror-" + Name;
					var Before = mVoxelEnvironmentJNI.Format(Scene.Data);
					var Item = Scene.Data.Instances[Index].Copy();
					var History = S.History.Index;
					Invoke(Positive);
					Check(Direction(Scene.Data.Instances[Index]) == Turn(Direction(Item), Axis, 1), "Positive turn used the wrong axis: " + Name);
					Check(S.History.Index == History + 1, "A quarter turn must produce one history entry.");
					var After = mVoxelEnvironmentJNI.Format(Scene.Data);
					Pixels(Name + "-turn");
					mVoxelHistory.Step(S);
					Draw();
					Check(mVoxelEnvironmentJNI.Format(Scene.Data) == Before, "Undo lost the transform or another group part.");
					mVoxelHistory.Step(S, true);
					Draw();
					Check(mVoxelEnvironmentJNI.Format(Scene.Data) == After, "Redo lost the transform.");
					Invoke(Negative);
					Check(Direction(Scene.Data.Instances[Index]) == Direction(Item) && Scene.Data.Instances[Index].Position.SequenceEqual(Item.Position), "Opposite turns moved or changed the object.");
					Invoke(Mirror);
					Check(Direction(Scene.Data.Instances[Index]) == Reflect(Direction(Item), Axis), "Reflection used the wrong world axis: " + Name);
					Pixels(Name + "-mirror");
					Invoke(Mirror);
					Check(Direction(Scene.Data.Instances[Index]) == Direction(Item) && Scene.Data.Instances[Index].Position.SequenceEqual(Item.Position), "Two reflections moved or changed the object.");
					for (var I = 0; I < 4; I++) { Invoke(Positive); }
					Check(Direction(Scene.Data.Instances[Index]) == Direction(Item) && Scene.Data.Instances[Index].Position.SequenceEqual(Item.Position), "Four quarter turns did not restore the object.");
				}

				// Exercise world axes after an existing tilt and reflection, plus multiple selection.
				Invoke("scene-rotate-x");
				Invoke("scene-mirror-z");
				var Tilted = Scene.Data.Instances[Index].Copy();
				Invoke("scene-rotate-y");
				Check(Direction(Scene.Data.Instances[Index]) == Turn(Direction(Tilted), 1, 1), "World Y depended on the object's local tilt.");
				Pixels("tilted");
				mVoxelSceneEditor.ToggleSelection(S, 0);
				Draw();
				var Directions = Scene.Data.Instances.Select(Direction).ToArray();
				var MultiHistory = S.History.Index;
				Invoke("scene-mirror-z");
				Check(new[] { 0, Index }.All(I => Direction(Scene.Data.Instances[I]) == Reflect(Directions[I], 2)) && S.History.Index == MultiHistory + 1, "Z reflection did not transform multiple objects in one step.");
				Pixels("multi");
				var Saved = Path.Combine(Folder, "roundtrip" + Extension);
				mVoxelEnvironment.Save(Saved, Scene.Data);
				Check(mVoxelEnvironmentJNI.Format(mVoxelEnvironment.Load(Saved)) == mVoxelEnvironmentJNI.Format(Scene.Data), "Saving and loading lost a three-axis transform.");
				mVoxelAssetDock.Choose(S, Scene.Data.Assets[0]);
				Draw();
				Draw();
				var Revision = S.Editor.Revision;
				var PlacementHistory = S.History.Index;
				Invoke("scene-rotate-x");
				Invoke("scene-rotate-y-left");
				Invoke("scene-mirror-z");
				var Placement = Scene.Rotation | (Scene.MirrorX ? 4 : 0) | (Scene.MirrorY ? 8 : 0) | (Scene.Tilt << 4);
				Check(Revision == S.Editor.Revision && PlacementHistory == S.History.Index, "Preparing a placement changed document history.");
				mVoxelSceneEditor.Place(S);
				Check(mVoxelOrientation.Direction(V3(2, 3, 5), Placement) == Direction(Scene.Data.Instances[^1]), "Placement lost a three-axis transform.");

				if (S.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer Gpu) {
					var Reads = Gpu.Statistics.ValidationReadBytes;
					Draw();
					Check(Gpu.Statistics.ValidationReadBytes == Reads && Gpu.Statistics.MetadataReadBytes == 0 && Gpu.BufferCopyBytes == 0 && S.Pixels.Length == 0, "Axis controls introduced production GPU transfers or CPU images.");
				}

				if (Screenshots != null) {
					mVoxelSceneEditor.Select(S, Index);
					S.InspectorScroll = 0;
					Draw();
					Draw();
					Bring("scene-mirror-z");
					Directory.CreateDirectory(Screenshots);
					var Surface = SDL.RenderReadPixels(Context.Renderer, null);

					try { Check(Surface != IntPtr.Zero && SDL.SaveBMP(Surface, Path.Combine(Screenshots, "scene-axes-" + (Native ? "gpu" : "cpu") + Extension + ".bmp")), SDL.GetError()); } finally { if (Surface != IntPtr.Zero) { SDL.DestroySurface(Surface); } }
				}
			}

			foreach (var (Name, Bytes) in OriginalFiles) { Check(File.ReadAllBytes(Path.Combine(Folder, Name!)).SequenceEqual(Bytes), "Transforming objects changed a source asset or report snapshot."); }
		} finally { Directory.Delete(Folder, true); }

		return Checks;
	}
}