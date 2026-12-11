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

internal static class ViewColorChecks
{
	internal static tInt32 Run(mUIContext.tUIContext Context)
	{
		var Checks = 0;
		var Expected = new Dictionary<tText, tInt32[]>();
		var Folder = Path.Combine(Path.GetTempPath(), "VoxelViewColors-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);
		
		try
		{
			foreach (var Native in new[] { false, true })
			{
				Console.WriteLine("Viewport background and grid colors: " + (Native ? "GPU" : "Software"));
				using var S = new tWindowState { ActiveDocument = -1, Editor = mVoxelEditor.Create(V2(640), 1), UIRenderer = Context.Renderer };
				S.File.AssetsDirectory = S.Settings.Folder = Folder;
				var Source = mVoxelSprite.Create(16);
				for (var Z = 5; Z < 11; Z++) for (var Y = 5; Y < 11; Y++) for (var X = 5; X < 11; X++) { Source[X, Y, Z] = RGB(4, 2, 1); }
				mVoxelDocuments.Add(S, Source, null);
				S.Settings.Voxel.ShadowMode = S.Settings.Scene.ShadowMode = tShadowMode.Off;
				if (Native) { ToggleRenderer(S); }
				void Draw() { mVoxelEditorUI.Draw(S, Context, mUIInput.tSnapshot.Empty); }
				void Invoke(tText Id) { Context.QueueUIAutomationRequest(new(new(Id), mUIAutomationShared.tAction.Invoke, null)); Draw(); Draw(); }
				void Set(tText Id, tText Value) { Context.QueueUIAutomationRequest(new(new(Id), mUIAutomationShared.tAction.SetValue, Value)); Draw(); Draw(); }
				
				void Compare(tText Id)
				{
					S.Mouse = null;
					S.Editor.MousePos = V2(-1);
					Draw();
					NativeCapture.Read(S);
					Check(S.Pixels.Contains(mVoxelLightingUI.Packed(V3(20, 40, 60))), "The chosen background is missing in " + Id);
					
					if (Native) { Check(Expected[Id].SequenceEqual(S.Pixels), "Software/GPU viewport colors differ in " + Id); }
					else { Expected[Id] = S.Pixels.ToArray(); }
				}
				
				Draw();
				Invoke("panel-Lighting");
				Invoke("viewport-background");
				Set("viewport-hex", "#14283C");
				Invoke("viewport-apply");
				Invoke("viewport-grid");
				Set("viewport-hex", "#D05070");
				Invoke("viewport-apply");
				Invoke("viewport-grid");
				Check(S.Settings.BackgroundColor == V3(20, 40, 60) && S.Settings.GridColor == V3(208, 80, 112), "Lighting panel did not apply independent background and grid colors.");
				Compare("single");
				mVoxelQuadView.Toggle(S);
				Draw();
				
				for (var Pane = 0; Pane < 4; Pane++)
				{
					mVoxelQuadView.Activate(S, Pane);
					Compare("quad-" + Pane);
					if (Pane >= 3) { continue; }
					var Grid = mVoxelAxisGrid.Overlay(Pane, S.Editor.RenderEnv.Camera, S.Editor.Canvas.Size, S.DisplayZoom, S.ViewportSize, S.Editor.ViewCenter, Source.GetSize(), mVoxelMetrics.Default, S.Settings.GridColor);
					Check(Grid.OfType<mUICommands.tDrawGroup>().SelectMany(G => G.Items).OfType<mUICommands.tFillRect>().Any(R => R.Color.Equals(new tUIColor(208, 80, 112, 32))), "The axis grid did not use the chosen color.");
				}
				
				mVoxelLayers.SetMode(S, true);
				for (var Pane = 0; Pane < 3; Pane++) { mVoxelQuadView.Activate(S, Pane); Compare("layers-" + Pane); }
				Check(Source.Cast<tColor>().Count(C => !C.IsEmpty()) == 216 && !S.History.CanUndo, "View colors changed voxel data or history.");
				mVoxelDocuments.Add(S, mVoxelSprite.Create(1), null, new() { NeedsFit = false });
				Draw();
				NativeCapture.Read(S);
				Check(S.Pixels.Contains(mVoxelLightingUI.Packed(V3(20, 40, 60))) && S.Pixels.Contains(mVoxelLightingUI.Packed(V3(208, 80, 112))), "A scene ignored the global background or grid color.");
				if (S.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer Gpu) { Check(Gpu.Statistics.MetadataReadBytes == 0 && Gpu.BufferCopyBytes == 0, "Viewport colors used forbidden GPU transfers."); }
			}
		}
		finally { Directory.Delete(Folder, true); }
		
		return Checks;
		void Check(tBool Value, tText Message) { if (!Value) { throw new Exception(Message); } Checks++; }
	}
}