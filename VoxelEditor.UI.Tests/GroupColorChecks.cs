using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mV3;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class GroupColorChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext, tText? aScreenshots)
	{
		var Checks = 0;
		var Folder = Path.Combine(Path.GetTempPath(), "VoxelGroupColorUI-" + Guid.NewGuid().ToString("N"));
		var Expected = new Dictionary<tText, tInt32[]>();
		var ExpectedColors = new Dictionary<tText, tNat8[]>();
		Directory.CreateDirectory(Folder);
		
		try
		{
			var A = mVoxelSprite.Create(16);
			var B = mVoxelSprite.Create(16);
			
			for (var Z = 1; Z < 7; Z++)
			for (var Y = 1; Y < 7; Y++)
			for (var X = 1; X < 7; X++) { A[X, Y, Z] = new() { Value = X < 4 ? cCustomColor1 : cCustomColor2 }; B[X, Y, Z] = new() { Value = cCustomColor1 }; }
			
			CustomColors(A).First = RGB(1, 2, 1);
			CustomColors(A).Second = RGB(0, 1, 3);
			CustomColors(B).First = RGB(3, 2, 0);
			mVoxelSprite.Save(Path.Combine(Folder, "a_Haare.vxx"), A);
			mVoxelSprite.Save(Path.Combine(Folder, "b_Hut.vxx"), B);
			mVoxelEnvironment.Save(Path.Combine(Folder, "head_Kopf.vgrp"), new() { Assets = ["a"], Instances = [new() { CustomColor1 = RGB(2, 1, 0).Value }, new() { Position = [10, 0, 0] }] });
			mVoxelEnvironment.Save(Path.Combine(Folder, "figure_Figur.vgrp"), new() { Assets = ["head", "b"], Instances = [new(), new() { Position = [0, 14, 0], PartColors = new() { ["a@0/1"] = RGB(0, 4, 0).Value } }, new() { AssetIndex = 1, Position = [-10, 5, 0] }] });
			var OriginalBytes = File.ReadAllBytes(Path.Combine(Folder, "a_Haare.vxx"));
			
			foreach (var Native in new[] { false, true })
			foreach (var GroupDocument in new[] { false, true })
			{
				Console.WriteLine("Recursive group colors: " + (Native ? "GPU" : "Software") + "/" + (GroupDocument ? "Group" : "Scene"));
				var Data = new mVoxelEnvironment.tEnvironment { Assets = ["figure"], Instances = [new()] };
				var DocPath = Path.Combine(Folder, "edit_Farben" + (GroupDocument ? ".vgrp" : ".venv"));
				mVoxelEnvironment.Save(DocPath, Data);
				using var State = new tWindowState { ActiveDocument = -1, Editor = mVoxelEditor.Create(V2(720, 640), 1), UIRenderer = aContext.Renderer };
				State.File.AssetsDirectory = State.Settings.Folder = Folder;
				mVoxelDocuments.Add(State, mVoxelSprite.Create(1), DocPath, new() { Data = Data, NeedsFit = false, Center = V3(8, 8, 3), Zoom = 2 });
				State.Scene!.ShadowMode = tShadowMode.Off;
				State.Editor.MousePos = V2(-1);
				State.Dock.Inspector = true;
				if (Native) { ToggleRenderer(State); }
				var Scene = State.Scene;
				var Node = Scene.GroupLibrary!.Nodes["figure"];
				var Key = "head@0/a@0/1";
				var Id = "item-part-" + Key.Replace('/', '-');
				mVoxelGroups.tColorSlot[] Slots() => mVoxelGroups.ColorSlots(Scene.GroupLibrary, Node, Scene.Data.Instances[0]);
				void Draw() { mVoxelEditorUI.Draw(State, aContext, mUIInput.tSnapshot.Empty); NativeCapture.Read(State); }
				void Invoke(tText Control) { aContext.QueueUIAutomationRequest(new(new(Control), mUIAutomationShared.tAction.Invoke, null)); Draw(); Draw(); }
				
				void Compare(tText Name)
				{
					mVoxelSceneEditor.Select(State, -1);
					Draw();
					var Frame = State.Pixels.ToArray();
					var Stamp = GroupDocument + "/" + Name;
					
					if (!Native) { Expected[Stamp] = Frame; ExpectedColors[Stamp] = State.Editor.Canvas.Color.Cast<tColor>().Select(C => C.Value).ToArray(); }
					else
					{
						// Ground-grid drawing belongs to the scene background. Compare the
						// entire voxel mask and palette, then all shaded geometry pixels.
						Check(State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer && ExpectedColors[Stamp].SequenceEqual(State.Editor.Canvas.Color.Cast<tColor>().Select(C => C.Value)) && Enumerable.Range(0, Frame.Length).All(I => State.Editor.Canvas.Color[I % State.Editor.Canvas.Size.X, I / State.Editor.Canvas.Size.X].IsEmpty() || Expected[Stamp][I] == Frame[I]), "Recursive group colors differ between software and GPU: " + Stamp);
					}
					
					mVoxelSceneEditor.Select(State, 0);
					Draw();
				}
				
				Draw();
				mVoxelSceneEditor.Select(State, 0);
				Draw();
				Check(Slots().Length == 9 && aContext.State.ElementRectsPrev.ContainsKey(new(Id + "-reset")), "The group inspector did not expose all recursive custom colors.");
				Invoke(Id + "-reset");
				Check(State.History.Index == 0 && Slots().All(S => !S.Overridden), "Choosing an already active Default changed document history.");
				Compare("default");
				Invoke(Id + "-choose");
				Invoke(Id + "-0-4");
				Check(Scene.Data.Instances[0].PartColors?[Key] == RGB(4, 1, 0).Value && State.History.Index == 1, "A recursive palette control did not create a specific override and undo step.");
				Check(Slots().Single(S => S.Key == "head@1/a@0/1").Value == RGB(0, 4, 0) && Slots().Single(S => S.Key == "head@0/a@1/1").Value == RGB(1, 2, 1), "Editing one repeated part changed its sibling defaults.");
				Compare("override");
				mVoxelHistory.Step(State);
				Draw();
				Check(Scene.Data.Instances[0].PartColors == null, "Undo retained the part-color override.");
				mVoxelHistory.Step(State, true);
				Draw();
				Check(Scene.Data.Instances[0].PartColors?[Key] == RGB(4, 1, 0).Value, "Redo lost recursive part colors.");
				Invoke(Id + "-reset");
				Check(Scene.Data.Instances[0].PartColors == null && Slots().Single(S => S.Key == Key).Value == RGB(2, 1, 0), "Default did not restore the nested part's own override.");
				Compare("reset");
				Invoke(Id + "-0-4");
				mVoxelEditorFiles.Save(State, aContext);
				Check(mVoxelEnvironment.Load(DocPath).Instances[0].PartColors?[Key] == RGB(4, 1, 0).Value, "Saving a scene/group lost its recursive color map.");
				mVoxelSceneEditor.Duplicate(State);
				Draw();
				Check(Scene.Data.Instances.Count == 2 && mVoxelGroups.SamePartColors(Scene.Data.Instances[0], Scene.Data.Instances[1]) && !ReferenceEquals(Scene.Data.Instances[0].PartColors, Scene.Data.Instances[1].PartColors), "Duplicating a group lost or aliased its color overrides.");
				mVoxelHistory.Step(State);
				Draw();
				mVoxelSceneEditor.Select(State, -1);
				Draw();
				var Before = State.Pixels.ToArray();
				mVoxelSceneEditor.Select(State, 0);
				mVoxelSceneEditor.Ungroup(State);
				mVoxelSceneEditor.Select(State, -1);
				Draw();
				Check(Scene.Data.Instances.Count == 3 && Before.SequenceEqual(State.Pixels), "Ungrouping changed recursive colors or their rendered result.");
				mVoxelHistory.Step(State);
				mVoxelSceneEditor.Select(State, 0);
				Draw();
				Check(File.ReadAllBytes(Path.Combine(Folder, "a_Haare.vxx")).SequenceEqual(OriginalBytes), "Instance colors modified the source voxels.");
				
				if (Native && GroupDocument && aScreenshots != null)
				{
					var ColorRect = aContext.State.ElementRectsPrev[new(Id + "-reset")];
					var InspectorRect = aContext.State.ElementRectsPrev[new("selected-object")];
					State.InspectorScroll = Math.Clamp(State.InspectorScroll + ColorRect.Pos.Y - InspectorRect.Pos.Y - 125, 0, State.InspectorScrollMax);
					Draw();
					Directory.CreateDirectory(aScreenshots);
					SDL.GetCurrentRenderOutputSize(aContext.Renderer, out var W, out var H);
					var Target = SDL.CreateTexture(aContext.Renderer, SDL.PixelFormat.ARGB8888, SDL.TextureAccess.Target, W, H);
					
					try
					{
						if (Target == IntPtr.Zero || !SDL.SetRenderTarget(aContext.Renderer, Target)) { throw new Exception(SDL.GetError()); }
						SDL.SetRenderScale(aContext.Renderer, aContext.Scale, aContext.Scale);
						Draw();
						var Surface = SDL.RenderReadPixels(aContext.Renderer, null);
						
						try { if (Surface == IntPtr.Zero || !SDL.SaveBMP(Surface, Path.Combine(aScreenshots, "recursive-group-colors.bmp"))) { throw new Exception(SDL.GetError()); } }
						finally { if (Surface != IntPtr.Zero) { SDL.DestroySurface(Surface); } }
					}
					finally { SDL.SetRenderTarget(aContext.Renderer, IntPtr.Zero); SDL.DestroyTexture(Target); }
				}
			}
			
			using var Production = new tWindowState { ActiveDocument = -1, Editor = mVoxelEditor.Create(V2(720, 640), 1), UIRenderer = aContext.Renderer };
			Production.File.AssetsDirectory = Production.Settings.Folder = Folder;
			mVoxelDocuments.Add(Production, mVoxelSprite.Create(1), null, new() { Data = new() { Assets = ["figure"], Instances = [new()] }, NeedsFit = false, Zoom = 2 });
			ToggleRenderer(Production);
			void ProductionDraw() => mVoxelEditorUI.Draw(Production, aContext, mUIInput.tSnapshot.Empty);
			ProductionDraw();
			var Gpu = (mGpuResidentRenderer.tRenderer)Production.Editor.RenderEnv.Renderer!;
			var Uploads = Gpu.Statistics.VoxelUploadBytes;
			var ProductionScene = Production.Scene!;
			mVoxelGroups.SetColor(ProductionScene.GroupLibrary!, ProductionScene.GroupLibrary!.Nodes["figure"], ProductionScene.Data.Instances[0], "head@0/a@0/1", RGB(4, 0, 4).Value);
			ProductionDraw();
			ProductionDraw();
			Check(Gpu.Statistics.VoxelUploadBytes == Uploads && Gpu.Statistics.MetadataReadBytes == 0 && Gpu.Statistics.ValidationReadBytes == 0 && Gpu.BufferReadBytes == Gpu.Statistics.PickReadBytes && Gpu.BufferCopyBytes == 0, "Normal recursive color rendering reuploaded derived voxels or performed forbidden GPU transfers.");
			Check(Production.Pixels.Length == 0 && Production.Editor.Canvas.Color.Length == 0, "The GPU group color path constructed CPU image buffers.");
		}
		finally { Directory.Delete(Folder, true); }
		
		return Checks;
		void Check(tBool Value, tText Message) { if (!Value) { throw new Exception(Message); } Checks++; }
	}
}