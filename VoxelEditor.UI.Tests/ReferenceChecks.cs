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

internal static class ReferenceChecks
{
	internal static tInt32 Reported(mUIContext.tUIContext aContext, tText aReport, tText? aScreenshots)
	{
		var Folder = Path.Combine(aReport, "documents", "000");
		var Index = mVoxelAssets.Index(Folder);
		var Library = new mVoxelGroups.tLibrary(Index);
		var Root = Library.Load("m377");
		var Leaves = Library.Expand(Root.Group!).ToArray();
		var Hair = Leaves.First(L => L.Id?.StartsWith("pp-hair-", StringComparison.Ordinal) == true);
		var Head = Leaves.First(L => L.Id?.StartsWith("pp-head-", StringComparison.Ordinal) == true);
		var Model = Library.Nodes[Hair.Id!];
		tV3 Position(mVoxelEnvironment.tInstance I) => V3(I.Position[0], I.Position[1], I.Position[2]);
		tInt32[]? Software = null;
		var Checks = 0;
		SDL.SetWindowSize(aContext.Window, 1800, 1100);
		
		foreach (var Native in new[] { false, true })
		{
			using var State = new tWindowState { ActiveDocument = -1, Editor = mVoxelEditor.Create(V2(720, 640), 1), UIRenderer = aContext.Renderer };
			State.File.AssetsDirectory = State.Settings.Folder = Folder;
			mVoxelDocuments.Add(State, CloneVoxels(Model.Voxels!), Model.Asset.Path);
			State.Editor.Shadow.Mode = tShadowMode.Off;
			State.Editor.MousePos = V2(-1);
			State.Editor.EditMode = mVoxelEditor.tEditMode.Pick;
			State.Editor.ZoomMode = mVoxelZoom.tZoomMode.Voxel;
			State.Editor.RenderEnv._SetScale(6)._Update();
			State.Settings.DepthOutlines = true;
			if (Native) { ToggleRenderer(State); }
			mVoxelReferencesView.Open(State);
			var Session = State.References.Session;
			var Reference = Session.Add(Index[Head.Id!].Path, Model.Asset.Edge);
			Session.Translate(Position(Head.Item) - Position(Hair.Item));
			Session.SetAlpha(50);
			
			foreach (var Part in Root.Group!.Instances.Where(I => Root.Group.Assets[I.AssetIndex].StartsWith("pp-rumpf-", StringComparison.Ordinal) || Root.Group.Assets[I.AssetIndex].StartsWith("pp-beine-", StringComparison.Ordinal)))
			{
				Session.Add(Index[Root.Group.Assets[Part.AssetIndex]].Path, Model.Asset.Edge);
				Session.Translate(Position(Part) - Position(Hair.Item));
				Session.SetAlpha(25);
			}
			
			Session.Select(Reference.Id);
			mVoxelReferencesView.Sync(State);
			State.References.ShowList = true;
			void Draw() { mVoxelEditorUI.Draw(State, aContext, mUIInput.tSnapshot.Empty); NativeCapture.Read(State); }
			Draw();
			mVoxelNavigation.Frame(State, true);
			mVoxelZoomUI.SetSceneScale(State, 3);
			Draw();
			
			if (!Native) { Software = State.Pixels.ToArray(); }
			else
			{
				if (State.Editor.RenderEnv.Renderer is not mGpuResidentRenderer.tRenderer || !Software!.SequenceEqual(State.Pixels)) { throw new Exception("Reported hair/head reference rendering differs between software and GPU."); }
				Checks++;
				if (aScreenshots != null) { Screenshot("voxel-references"); }
				mVoxelQuadView.Toggle(State);
				Draw();
				if (aScreenshots != null) { Screenshot("voxel-references-four-views"); }
			}
			
			void Screenshot(tText Name)
			{
				Directory.CreateDirectory(aScreenshots!);
				SDL.GetCurrentRenderOutputSize(aContext.Renderer, out var W, out var H);
				var Target = SDL.CreateTexture(aContext.Renderer, SDL.PixelFormat.ARGB8888, SDL.TextureAccess.Target, W, H);
				
				try
				{
					if (Target == IntPtr.Zero || !SDL.SetRenderTarget(aContext.Renderer, Target)) { throw new Exception(SDL.GetError()); }
					SDL.SetRenderScale(aContext.Renderer, aContext.Scale, aContext.Scale);
					Draw();
					var Surface = SDL.RenderReadPixels(aContext.Renderer, null);
					
					try { if (Surface == IntPtr.Zero || !SDL.SaveBMP(Surface, Path.Combine(aScreenshots!, Name + ".bmp"))) { throw new Exception(SDL.GetError()); } }
					finally { if (Surface != IntPtr.Zero) { SDL.DestroySurface(Surface); } }
				}
				finally { SDL.SetRenderTarget(aContext.Renderer, IntPtr.Zero); SDL.DestroyTexture(Target); }
			}
		}
		
		return Checks;
	}

