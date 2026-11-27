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

internal static class GroupChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext, tText? aScreenshots = null)
	{
		var Checks = 0;
		void Check(tBool Value, tText Message) { if (!Value) { throw new Exception(Message); } Checks++; }
		var Folder = Path.Combine(Path.GetTempPath(), "VoxelGroupsUI-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);
		tInt32[]? SoftwareFrame = null;
		tNat8[]? SoftwareColors = null;
		tInt16[]? SoftwareDepths = null;
		(tInt8 U, tInt8 V)[]? SoftwareNormals = null;
		
		try
		{
			foreach (var Native in new[] { false, true })
			{
				var Source = mVoxelSprite.Create(16);
				for (var Z = 0; Z < 6; Z++) { for (var Y = 1; Y < 7; Y++) { for (var X = 1; X < 6; X++) { if (X < 3 || Z < 2) { Source[X, Y, Z] = RGB(4, 2, 1); } } } }
				mVoxelSprite.Save(Path.Combine(Folder, "cube_Item[zeta][alpha][test].vxx"), Source);
				
				var Data = new mVoxelEnvironment.tEnvironment {
					Assets = ["cube"],
					Instances = [
						new() { Position = [-12, 0, 0] },
						new() { Position = [9, 0, 0], Rotation = 1, MirrorY = true },
						new() { AssetIndex = -1, Position = [0, 7, 12], Light = new() { Shadows = mPointLighting.tShadowMode.None } }
					]
				};
				
				var Original = mVoxelEnvironmentJNI.Format(Data);
				using var State = new tWindowState { Editor = mVoxelEditor.Create(V2(720, 640), 1), UIRenderer = aContext.Renderer, ShowAssets = false, ShowView = true };
				State.File.AssetsDirectory = Folder;
				mVoxelDocuments.Add(State, mVoxelSprite.Create(1), null, new() { Data = Data, NeedsFit = false, Center = V3(0, 0, 4), Zoom = 2 });
				if (Native) { ToggleRenderer(State); Check(State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer, "Group tests require the GPU."); }
				void Draw() { mVoxelEditorUI.Draw(State, aContext, mUIInput.tSnapshot.Empty); NativeCapture.Read(State); }
				void Invoke(tText Id) { aContext.QueueUIAutomationRequest(new(new(Id), mUIAutomationShared.tAction.Invoke, null)); Draw(); }
				void Set(tText Id, tText Value) { aContext.QueueUIAutomationRequest(new(new(Id), mUIAutomationShared.tAction.SetValue, Value)); Draw(); }
				
				void Key(SDL.Keycode Key, SDL.Keymod Mods = SDL.Keymod.None)
				{ var E = new SDL.Event { Type = (tNat32)SDL.EventType.KeyDown }; E.Key.Key = Key; E.Key.Mod = Mods; State.Events.Enqueue(E); Draw(); }
				
				Draw();
				var Scene = State.Scene!;
				Original = mVoxelEnvironmentJNI.Format(Scene.Data);
				var Before = State.Pixels.ToArray();
				
				if (Native)
				{
					var Occupied = Enumerable.Range(0, Before.Length).Where(a => !State.Editor.Canvas.Color[a % State.Editor.Canvas.Size.X, a / State.Editor.Canvas.Size.X].IsEmpty()).ToArray();
					Check(Occupied.All(a => SoftwareFrame![a] == Before[a]), "Software/GPU group fixture geometry pixels differ.");
				}
				else { SoftwareFrame = Before; }
				
				mVoxelSceneEditor.Select(State, 0);
				mVoxelSceneEditor.ToggleSelection(State, 1);
				mVoxelSceneEditor.ToggleSelection(State, 2);
				Key(SDL.Keycode.G, SDL.Keymod.LCtrl);
				Check(State.File.Dialog == mVoxelEditorFiles.tDialog.Group, "Ctrl+G must open the group naming dialog.");
				Check(State.File.Name == "Item_Light source", "The group name suggestion must include each selected object name once, retaining its first occurrence.");
				Check(State.File.Tags == "alpha, test, zeta", "Group tags must combine all selected tags without duplicates and in alphabetical order.");
				Key(SDL.Keycode.Escape);
				Check(State.History.Index == 0 && mVoxelEnvironmentJNI.Format(Scene.Data) == Original, "Cancelling grouping changed the scene.");
				Key(SDL.Keycode.G, SDL.Keymod.LCtrl);
				var Id = State.File.SaveId;
				Set("file-name", "Sitzgruppe");
				Set("file-tags", "test, wohnen");
				Invoke("file-group-confirm");
				Draw();
				var GroupPath = Path.Combine(Folder, mVoxelAssets.FileName(Id, "Sitzgruppe", ["test", "wohnen"], 0));
				
				Check(
					File.Exists(GroupPath) && Scene.Data.Instances.Count == 1 && State.History.Index == 1 && State.File.Dialog == mVoxelEditorFiles.tDialog.None,
					"Grouping must write a named .vgrp and replace the selection in one history step: " + State.File.Error
				);
				
				Check(mVoxelEnvironment.Load(GroupPath).Instances.Count == 3 && Scene.Linked[Id].Group != null && State.Dock.Assets.Any(a => a.Id == Id), "Group file, links or item library missing.");
				mVoxelSceneEditor.Select(State, -1);
				Draw();
				Check(Before.SequenceEqual(State.Pixels), "Grouping changed geometry, materials, lights or shadows.");
				var Colors = State.Editor.Canvas.Color.Cast<tColor>().Select(a => a.Value).ToArray();
				var Depths = State.Editor.Canvas.Deep.Cast<tInt16>().ToArray();
				var Normals = State.Editor.Canvas.Normal.Cast<(tInt8 U, tInt8 V)>().ToArray();
				
				if (Native)
				{
					Check(SoftwareColors!.SequenceEqual(Colors) && SoftwareDepths!.SequenceEqual(Depths) && SoftwareNormals!.SequenceEqual(Normals), "Software/GPU group geometry or normals differ.");
				}
				else { SoftwareColors = Colors; SoftwareDepths = Depths; SoftwareNormals = Normals; }
				
				var Indices = Enumerable.Range(0, State.Pixels.Length).Where(a => !State.Editor.Canvas.Color[a % State.Editor.Canvas.Size.X, a / State.Editor.Canvas.Size.X].IsEmpty()).ToArray();
				Check(Indices.Length > 20 && Indices.All(a => mVoxelSceneEditor.Pick(State, V2(a % State.Editor.Canvas.Size.X, a / State.Editor.Canvas.Size.X)) == 0), "Group children must pick the containing instance.");
				mVoxelHistory.Step(State);
				Draw();
				Check(mVoxelEnvironmentJNI.Format(Scene.Data) == Original, "Undo grouping did not restore all original items.");
				mVoxelHistory.Step(State, true);
				Draw();
				mVoxelSceneEditor.Select(State, 0);
				Key(SDL.Keycode.G, SDL.Keymod.LCtrl | SDL.Keymod.LShift);
				Check(Scene.Data.Instances.Count == 3 && State.History.Index == 2, "Ctrl+Shift+G must dissolve a group in one history step.");
				mVoxelSceneEditor.Select(State, -1);
				Draw();
				Check(Before.SequenceEqual(State.Pixels), "Dissolving changed the rendered items.");
				mVoxelHistory.Step(State);
				Draw();
				Check(Scene.Data.Instances.Count == 1, "Undo dissolve did not restore its group.");
				mVoxelSceneEditor.Select(State, 0);
				mVoxelSceneEditor.CreateGroup(State, "Nested", ["test"], Native ? "outergpu" : "outercpu");
				Draw();
				Check(mVoxelSceneEditor.RenderInstances(Scene).Count == 3 && Scene.Data.Instances.Count == 1, "Nested groups must render their leaves without replacing document instances.");
				
				if (aScreenshots != null)
				{
					State.Thumbnails.GetFileForValidation(aContext.Renderer, Scene.Linked[Scene.AssetId].Asset.Path);
					Capture("voxel-group-" + Native);
				}
				
				Scene.ShowAll = false;
				Scene.BaseHeight = 3 - Scene.Metrics.RoomHeight;
				Draw();
				var Cut = State.Pixels.ToArray();
				Check(mVoxelSceneEditor.SelectionBoxes(Scene).All(a => a.Max.Z <= 3), "Group selection bounds ignored the floor cut.");
				mVoxelSceneEditor.Ungroup(State);
				Draw();
				Check(Cut.SequenceEqual(State.Pixels), "Dissolving a nested group changed clipped rendering or shadows.");
				mVoxelHistory.Step(State);
				Scene.ShowAll = true;
				Scene.BaseHeight = 0;
				Draw();
				mVoxelSceneEditor.TurnSelection(State, 2, 1);
				mVoxelSceneEditor.ReflectSelection(State, true);
				Draw();
				mVoxelSceneEditor.Select(State, -1);
				Draw();
				var Transformed = State.Pixels.ToArray();
				mVoxelSceneEditor.Select(State, 0);
				mVoxelSceneEditor.Ungroup(State);
				mVoxelSceneEditor.Select(State, -1);
				Draw();
				
				Check(
					Scene.Data.Instances.Count == 1 && mVoxelGroups.IsGroup(Scene.Linked[Scene.Data.Assets[Scene.Data.Instances[0].AssetIndex]].Asset.Path)
					&& Transformed.SequenceEqual(State.Pixels),
					"Dissolve must expand one level and retain nested transforms."
				);
				
				mVoxelSceneEditor.Select(State, 0);
				mVoxelSceneEditor.Ungroup(State);
				mVoxelSceneEditor.Select(State, -1);
				Draw();
				Check(Scene.Data.Instances.Count == 3 && Transformed.SequenceEqual(State.Pixels), "Nested rotation/reflection was lost when dissolving into original items.");
				State.ControlDown = State.ShiftDown = false;
				mVoxelAssetDock.Choose(State, Id);
				State.Editor.MousePos = State.Editor.Canvas.Size / 2;
				Check(mVoxelSceneEditor.Drop(State, Id), "An existing group item could not be placed from the item dock.");
				Draw();
				Check(Scene.Data.Instances.Count == 4 && mVoxelSceneEditor.RenderInstances(Scene).Count == 6, "Placed group did not retain one document instance and all its children.");
				mVoxelHistory.Step(State);
				mVoxelSceneEditor.Select(State, -1);
				Draw();
				Check(Transformed.SequenceEqual(State.Pixels), "Undo did not remove a placed group as one item.");
				var Preview = State.Thumbnails.GetFileForValidation(aContext.Renderer, GroupPath);
				Check(!Preview.Empty && Preview.ReadPixelsForValidation().Any(a => a != mVoxelThumbnails.cBackground), "Group preview must render the referenced assets.");
				mVoxelEditorFiles.OpenPath(State, GroupPath);
				Draw();
				Check(State.Scene != null && State.Scene.Data.Instances.Count == 3 && State.File.Path == GroupPath, "Opening a group must use the scene editor.");
				mVoxelEditorFiles.Save(State, aContext, true);
				Draw();
				Set("file-name", "Kopie");
				Set("file-tags", "kopie");
				Invoke("file-save-confirm");
				Check(mVoxelGroups.IsGroup(State.File.Path) && mVoxelAssets.TryParse(State.File.Path!, out var Saved) && Saved.Id != Id && Saved.Tags.Contains("kopie"), "Save As lost the group format, ID or tags.");
				var SavedId = mVoxelAssets.Scan(Folder).Single(a => a.Path == State.File.Path).Id;
				State.File.Name = "Umbenannt";
				State.File.Tags = "test, neu";
				mVoxelEditorFiles.Rename(State);
				Draw();
				Check(mVoxelAssets.TryParse(State.File.Path!, out var Renamed) && Renamed.Id == SavedId && Renamed.Name == "Umbenannt" && Renamed.Tags.Contains("neu"), "Group rename lost its stable ID or tags.");
				mVoxelWorkspace.Show(State, mVoxelWorkspace.tTab.Library);
				Draw();
				var LibraryFolder = State.Library.Folders[State.Library.Directory];
				Check(LibraryFolder.Items.Contains(GroupPath) && !LibraryFolder.Scenes.Contains(GroupPath), "Voxel groups belong in Items, not Scenes.");
				var PreviewBefore = State.Thumbnails.GetFileForValidation(aContext.Renderer, GroupPath).ReadPixelsForValidation().ToArray();
				Source[8, 8, 8] = RGB(0, 4, 0);
				mVoxelSprite.Save(Path.Combine(Folder, "cube_Item[zeta][alpha][test].vxx"), Source);
				State.Thumbnails.Invalidate(Path.Combine(Folder, "cube_Item[zeta][alpha][test].vxx"));
				var PreviewAfter = State.Thumbnails.GetFileForValidation(aContext.Renderer, GroupPath).ReadPixelsForValidation();
				Check(!PreviewBefore.SequenceEqual(PreviewAfter), "Group preview did not invalidate a changed nested source.");
				mVoxelWorkspace.Show(State, mVoxelWorkspace.tTab.Document);
				mVoxelSceneEditor.Reload(State);
				Draw();
				Check(State.Scene!.Linked["cube"].Voxels[8, 8, 8] == RGB(0, 4, 0), "Reload did not refresh group dependencies.");
				
				if (Native)
				{
					using var Transfer = new tWindowState { Editor = mVoxelEditor.Create(V2(720, 640), 1, false), UIRenderer = aContext.Renderer, ShowAssets = false };
					Transfer.File.AssetsDirectory = Folder;
					mVoxelDocuments.Add(Transfer, mVoxelSprite.Create(1), GroupPath, new() { Data = mVoxelEnvironment.Load(GroupPath), NeedsFit = false });
					ToggleRenderer(Transfer);
					for (var I = 0; I < 3; I++) { mVoxelEditorUI.Draw(Transfer, aContext, mUIInput.tSnapshot.Empty); }
					var Gpu = (mGpuResidentRenderer.tRenderer)Transfer.Editor.RenderEnv.Renderer!;
					
					Check(
						Gpu.Statistics.ValidationReadBytes == 0 && Gpu.BufferReadBytes == Gpu.Statistics.PickReadBytes && Gpu.Statistics.MetadataReadBytes == 0
						&& Gpu.BufferCopyBytes == 0 && Gpu.Statistics.VoxelUploadBytes == Source.Length + 1
						&& Transfer.Pixels.Length == 0 && Transfer.Scene!.Linked.Values.All(a => a.Blocks.Count == 0 && a.RenderBlocks.Count == 0),
						"Group production path read GPU metadata/images or created CPU raster/merged voxel data."
					);
				}
				
				var BadPath = Path.Combine(Folder, "loop_Loop.vgrp");
				mVoxelEnvironment.Save(BadPath, new() { Assets = ["loop"], Instances = [new()] });
				mVoxelEditorFiles.OpenPath(State, BadPath);
				Draw();
				Check(State.Scene!.SourceError.Contains("Cyclic", StringComparison.OrdinalIgnoreCase), "Cyclic groups must report a source error without crashing the editor.");
				File.Delete(BadPath);
				
				void Capture(tText Name)
				{
					Directory.CreateDirectory(aScreenshots!);
					SDL.GetCurrentRenderOutputSize(aContext.Renderer, out var W, out var H);
					var Target = SDL.CreateTexture(aContext.Renderer, SDL.PixelFormat.ARGB8888, SDL.TextureAccess.Target, W, H);
					
					try
					{
						SDL.SetRenderTarget(aContext.Renderer, Target);
						SDL.SetRenderScale(aContext.Renderer, aContext.Scale, aContext.Scale);
						Draw();
						var Surface = SDL.RenderReadPixels(aContext.Renderer, null);
						
						try { Check(Surface != IntPtr.Zero && SDL.SaveBMP(Surface, Path.Combine(aScreenshots!, Name + ".bmp")), "Group screenshot failed."); }
						finally { if (Surface != IntPtr.Zero) { SDL.DestroySurface(Surface); } }
					}
					finally { SDL.SetRenderTarget(aContext.Renderer, IntPtr.Zero); SDL.DestroyTexture(Target); }
				}
			}
		}
		finally { Directory.Delete(Folder, true); }
		
		return Checks;
	}
}