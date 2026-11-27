using System;
using System.IO;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class MetadataChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext, tText? aScreenshots)
	{
		var Checks = 0;
		void Check(tBool aValue, tText aMessage) { if (!aValue) { throw new Exception(aMessage); } Checks++; }
		var Folder = Path.Combine(Path.GetTempPath(), "VoxelMetadata-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);
		
		try
		{
			var Name = "Vollstaendiger_Objektname_mit_mehreren_Woertern_und_einem_langen_Ende";
			var Tags = Enumerable.Range(1, 16).Select(a => "merkmal" + a.ToString("00")).ToArray();
			var PathName = Path.Combine(Folder, mVoxelAssets.FileName("a", Name, Tags, 4));
			var EmptyPath = Path.Combine(Folder, "b_OhneTags.vxx");
			var GroupPath = Path.Combine(Folder, "g_Gruppe[gruppe][wohnen].vgrp");
			var ScenePath = Path.Combine(Folder, "Szenenname[beispiel][szene].venv");
			var Source = mVoxelSprite.Create(4);
			Source[1, 1, 1] = RGB(5, 3, 1);
			mVoxelSprite.Save(EmptyPath, Source);
			File.Copy(EmptyPath, PathName);
			mVoxelEnvironment.Save(GroupPath, new() { Assets = ["a"], Instances = [new()] });
			mVoxelEnvironment.Save(ScenePath, new() { Assets = ["a", "g"], Instances = [new(), new() { AssetIndex = 1, Position = [6, 0, 0] }] });

			foreach (var Native in new[] { false, true })
			{
				using var State = new tWindowState { Editor = mVoxelEditor.Create(V2(720, 640), 1), UIRenderer = aContext.Renderer, ShowAssets = false };
				State.File.AssetsDirectory = Folder;
				State.Editor.MousePos = V2(-1);
				if (Native) { ToggleRenderer(State); Check(State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer, "Metadata checks require GPU rendering."); }
				void Draw() => mVoxelEditorUI.Draw(State, aContext, mUIInput.tSnapshot.Empty);
				void Invoke(tText aId) { aContext.QueueUIAutomationRequest(new(new(aId), mUIAutomationShared.tAction.Invoke, null)); Draw(); Draw(); }
				void Text(tText aId, tText aExpected) => Check(aContext.UIAutomation.Nodes.Any(a => a.Id == new tUIId(aId) && a.Text == aExpected), "Missing complete metadata text: " + aExpected);
				
				void Wheel(tText aId)
				{
					var Rect = aContext.State.ElementRectsPrev[new(aId)];
					var E = new SDL.Event { Type = (tNat32)SDL.EventType.MouseWheel };
					SDL.RenderCoordinatesToWindow(aContext.Renderer, Rect.Pos.X + 5, Rect.Pos.Y + 5, out E.Wheel.MouseX, out E.Wheel.MouseY);
					E.Wheel.Y = -1;
					State.Events.Enqueue(E);
					Draw();
				}
				
				void Preview(tText aId, tText aTags)
				{
					Text("asset-metadata-text", aTags);
					var Image = aContext.State.ElementRectsPrev[new(aId)];
					var Metadata = aContext.State.ElementRectsPrev[new("asset-metadata")];
					Check(Metadata.Pos.Y >= Image.Pos.Y + Image.Size.Y && Metadata.Pos.X == Image.Pos.X && Metadata.Size.X == Image.Size.X, "Tags must sit below the preview within its width.");
				}
				
				mVoxelEditorFiles.OpenPath(State, PathName);
				Draw();
				Draw();
				var ExpectedTags = "Tags: " + tText.Join(" ", Tags.Select(a => "[" + a + "]"));
				Preview("sprite-preview", "ID: a\n" + ExpectedTags);
				var Scaling = (State.Editor.RenderEnv.PatternScale, State.ViewZoom, State.VoxelViewScale);
				Wheel("asset-metadata");
				Check(State.PreviewTags.Offset > 0 && State.SidebarScroll == 0 && (State.Editor.RenderEnv.PatternScale, State.ViewZoom, State.VoxelViewScale) == Scaling && !State.History.CanUndo, "Scrolling tags must not scroll tools, zoom or edit the model.");
				Capture("metadata-voxel-" + Native);
				mVoxelEditorFiles.OpenPath(State, EmptyPath);
				Draw();
				Draw();
				Preview("sprite-preview", "ID: b\nTags: none");
				Check(State.PreviewTags.Offset == 0, "Changing objects must reset the tag scroll position.");
				mVoxelEditorFiles.OpenPath(State, ScenePath);
				mVoxelSceneEditor.Select(State, 0);
				Draw();
				Draw();
				Preview("scene-asset-preview", "ID: a\n" + ExpectedTags);
				Wheel("asset-metadata");
				Check(State.PreviewTags.Offset > 0 && State.InspectorScroll == 0 && !State.History.CanUndo, "Scene tag scrolling edited the scene or scrolled the inspector.");
				mVoxelSceneEditor.Select(State, 1);
				Draw();
				Draw();
				Preview("scene-asset-preview", "ID: g\nTags: [gruppe] [wohnen]");
				Check(State.PreviewTags.Offset == 0, "Selecting a group did not update preview metadata.");
				Capture("metadata-scene-" + Native);
				Invoke("tab-plus");
				var Count = State.Documents.Count;
				
				foreach (var Entry in new[] { (false, PathName, Name, "ID: a\n" + ExpectedTags), (true, ScenePath, "Szenenname", "ID: not assigned\nTags: [beispiel] [szene]"), (false, GroupPath, "Gruppe", "ID: g\nTags: [gruppe] [wohnen]"), (false, EmptyPath, "OhneTags", "ID: b\nTags: none") })
				{
					Invoke(mVoxelLibrary.Id(Entry.Item1, Entry.Item2) + "-select");
					Text("library-selection-details-text", "Name: " + Entry.Item3 + "\n" + Entry.Item4);
					var Footer = aContext.State.ElementRectsPrev[new("library-selection-details")];
					var Items = aContext.State.ElementRectsPrev[new("library-items")];
					SDL.GetCurrentRenderOutputSize(aContext.Renderer, out _, out var H);
					Check(Footer.Pos.Y >= Items.Pos.Y + Items.Size.Y && Footer.Pos.Y + Footer.Size.Y <= H / aContext.Scale, $"Library footer overlaps the items or leaves the window: footer={Footer}, items={Items}, height={H / aContext.Scale}.");
				}
				
				Invoke(mVoxelLibrary.Id(false, PathName) + "-select");
				Capture("metadata-library-" + Native);
				Check(State.Documents.Count == Count && !State.History.CanUndo, "Library metadata selection edited or opened a document.");

				void Capture(tText aName)
				{
					if (aScreenshots == null) { return; }
					Directory.CreateDirectory(aScreenshots);
					SDL.GetCurrentRenderOutputSize(aContext.Renderer, out var W, out var H);
					var Target = SDL.CreateTexture(aContext.Renderer, SDL.PixelFormat.ARGB8888, SDL.TextureAccess.Target, W, H);
					
					try
					{
						SDL.SetRenderTarget(aContext.Renderer, Target);
						SDL.SetRenderScale(aContext.Renderer, aContext.Scale, aContext.Scale);
						Draw();
						var Surface = SDL.RenderReadPixels(aContext.Renderer, null);
						
						try { Check(Surface != IntPtr.Zero && SDL.SaveBMP(Surface, Path.Combine(aScreenshots, aName + ".bmp")), "Metadata screenshot failed."); }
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