	internal static tInt32 Run(mUIContext.tUIContext aContext, tText? aScreenshots)
	{
		var Checks = 0;
		var Expected = new Dictionary<tText, tInt32[]>();
		var Folder = Path.Combine(Path.GetTempPath(), "VoxelReferenceUI-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);
		
		try
		{
			var Source = mVoxelSprite.Create(16);
			var Other = mVoxelSprite.Create(16);
			
			for (var Z = 2; Z < 7; Z++)
			for (var Y = 2; Y < 7; Y++)
			for (var X = 2; X < 7; X++) { Source[X, Y, Z] = RGB(1, 4, 1); Other[X, Y, Z] = RGB(4, 1, 1); }
			
			var Item = Path.Combine(Folder, "edit_Haare.vxx");
			var ReferencePath = Path.Combine(Folder, "ref_Kopf.vxx");
			var GroupPath = Path.Combine(Folder, "grp_Kopfgruppe.vgrp");
			mVoxelSprite.Save(Item, Source);
			mVoxelSprite.Save(ReferencePath, Other);
			mVoxelEnvironment.Save(GroupPath, new() { Assets = ["ref"], Instances = [new() { AssetIndex = 0, Position = [0, 0, 0] }] });
			var SourceBytes = File.ReadAllBytes(ReferencePath);
			
			foreach (var Native in new[] { false, true })
			{
				Console.WriteLine("Voxel references: " + (Native ? "GPU" : "Software"));
				using var State = new tWindowState { ActiveDocument = -1, Editor = mVoxelEditor.Create(V2(720, 640), 1), UIRenderer = aContext.Renderer };
				State.File.AssetsDirectory = State.Settings.Folder = Folder;
				mVoxelDocuments.Add(State, CloneVoxels(Source), Item);
				State.Editor.Shadow.Mode = tShadowMode.Off;
				State.Editor.MousePos = V2(-1);
				State.Editor.EditMode = mVoxelEditor.tEditMode.Pick;
				if (Native) { ToggleRenderer(State); }
				void Draw(tBool Capture = true) { mVoxelEditorUI.Draw(State, aContext, mUIInput.tSnapshot.Empty); if (Capture) { NativeCapture.Read(State); } }
				void Invoke(tText Id) { aContext.QueueUIAutomationRequest(new(new(Id), mUIAutomationShared.tAction.Invoke, null)); Draw(); Draw(); }
				
				void Key(SDL.Keycode Code, SDL.Keymod Mod = SDL.Keymod.None, tUIId? Focus = null)
				{
					var E = new SDL.Event { Type = (tNat32)SDL.EventType.KeyDown };
					E.Key.Key = Code;
					E.Key.Mod = Mod;
					State.Events.Enqueue(E);
					ProcessInput(State, aContext, State.ViewportSize, Focus);
					Draw();
				}
				
				void Compare(tText Id)
				{
					State.Mouse = null;
					State.Editor.MousePos = V2(-1);
					Draw();
					
					if (!Native) { Expected[Id] = State.Pixels.ToArray(); }
					else { Check(State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer && State.RendererError.Length == 0, "Reference GPU path fell back: " + State.RendererError); Check(Expected[Id].SequenceEqual(State.Pixels), "Reference software/GPU pixels differ: " + Id + " / " + Expected[Id].Zip(State.Pixels).Count(P => P.First != P.Second)); }
				}
				
				Draw();
				Key(SDL.Keycode.F, SDL.Keymod.Ctrl);
				Check(State.WorkspaceTab == mVoxelWorkspace.tTab.Document && mVoxelAssetDock.Visible(State) && State.Documents.Count == 1 && aContext.State.ElementRectsPrev.ContainsKey(new("dock-filter")), "Ctrl+F did not open reference items in the voxel document.");
				Draw();
				State.Dock.Query = "Kopf";
				Draw();
				var Rect = aContext.State.ElementRectsPrev[new("dock-item-ref")];
				var To = CanvasInput.At(aContext, State, State.Editor.Canvas.Size / 2);
				
				void Button(tBool Down, tReal32 X, tReal32 Y)
				{
					SDL.RenderCoordinatesToWindow(aContext.Renderer, X, Y, out var WX, out var WY);
					var E = new SDL.Event { Type = (tNat32)(Down ? SDL.EventType.MouseButtonDown : SDL.EventType.MouseButtonUp) };
					E.Button.Button = 1;
					E.Button.Clicks = 1;
					E.Button.X = WX;
					E.Button.Y = WY;
					State.Events.Enqueue(E);
					Draw();
				}
				
				Button(true, Rect.Pos.X + 20, Rect.Pos.Y + 20);
				SDL.RenderCoordinatesToWindow(aContext.Renderer, To.X, To.Y, out var MX, out var MY);
				var Motion = new SDL.Event { Type = (tNat32)SDL.EventType.MouseMotion };
				Motion.Motion.X = MX;
				Motion.Motion.Y = MY;
				State.Events.Enqueue(Motion);
				Draw();
				Button(false, To.X, To.Y);
				Check(State.References.Session.Items.Count == 1 && State.References.ShowList && State.Documents.Count == 1, "Dragging an item did not add a reference to the active voxel editor.");
				var Ref = State.References.Session.Items.Single();
				var Session = State.References.Session;
				Session.Translate(V3(2, 0, 2));
				mVoxelReferencesView.Sync(State);
				State.ControlDown = false;
				tInt16[]? OriginalDepth = null;
				
				foreach (var Alpha in new[] { 0, 25, 50, 100 })
				{
					Invoke("reference-alpha-" + Alpha);
					Check(Ref.Alpha == Alpha, "Reference alpha button failed.");
					Compare("alpha" + Alpha);
					
					if (Alpha == 0) { OriginalDepth = State.Editor.Canvas.Deep.Cast<tInt16>().ToArray(); }
					else { Check(OriginalDepth!.SequenceEqual(State.Editor.Canvas.Deep.Cast<tInt16>()), "Reference alpha changed editable depth/picking."); }
				}
				
				var ReferenceOnly = Enumerable.Range(0, State.Pixels.Length).First(I => State.Editor.Canvas.Color[I % State.Editor.Canvas.Size.X, I / State.Editor.Canvas.Size.X].IsEmpty() && State.Pixels[I] != -1);
				var Pick = State.Editor.RenderEnv.GetPixel(State.Editor.Canvas, V2(ReferenceOnly % State.Editor.Canvas.Size.X, ReferenceOnly / State.Editor.Canvas.Size.X));
				Check(Pick.Depth == tInt16.MaxValue && Pick.Color.IsEmpty(), "A reference-only pixel was pickable as an editable voxel.");
				var Surface = Enumerable.Range(0, State.Pixels.Length).First(I => !State.Editor.Canvas.Color[I % State.Editor.Canvas.Size.X, I / State.Editor.Canvas.Size.X].IsEmpty());
				State.Editor.MousePos = V2(Surface % State.Editor.Canvas.Size.X, Surface / State.Editor.Canvas.Size.X);
				State.Editor.EditMode = mVoxelEditor.tEditMode.Build;
				Session.SetAlpha(0);
				Draw();
				var ToolPreview = State.Pixels.ToArray();
				Session.Translate(V3(1000, 0, 0));
				Session.SetAlpha(100);
				Draw();
				Check(ToolPreview.SequenceEqual(State.Pixels), "Reference compositing changed the tool preview when the reference was outside the view: " + ToolPreview.Zip(State.Pixels).Count(P => P.First != P.Second) + " pixels; " + tText.Join(",", ToolPreview.Zip(State.Pixels).Where(P => P.First != P.Second).Take(4).Select(P => P.First.ToString("x8") + "/" + P.Second.ToString("x8"))));
				Session.Translate(V3(-1000, 0, 0));
				State.Editor.EditMode = mVoxelEditor.tEditMode.Pick;
				State.Editor.MousePos = V2(-1);
				Session.Translate(V3(0, 0, -5));
				Compare("behind");
				Session.Rotate(0, 1);
				Session.Mirror(2);
				Compare("rotated");
				var Count = Source.Cast<tColor>().Count(C => !C.IsEmpty());
				mVoxelSelection.SelectAll(State);
				Compare("selection");
				Check(mVoxelSelection.Model(State).SelectedCount == Count, "Reference voxels entered the editable selection.");
				mVoxelSelection.Release(State);
				Invoke("dock-items");
				mVoxelAssetDock.Choose(State, "grp");
				Invoke("reference-add");
				Check(Session.Items.Count == 2 && Session.Items[1].Asset.IsGroup, "Group items could not be added as references.");
				Invoke("reference-select-multiple");
				Invoke("reference-item-" + Ref.Id);
				State.ControlDown = false;
				Check(Session.Selection.Count == 2, "Reference list did not support the visible Multiple selection mode.");
				var Before = Session.Items.Select(R => R.Position).ToArray();
				State.References.X = (Before[0].X + 1).ToString();
				State.References.Y = Before[0].Y.ToString();
				State.References.Z = Before[0].Z.ToString();
				Key(SDL.Keycode.Return, Focus: new("reference-x"));
				Check(Session.Items.Select((R, I) => R.Position == Before[I] + V3(1, 0, 0)).All(V => V), "Reference position inputs did not move the selected items together.");
				var BeforeRotate = Ref.Orientation;
				Invoke("reference-rotate-2-plus");
				Check(Ref.Orientation != BeforeRotate, "Reference rotate button failed.");
				Compare("multiple");
				mVoxelQuadView.Toggle(State);
				Draw();
				for (var I = 0; I < 4; I++) { mVoxelQuadView.Activate(State, I); Compare("quad" + I); }
				Check(State.Editor.Revision == State.File.SavedRevision && State.History.Index == 0, "Reference or view operations changed document history.");
				mVoxelEditorFiles.Save(State, aContext);
				Check(File.ReadAllBytes(Item).SequenceEqual(File.ReadAllBytes(ReferencePath)) == false && File.ReadAllBytes(ReferencePath).SequenceEqual(SourceBytes) && mVoxelSprite.Load(Item).Cast<tColor>().SequenceEqual(Source.Cast<tColor>()), "References entered a save or modified a source asset.");
				
				using (var Shot = new Bitmap(8, 8))
				using (var Capture = mVoxelBugReports.CaptureState(State, aContext, Shot))
				{
					var References = Capture.State.GetProperty("documents")[0].GetProperty("references").GetProperty("items");
					Check(References.GetArrayLength() == 2 && Capture.Files.ContainsKey(References[1].GetProperty("snapshot").GetString()!), "Bug reports cannot reconstruct transient references.");
				}
				
				mVoxelDocuments.Add(State, mVoxelSprite.Create(4), null);
				Draw();
				Check(State.References.Session.Items.Count == 0, "References leaked into a new document.");
				mVoxelDocuments.Activate(State, 0);
				Draw();
				Check(State.References.Session.Items.Count == 2, "Tab switching lost temporary references.");
				Invoke("reference-remove");
				Check(Session.Items.Count == 0, "Reference removal failed.");
				State.Settings.QuadView = false;
				mVoxelReferencesView.Open(State);
				mVoxelAssetDock.Refresh(State);
				mVoxelReferencesView.Add(State, "ref");
				
				if (Native)
				{
					Draw(false);
					var Gpu = (mGpuResidentRenderer.tRenderer)State.Editor.RenderEnv.Renderer!;
					var BeforeValidation = Gpu.Statistics.ValidationReadBytes;
					var Uploaded = Gpu.Statistics.VoxelUploadBytes;
					var BeforeRead = Gpu.BufferReadBytes;
					var BeforePick = Gpu.Statistics.PickReadBytes;
					Draw(false);
					Draw(false);
					Check(Gpu.Statistics.VoxelUploadBytes == Uploaded && Gpu.Statistics.MetadataReadBytes == 0 && Gpu.Statistics.ValidationReadBytes == BeforeValidation && Gpu.BufferReadBytes - BeforeRead == Gpu.Statistics.PickReadBytes - BeforePick && Gpu.BufferCopyBytes == 0, "Normal reference rendering performed forbidden GPU transfers or repeated voxel uploads.");
				}
			}
			
			using var Production = new tWindowState { ActiveDocument = -1, Editor = mVoxelEditor.Create(V2(720, 640), 1), UIRenderer = aContext.Renderer };
			Production.File.AssetsDirectory = Production.Settings.Folder = Folder;
			mVoxelDocuments.Add(Production, CloneVoxels(Source), Item);
			Production.References.Session.Add(ReferencePath, Source.GetLength(0));
			Production.Settings.QuadView = true;
			ToggleRenderer(Production);
			void ProductionDraw() => mVoxelEditorUI.Draw(Production, aContext, mUIInput.tSnapshot.Empty);
			ProductionDraw();
			var Renderer = (mGpuResidentRenderer.tRenderer)Production.Editor.RenderEnv.Renderer!;
			var Bytes = Renderer.Statistics.VoxelUploadBytes;
			ProductionDraw();
			ProductionDraw();
			Check(Renderer.Statistics.VoxelUploadBytes == Bytes && Bytes == Source.Length + Other.Length && Renderer.BufferCopyBytes == 0 && Renderer.Statistics.ValidationReadBytes == 0 && Renderer.Statistics.MetadataReadBytes == 0 && Renderer.BufferReadBytes == Renderer.Statistics.PickReadBytes, "Fresh production references used forbidden transfers or uploaded derived voxels.");
			Check(Production.References.Software.Count == 0 && Production.Pixels.Length == 0 && Production.Editor.Canvas.Color.Length == 0 && Production.QuadView.Panes.All(P => P.Pixels.Length == 0 && P.Canvas.Color.Length == 0), "Production GPU references constructed CPU image or transformed voxel buffers.");
		}
		finally { Directory.Delete(Folder, true); }
		
		return Checks;
		void Check(tBool Value, tText Message) { if (!Value) { throw new Exception(Message); } Checks++; }
	}
}