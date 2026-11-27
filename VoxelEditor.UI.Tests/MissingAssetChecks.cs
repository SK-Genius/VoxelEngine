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

internal static class MissingAssetChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext, tText? aScreenshots)
	{
		var Checks = 0;
		void Check(tBool Value, tText Message) { if (!Value) { throw new Exception(Message); } Checks++; }
		var Folder = Path.Combine(Path.GetTempPath(), "VoxelMissingAssets-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);
		
		try
		{
			var Source = mVoxelSprite.Create(8);
			Source[1, 2, 3] = RGB(3, 1, 4);
			Source[5, 4, 6] = RGB(2, 4, 1);
			var Item = Path.Combine(Folder, "ok_Replacement[original].vxx");
			mVoxelSprite.Save(Item, Source);
			var SourceBytes = File.ReadAllBytes(Item);
			var Group = Path.Combine(Folder, "pack_Bundle.vgrp");
			mVoxelEnvironment.Save(Group, new() { Assets = ["ok"], Instances = [new()] });
			var GroupBytes = File.ReadAllBytes(Group);
			var Bad = Path.Combine(Folder, "bad_Cyclic.vgrp");
			mVoxelEnvironment.Save(Bad, new() { Assets = ["bad"], Instances = [new()] });
			SDL.SetWindowSize(aContext.Window, 1280, 800);

			foreach (var Native in new[] { false, true })
			{
				Console.WriteLine("Missing asset repair: " + (Native ? "GPU" : "Software"));
				using var State = new tWindowState { ActiveDocument = -1, Editor = mVoxelEditor.Create(V2(720, 640), 1), UIRenderer = aContext.Renderer, ShowAssets = false };
				State.File.AssetsDirectory = State.Settings.Folder = Folder;
				
				var Data = new mVoxelEnvironment.tEnvironment {
					Assets = ["lost", "other", "ok"],
					Instances = [
						new() { Position = [-60, -20, 4], Rotation = 1, Tilt = 2, MirrorX = true, CustomColor1 = 37, CustomColor2 = 57, PartColors = new() { ["ok@0/1"] = 23 } },
						new() { Position = [50, 10, 4], MirrorY = true },
						new() { AssetIndex = 1, Position = [0, 60, 6] },
						new() { AssetIndex = 2, Position = [0, -40, 4] }
					]
				};
				
				mVoxelDocuments.Add(State, mVoxelSprite.Create(1), null, new() { Data = Data });
				if (Native) { ToggleRenderer(State); }
				void Draw() => mVoxelEditorUI.Draw(State, aContext, mUIInput.tSnapshot.Empty);
				void Invoke(tText Id) { aContext.QueueUIAutomationRequest(new(new(Id), mUIAutomationShared.tAction.Invoke, null)); Draw(); Draw(); }
				void Set(tText Id, tText Text) { aContext.QueueUIAutomationRequest(new(new(Id), mUIAutomationShared.tAction.SetValue, Text)); Draw(); Draw(); }
				void Key(SDL.Keycode Key) { var E = new SDL.Event { Type = (tNat32)SDL.EventType.KeyDown }; E.Key.Key = Key; State.Events.Enqueue(E); Draw(); }
				Draw();
				Draw();
				var Scene = State.Scene!;
				var Original = mVoxelEnvironmentJNI.Format(Scene.Data);
				Check(mVoxelMissingAssets.Markers(Scene).Count() == 3, "Missing instances disappeared or healthy objects received placeholders.");
				var Overlay = mVoxelMissingAssets.Overlay(State).OfType<mUICommands.tDrawGroup>().ToArray();
				Check(Overlay.Length == 3 && Overlay.All(G => G.Items.OfType<mUICommands.tFillRect>().Any(R => R.Color == new tUIColor(255, 210, 40))), "Missing objects do not show yellow warning triangles.");
				var Marker = mVoxelMissingAssets.Markers(Scene).First();
				var P = mVoxelMissingAssets.Project(State, Marker.Center);
				Check(P.X >= 0 && P.Y >= 0 && P.X < State.ViewportSize.X && P.Y < State.ViewportSize.Y && mVoxelMissingAssets.Hit(State, P.X, P.Y) == 0, "A missing object's warning is outside the fitted view or cannot be picked.");
				Capture("missing-assets-" + (Native ? "gpu" : "software"));

				Click(0);
				Check(State.File.Dialog == mVoxelEditorFiles.tDialog.Open && State.File.MissingInstance == 0 && !State.File.MissingAll && State.History.Index == 0, "Clicking a placeholder must open repair for that one object without adding history.");
				var Cancel = aContext.State.ElementRectsPrev[new("file-cancel")];
				SDL.GetCurrentRenderOutputSize(aContext.Renderer, out _, out var Height);
				Check(Cancel.Pos.Y + Cancel.Size.Y <= Height / aContext.Scale, "The replacement picker clipped its Cancel button below the window.");
				Capture("missing-asset-picker-" + (Native ? "gpu" : "software"));
				Key(SDL.Keycode.Escape);
				Check(State.File.Dialog == mVoxelEditorFiles.tDialog.None && Original == mVoxelEnvironmentJNI.Format(Scene.Data) && !State.History.CanUndo, "Canceling repair changed document contents or history.");
				Click(0);
				Set("file-name", Path.GetFileName(Bad));
				Invoke("file-open-confirm");
				Check(State.File.Error.Contains("Cyclic", StringComparison.OrdinalIgnoreCase) && Original == mVoxelEnvironmentJNI.Format(Scene.Data) && Scene.AssetId == "lost" && !State.History.CanUndo, "An invalid replacement was partially applied.");
				Set("file-name", Path.GetFileName(Item));
				Invoke("file-open-confirm");
				Check(State.File.Dialog == mVoxelEditorFiles.tDialog.None && Id(0) == "ok" && Id(1) == "lost" && Id(2) == "other" && mVoxelMissingAssets.Markers(Scene).Count() == 2 && State.History.Index == 1, "Replacing one missing instance changed other instances or failed to create one undo step.");
				var Replaced = Scene.Data.Instances[0];
				Check(Replaced.Position.SequenceEqual(new[] { -60, -20, 4 }) && Replaced.Rotation == 1 && Replaced.Tilt == 2 && Replaced.MirrorX && Replaced.CustomColor1 == 37 && Replaced.CustomColor2 == 57 && Replaced.PartColors!["ok@0/1"] == 23, "Replacement discarded transforms or instance colors.");
				mVoxelHistory.Step(State);
				Draw();
				Check(mVoxelEnvironmentJNI.Format(Scene.Data) == Original && mVoxelMissingAssets.Markers(Scene).Count() == 3, "Undo did not restore the missing reference.");
				mVoxelHistory.Step(State, true);
				Draw();
				Check(Id(0) == "ok" && Id(1) == "lost", "Redo did not restore the chosen replacement.");
				mVoxelHistory.Step(State);
				Draw();
				Click(0);
				Invoke("missing-scope-all");
				Check(mVoxelMissingAssets.Targets(State).SequenceEqual(new[] { 0, 1 }), "All matching must refer only to instances with the same missing ID.");
				Set("file-name", Path.GetFileName(Group));
				Invoke("file-open-confirm");
				Check(Id(0) == "pack" && Id(1) == "pack" && Id(2) == "other" && Id(3) == "ok" && !Scene.Data.Assets.Contains("lost") && State.History.Index == 1, "Bulk replacement changed unrelated types or retained an unused broken reference.");
				Click(2);
				Invoke("missing-remove");
				Check(Scene.Data.Instances.Count == 3 && !Scene.Data.Assets.Contains("other") && mVoxelMissingAssets.Markers(Scene).Count() == 0 && State.History.Index == 2, "Removing a placeholder failed to delete its instance and unused reference.");
				var Saved = Path.Combine(Folder, "Repaired-" + Native + ".venv");
				mVoxelEnvironment.Save(Saved, Scene.Data);
				Check(mVoxelEnvironmentJNI.Format(mVoxelEnvironment.Load(Saved)) == mVoxelEnvironmentJNI.Format(Scene.Data), "A repaired scene did not survive saving and reloading.");
				mVoxelHistory.Step(State);
				mVoxelHistory.Step(State);
				Draw();
				Click(0);
				Invoke("missing-scope-all");
				Invoke("missing-remove");
				Check(Scene.Data.Instances.Count == 2 && !Scene.Data.Assets.Contains("lost") && Scene.Data.Assets[Scene.Data.Instances[0].AssetIndex] == "other" && Scene.Data.Assets[Scene.Data.Instances[1].AssetIndex] == "ok", "Removing all matching placeholders damaged other objects or their asset indices.");
				mVoxelHistory.Step(State);
				Draw();
				Check(Original == mVoxelEnvironmentJNI.Format(Scene.Data), "Undo did not restore a bulk removal.");
				Scene.ShowAll = false;
				Scene.BaseHeight = -100;
				Check(!mVoxelMissingAssets.Markers(Scene).Any(), "Warnings above the height cut remained visible or pickable.");
				Scene.ShowAll = true;
				Draw();
				Draw();
				
				if (Native)
				{
					var Gpu = (mGpuResidentRenderer.tRenderer)State.Editor.RenderEnv.Renderer!;
					Check(Gpu.Statistics.MetadataReadBytes == 0 && Gpu.Statistics.ValidationReadBytes == 0 && Gpu.BufferCopyBytes == 0 && Gpu.BufferReadBytes == Gpu.Statistics.PickReadBytes, "Missing object warnings or repairs performed forbidden GPU transfers.");
					Check(State.Pixels.Length == 0 && State.Editor.Canvas.Color.Length == 0, "Missing object warnings created a CPU image for the GPU path.");
				}
				
				Check(File.ReadAllBytes(Item).SequenceEqual(SourceBytes) && File.ReadAllBytes(Group).SequenceEqual(GroupBytes), "Repair changed source assets or group files.");

				using var OnlyMissing = new tWindowState { ActiveDocument = -1, Editor = mVoxelEditor.Create(V2(720, 640), 1), UIRenderer = aContext.Renderer, ShowAssets = false };
				OnlyMissing.File.AssetsDirectory = OnlyMissing.Settings.Folder = Folder;
				mVoxelDocuments.Add(OnlyMissing, mVoxelSprite.Create(1), null, new() { Data = new() { Assets = ["absent"], Instances = [new() { Position = [20000, -10000, 800] }] } });
				if (Native) { ToggleRenderer(OnlyMissing); }
				mVoxelEditorUI.Draw(OnlyMissing, aContext, mUIInput.tSnapshot.Empty);
				var Center = mVoxelMissingAssets.Project(OnlyMissing, mVoxelMissingAssets.Markers(OnlyMissing.Scene!).Single().Center);
				Check(Center.X >= 0 && Center.X < OnlyMissing.ViewportSize.X && Center.Y >= 0 && Center.Y < OnlyMissing.ViewportSize.Y, "A scene containing only distant missing objects cannot fit its warnings.");

				using var Deleted = new tWindowState { ActiveDocument = -1, Editor = mVoxelEditor.Create(V2(720, 640), 1), UIRenderer = aContext.Renderer, ShowAssets = false };
				Deleted.File.AssetsDirectory = Deleted.Settings.Folder = Folder;
				mVoxelDocuments.Add(Deleted, mVoxelSprite.Create(1), null, new() { Data = new() { Assets = ["ok"], Instances = [new() { Position = [200, 200, 20] }] } });
				if (Native) { ToggleRenderer(Deleted); }
				mVoxelEditorUI.Draw(Deleted, aContext, mUIInput.tSnapshot.Empty);
				var Bounds = mVoxelSceneEditor.Bounds(Deleted.Scene!);
				File.Delete(Item);
				
				try
				{
					mVoxelSceneEditor.Reload(Deleted);
					Check(mVoxelMissingAssets.Markers(Deleted.Scene!).Single().Center == (Bounds.Min + Bounds.Max) / 2, "A deleted model's placeholder lost its last known geometric center.");
				}
				finally { File.WriteAllBytes(Item, SourceBytes); }

				tText Id(tInt32 Index) => Scene.Data.Assets[Scene.Data.Instances[Index].AssetIndex];
				
				void Click(tInt32 Index)
				{
					var Marker = mVoxelMissingAssets.Markers(Scene).Single(M => M.Instance == Index);
					var Point = mVoxelMissingAssets.Project(State, Marker.Center);
					SDL.RenderCoordinatesToWindow(aContext.Renderer, cSidebarWidth + Point.X, cTabHeight + Point.Y, out var X, out var Y);
					
					foreach (var Type in new[] { SDL.EventType.MouseButtonDown, SDL.EventType.MouseButtonUp })
					{
						var E = new SDL.Event { Type = (tNat32)Type };
						E.Button.WindowID = SDL.GetWindowID(aContext.Window);
						E.Button.Button = 1;
						E.Button.Clicks = 1;
						E.Button.X = X;
						E.Button.Y = Y;
						State.Events.Enqueue(E);
						Draw();
					}
					
					Draw();
				}
				
				void Capture(tText Name)
				{
					if (aScreenshots == null) { return; }
					Directory.CreateDirectory(aScreenshots);
					SDL.GetCurrentRenderOutputSize(aContext.Renderer, out var W, out var H);
					var Target = SDL.CreateTexture(aContext.Renderer, SDL.PixelFormat.ARGB8888, SDL.TextureAccess.Target, W, H);
					
					try
					{
						if (Target == IntPtr.Zero || !SDL.SetRenderTarget(aContext.Renderer, Target)) { throw new Exception(SDL.GetError()); }
						SDL.SetRenderScale(aContext.Renderer, aContext.Scale, aContext.Scale);
						Draw();
						var Surface = SDL.RenderReadPixels(aContext.Renderer, null);
						
						try { Check(Surface != IntPtr.Zero && SDL.SaveBMP(Surface, Path.Combine(aScreenshots, Name + ".bmp")), "Missing object screenshot failed."); }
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