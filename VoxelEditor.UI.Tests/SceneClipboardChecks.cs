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

internal static class SceneClipboardChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext)
	{
		var Checks = 0;
		void Check(tBool Value, tText Message) { if (!Value) { throw new Exception(Message); } Checks++; }
		var Folder = Path.Combine(Path.GetTempPath(), "VoxelSceneClipboard-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);
		tNat8[]? SoftwareColors = null;
		tInt16[]? SoftwareDepths = null;

		try
		{
			var Voxels = mVoxelSprite.Create(16);

			for (var Z = 1; Z < 7; Z++)
			for (var Y = 1; Y < 7; Y++)
			for (var X = 1; X < 7; X++) { Voxels[X, Y, Z] = new() { Value = cCustomColor1 }; }

			mVoxelSprite.Save(Path.Combine(Folder, "leaf_Item.vxx"), Voxels);
			mVoxelSprite.Save(Path.Combine(Folder, "unused_Other.vxx"), Voxels);
			mVoxelEnvironment.Save(Path.Combine(Folder, "inner_Inner.vgrp"), new() { Assets = ["leaf"], Instances = [new() { Position = [0, 9, 0], MirrorX = true }] });
			mVoxelEnvironment.Save(Path.Combine(Folder, "assembly_Assembly.vgrp"), new() { Assets = ["inner"], Instances = [new() { Rotation = 1 }] });

			foreach (var Native in new[] { false, true })
			foreach (var TargetGroup in new[] { false, true })
			{
				Console.WriteLine("Scene clipboard: " + (Native ? "GPU" : "Software") + (TargetGroup ? " scene to group" : " group to scene"));
				var SourcePath = Path.Combine(Folder, TargetGroup ? "Source.venv" : "source_Source.vgrp");
				var TargetPath = Path.Combine(Folder, TargetGroup ? "target_Target.vgrp" : "Target.venv");
				
				var Data = new mVoxelEnvironment.tEnvironment
				{
					Assets = ["unused", "assembly", "leaf"],
					Instances = [
						new() { AssetIndex = 1, Position = [-18, 0, 0], Rotation = 1, MirrorY = true, PartColors = new() { ["inner@0/leaf@0/1"] = RGB(2, 4, 1).Value } },
						new() { AssetIndex = 0, Position = [45, 0, 0] },
						new() { AssetIndex = 2, Position = [0, 9, 3], Rotation = 2, Tilt = 1, MirrorX = true, CustomColor1 = RGB(4, 1, 2).Value, CustomColor2 = RGB(1, 2, 4).Value },
						new() { AssetIndex = -1, Position = [9, 0, 18], Light = new() { Color = [210, 230, 255], Brightness = 1.5f, Shadows = mPointLighting.tShadowMode.None } }
					],
				};

				mVoxelEnvironment.Save(SourcePath, Data);
				mVoxelEnvironment.Save(TargetPath, new() { Assets = ["leaf", "unused"], Instances = [new() { AssetIndex = 1, Position = [27, 0, 0] }] });
				var BeforeFiles = Directory.GetFiles(Folder).ToDictionary(P => P, File.ReadAllBytes);
				using var State = new tWindowState { ActiveDocument = -1, Editor = mVoxelEditor.Create(V2(720, 640), 1), UIRenderer = aContext.Renderer, ShowAssets = false };
				State.File.AssetsDirectory = Folder;
				mVoxelEditorFiles.OpenPath(State, SourcePath);
				if (Native) { ToggleRenderer(State); }
				Check(!Native || State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer, "Clipboard checks require the GPU backend.");
				void Draw() => mVoxelEditorUI.Draw(State, aContext, mUIInput.tSnapshot.Empty);

				void Key(SDL.Keycode Key, tBool Repeat = false)
				{
					var E = new SDL.Event { Type = (tNat32)SDL.EventType.KeyDown };
					E.Key.Key = Key;
					E.Key.Mod = Key == SDL.Keycode.Escape ? SDL.Keymod.None : SDL.Keymod.LCtrl;
					E.Key.Repeat = Repeat;
					State.Events.Enqueue(E);
					Draw();
				}

				Draw();
				var Source = State.Scene!;
				var Original = mVoxelEnvironmentJNI.Format(Source.Data);
				Key(SDL.Keycode.V);
				Check(State.History.Index == 0 && Original == mVoxelEnvironmentJNI.Format(Source.Data), "An empty clipboard must leave the document untouched.");
				mVoxelSceneEditor.Select(State, 0);
				mVoxelSceneEditor.ToggleSelection(State, 2);
				mVoxelSceneEditor.ToggleSelection(State, 3);
				var Expected = new[] { 0, 2, 3 }.Select(I => Signature(Source.Data, I)).ToArray();
				Key(SDL.Keycode.C);
				var Clipboard = State.SceneClipboard!;
				Check(Clipboard.Instances.Count == 3 && Clipboard.Assets.SequenceEqual(new[] { "assembly", "leaf" }), "Copy must capture the entire noncontiguous selection with its own asset table.");
				Check(State.History.Index == 0 && State.Editor.Revision == 0 && Original == mVoxelEnvironmentJNI.Format(Source.Data), "Copy must not edit the source or its history.");
				mVoxelSceneEditor.Select(State, -1);
				Key(SDL.Keycode.C);
				Check(ReferenceEquals(Clipboard, State.SceneClipboard), "Copying an empty selection must retain the previous clipboard.");
				Source.Data.Instances[0].PartColors!["inner@0/leaf@0/1"] = RGB(0, 0, 0).Value;
				Source.Data.Instances[2].Position[0] = 90;
				Source.Data.Instances[3].Light!.Color[0] = 1;
				mVoxelEditorFiles.OpenPath(State, TargetPath);
				var Target = State.Scene!;
				Target.NeedsFit = false;
				Target.Center = V3(6, 9, 5);
				Target.Zoom = 2;
				Target.ShadowMode = tShadowMode.Off;
				var BeforePaste = mVoxelEnvironmentJNI.Format(Target.Data);
				Draw();
				Key(SDL.Keycode.V);
				Check(Target.Data.Instances.Count == 4 && State.History.Index == 1 && State.History.Pending == null, "Paste must add all copies in a single completed undo step.");
				Check(mVoxelSceneEditor.SelectedIndices(Target).SequenceEqual(new[] { 1, 2, 3 }) && !Target.PlaceMode, "Every pasted item must be selected together, excluding existing objects.");
				Check(Expected.SequenceEqual(Enumerable.Range(1, 3).Select(I => Signature(Target.Data, I))), "Paste lost asset IDs, original coordinates, orientations, recursive colors or light properties.");
				Check(Target.Data.Assets.SequenceEqual(new[] { "leaf", "unused", "assembly" }) && mVoxelSceneEditor.RenderInstances(Target).Count == 4, "Paste must remap asset indices and load nested group dependencies.");
				var FirstPaste = mVoxelEnvironmentJNI.Format(Target.Data);
				Key(SDL.Keycode.V, true);
				Check(FirstPaste == mVoxelEnvironmentJNI.Format(Target.Data) && State.History.Index == 1, "Key repeat must not create additional copies.");

				if (Native)
				{
					var Gpu = (mGpuResidentRenderer.tRenderer)State.Editor.RenderEnv.Renderer!;
					Check(Gpu.Statistics.ValidationReadBytes == 0 && Gpu.Statistics.MetadataReadBytes == 0 && Gpu.BufferReadBytes == Gpu.Statistics.PickReadBytes && Gpu.BufferCopyBytes == 0 && State.Pixels.Length == 0, "Copy/paste must preserve the GPU production transfer rules without validation readbacks.");
				}

				NativeCapture.Read(State);
				var Colors = State.Editor.Canvas.Color.Cast<tColor>().Select(C => C.Value).ToArray();
				var Depths = State.Editor.Canvas.Deep.Cast<tInt16>().ToArray();
				Check(Colors.Any(C => C != 0), "Pasted objects must be rendered.");
				
				if (!Native) { SoftwareColors = Colors; SoftwareDepths = Depths; }
				else { Check(SoftwareColors!.SequenceEqual(Colors) && SoftwareDepths!.SequenceEqual(Depths), "Software/GPU pasted geometry, colors or depths differ."); }
				
				State.RequestedFocus = new("scene-x");
				Draw();
				Check(aContext.State.Focus == new tUIId("scene-x"), "The clipboard text-focus fixture must focus the position field.");
				Key(SDL.Keycode.C);
				Key(SDL.Keycode.V);
				Check(ReferenceEquals(Clipboard, State.SceneClipboard) && FirstPaste == mVoxelEnvironmentJNI.Format(Target.Data) && State.History.Index == 1, "Text-field copy/paste must take priority over scene clipboard commands.");
				Key(SDL.Keycode.Escape);
				Key(SDL.Keycode.Z);
				Check(BeforePaste == mVoxelEnvironmentJNI.Format(Target.Data) && State.History.Index == 0 && mVoxelSceneEditor.SelectedIndices(Target).Length == 0, "Undo must remove the entire paste including newly added asset IDs.");
				mVoxelHistory.Step(State, true);
				Draw();
				Check(FirstPaste == mVoxelEnvironmentJNI.Format(Target.Data) && mVoxelSceneEditor.SelectedIndices(Target).SequenceEqual(new[] { 1, 2, 3 }), "Redo must restore all pasted objects and their multiselection.");
				Key(SDL.Keycode.V);
				Check(Target.Data.Instances.Count == 7 && mVoxelSceneEditor.SelectedIndices(Target).SequenceEqual(new[] { 4, 5, 6 }) && Expected.SequenceEqual(Enumerable.Range(4, 3).Select(I => Signature(Target.Data, I))), "Repeated paste must create fresh selected copies from the unchanged snapshot.");
				Check(!ReferenceEquals(Target.Data.Instances[1].PartColors, Target.Data.Instances[4].PartColors) && !ReferenceEquals(Target.Data.Instances[3].Light!.Color, Target.Data.Instances[6].Light!.Color), "Pasted colors and light arrays must be independent of previous copies.");
				Key(SDL.Keycode.Z);
				mVoxelDocuments.Activate(State, 0);
				mVoxelDocuments.RemoveActive(State);
				Draw();
				Key(SDL.Keycode.V);
				Check(State.Scene == Target && Target.Data.Instances.Count == 7 && Expected.SequenceEqual(Enumerable.Range(4, 3).Select(I => Signature(Target.Data, I))), "Closing the source tab must retain the clipboard snapshot.");
				Key(SDL.Keycode.Z);
				var Step = mVoxelSceneEditor.Grid(State);
				mVoxelSceneEditor.Duplicate(State);
				Draw();
				Check(Target.Data.Instances.Count == 7 && mVoxelSceneEditor.SelectedIndices(Target).SequenceEqual(new[] { 4, 5, 6 }) && ReferenceEquals(Clipboard, State.SceneClipboard), "The Copy button must duplicate the whole selection without replacing the clipboard.");
				Check(Enumerable.Range(0, 3).All(I => Target.Data.Instances[4 + I].Position.SequenceEqual(new[] { Target.Data.Instances[1 + I].Position[0] + Step, Target.Data.Instances[1 + I].Position[1], Target.Data.Instances[1 + I].Position[2] })), "Duplicate must apply the same grid offset to every selected object.");
				Key(SDL.Keycode.Z);
				var MissingFolder = Path.Combine(Folder, "Missing");
				Directory.CreateDirectory(MissingFolder);
				State.File.AssetsDirectory = MissingFolder;
				Key(SDL.Keycode.V);
				Check(FirstPaste == mVoxelEnvironmentJNI.Format(Target.Data) && State.History.Index == 1 && State.History.CanRedo && Target.Error.Contains("Missing asset:"), "Missing dependencies must reject the whole paste and preserve redo.");
				State.File.AssetsDirectory = Folder;

				if (TargetGroup)
				{
					mVoxelDocuments.Add(State, mVoxelSprite.Create(1), null, new() { Data = new() { Assets = ["target"], Instances = [new()] } });
					mVoxelSceneEditor.Select(State, 0);
					Key(SDL.Keycode.C);
					mVoxelDocuments.Activate(State, 0);
					Key(SDL.Keycode.V);
					Check(State.Scene == Target && FirstPaste == mVoxelEnvironmentJNI.Format(Target.Data) && State.History.Index == 1 && Target.Error.Contains("Cyclic", StringComparison.OrdinalIgnoreCase), "Pasting a group into itself must be rejected before changing its document.");
				}

				mVoxelSceneEditor.Select(State, 3);
				Key(SDL.Keycode.C);
				mVoxelDocuments.Add(State, mVoxelSprite.Create(1), null, new(), MissingFolder);
				Key(SDL.Keycode.V);
				Check(State.Scene!.Data.Assets.Count == 0 && State.Scene.Data.Instances.Count == 1 && Signature(State.Scene.Data, 0) == Expected[2] && mVoxelSceneEditor.SelectedIndices(State.Scene).SequenceEqual(new[] { 0 }), "A light-only clipboard must paste and select its copy in an empty scene without library assets.");
				Check(Directory.GetFiles(Folder).Length == BeforeFiles.Count && BeforeFiles.All(P => File.ReadAllBytes(P.Key).SequenceEqual(P.Value)), "Clipboard operations must not create or modify scene, group or asset files.");
			}
		}
		finally { Directory.Delete(Folder, true); }

		return Checks;
	}

	private static tText Signature(mVoxelEnvironment.tEnvironment aData, tInt32 aIndex)
	{
		var Item = aData.Instances[aIndex].Copy();
		var Ids = Item.Light == null ? new[] { aData.Assets[Item.AssetIndex] } : [];
		if (Item.Light == null) { Item.AssetIndex = 0; }
		return mVoxelEnvironmentJNI.Format(new() { Assets = Ids.ToList(), Instances = [Item] });
	}
}