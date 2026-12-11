using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Forms;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mV3;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class BugReportChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext, tText? aScreenshots)
	{
		var Checks = 0;
		void Check(tBool Value, tText Message) { if (!Value) { throw new Exception(Message); } Checks++; }
		var Folder = Path.Combine(Path.GetTempPath(), "VoxelBugReports-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);
		
		try
		{
			var Multiline = "  Zeile = Wert\n# keine Syntax\n|weiter\n";
			var Encoded = mVoxelBugReportJNI.Format(new { comment = Multiline, values = new[] { 1, 2 }, empty = Array.Empty<tText>(), missing = (tText?)null });
			var Tree = mJNI.ParseTree(mJNI.ToLines(Encoded), "JNI roundtrip");
			Check(mJNI.ToText(Tree["comment"].Lines) == Multiline, "JNI lost whitespace, pipes, comment markers or a trailing newline.");
			Check(mJNI.ParseTree(Tree["values"].Lines, "list").Count == 2 && Tree["empty"].Lines.Length == 0 && mJNI.ToText(Tree["missing"].Lines) == "null", "JNI lists/null/empty data are ambiguous or malformed.");
			var Legacy = Path.Combine(Folder, "legacy");
			var LegacyReport = Path.Combine(Legacy, "2026-11-18T01-00-00Z");
			Directory.CreateDirectory(LegacyReport);
			File.WriteAllText(Path.Combine(LegacyReport, "report.json"), JsonSerializer.Serialize(new { comment = "state.json\näöü", state = "state.json", crop = new { X = 3, Y = 4 } }));
			File.WriteAllText(Path.Combine(LegacyReport, "state.json"), "{\"schemaVersion\":1,\"documents\":[]}");
			File.WriteAllText(Path.Combine(LegacyReport, "report.md"), "## Kommentar\nstate.json\n\n## Nachstellen\n`state.json` und `report.json`\n");
			File.WriteAllBytes(Path.Combine(LegacyReport, "screenshot.png"), [1, 2, 3]);
			Check(mVoxelBugReportJNI.Migrate(Legacy) == 2 && !Directory.EnumerateFiles(LegacyReport, "*.json").Any(), "Legacy report metadata was not migrated to JNI.");
			var Migrated = mJNI.ParseTree(mJNI.ToLines(File.ReadAllText(Path.Combine(LegacyReport, "report.jni"))), "legacy report");
			Check(mJNI.ToText(Migrated["comment"].Lines) == "state.json\näöü" && mJNI.ToText(Migrated["state"].Lines) == "state.jni", "Migration modified comments or failed to update metadata links.");
			Check(File.ReadAllBytes(Path.Combine(LegacyReport, "screenshot.png")).SequenceEqual(new tNat8[] { 1, 2, 3 }) && File.ReadAllText(Path.Combine(LegacyReport, "report.md")).StartsWith("## Kommentar\nstate.json\n"), "Migration edited an image or the comment in report.md.");
			var Leaf = mVoxelSprite.Create(16);
			Leaf[2, 3, 4] = new() { Value = 126 };
			Leaf[3, 3, 4] = new() { Value = 127 };
			File.WriteAllText(Path.Combine(Folder, "Haus_Set.json"), "{\"voxelsPerMeter\":32,\"gridStep\":8,\"roomHeight\":96,\"storeyHeight\":104,\"assets\":[]}");
			CustomColors(Leaf).First = RGB(4, 2, 1);
			CustomColors(Leaf).Second = RGB(1, 3, 3);
			CustomColors(Leaf).Smoothing = true;
			var LeafPath = Path.Combine(Folder, "part_Leaf.van");
			mVoxelSprite.Save(LeafPath, Leaf);
			var Group = new mVoxelEnvironment.tEnvironment { Assets = ["part"], Instances = [new() { Position = [5, 6, 7] }] };
			mVoxelEnvironment.Save(Path.Combine(Folder, "inner_Group.vgrp"), Group);
			var Root = new mVoxelEnvironment.tEnvironment { Assets = ["inner"], Instances = [new() { Position = [-12, 8, 16], Rotation = 1, MirrorX = true }] };
			var RootPath = Path.Combine(Folder, "root_Root.vgrp");
			mVoxelEnvironment.Save(RootPath, Root);
			using var Screenshot = new Bitmap(480, 320);
			using (var G = Graphics.FromImage(Screenshot)) { G.Clear(Color.CornflowerBlue);G.FillRectangle(Brushes.White, 20, 30, 220, 150);G.DrawString("Voxel Editor / F12", SystemFonts.DefaultFont, Brushes.Black, 40, 45); }
			
			foreach (var Native in new[] { false, true })
			{
				Console.WriteLine("Bugreport SDL: " + (Native ? "GPU" : "Software"));
				using var State = new tWindowState { ActiveDocument = -1, Editor = mVoxelEditor.Create(V2(720, 640), 1, !Native), UIRenderer = aContext.Renderer, ShowAssets = false };
				State.File.AssetsDirectory = Folder;
				if (Native) { ToggleRenderer(State); }
				mVoxelDocuments.Add(State, mVoxelSprite.Create(1), RootPath, new() { Data = mVoxelEnvironment.Load(RootPath), ShowAll = false, BaseHeight = -48 });
				State.Scene!.Data.Instances[0].Position[0] = 24;
				State.Editor.Revision = 4;
				State.Scene.Selected = 0;
				State.Scene.Selection.Add(0);
				mVoxelDocuments.Add(State, CloneVoxels(Leaf), LeafPath);
				State.Editor.TargetBlock[5, 4, 3] = RGB(2, 1, 3);
				State.Editor.Revision = 7;
				State.Editor.RenderEnv.Dir = 17;
				State.Editor.RenderEnv.Angle = 3;
				State.Editor.ViewCenter = V3(2, -3, 4);
				State.BugReports.ScreenshotForValidation = () => new Bitmap(Screenshot);

				void Draw()
				{
					var Renderer = State.Editor.RenderEnv.Renderer as mGpuResidentRenderer.tRenderer;
					State.FrameTimings.Begin(Renderer);
					mVoxelEditorUI.Draw(State, aContext, mUIInput.tSnapshot.Empty, aCaptureReport: false);
					State.FrameTimings.End(Renderer, State.Scene?.Center);
					mVoxelBugReports.AfterFrame(State, aContext);
				}
				
				void Key(SDL.Keycode Value, tBool Repeat = false, tBool Down = true)
				{
					var Event = new SDL.Event { Type = (tNat32)(Down ? SDL.EventType.KeyDown : SDL.EventType.KeyUp) };
					Event.Key.Key = Value;
					Event.Key.Repeat = Repeat;
					State.Events.Enqueue(Event);
					Draw();
				}
				
				Draw();
				Draw();
				var Gpu = State.Editor.RenderEnv.Renderer as mGpuResidentRenderer.tRenderer;
				var Reads = Gpu?.BufferReadBytes ?? 0;
				var Validation = Gpu?.Statistics.ValidationReadBytes ?? 0;
				var Picks = Gpu?.Statistics.PickReadBytes ?? 0;
				var Opened = 0;
				var Previous = State.Editor.Revision;
				var History = State.History.Index;
				var Direction = State.Editor.RenderEnv.Dir;
				
				State.BugReports.PresentForValidation = Capture =>
				{
					Opened++;
					Check(Capture.State.GetProperty("documents").GetArrayLength() == 2, "Bugreport omitted other open documents.");
					var Docs = Capture.State.GetProperty("documents").EnumerateArray().ToArray();
					Check(Docs[1].GetProperty("dirty").GetBoolean() && Docs[1].GetProperty("revision").GetInt64() == 7, "Unsaved active model revision was lost.");
					var Model = Docs[1].GetProperty("snapshot").GetString()!;
					Check(mVoxelSprite.Decode(Capture.Files[Model])[5, 4, 3].Value == RGB(2, 1, 3).Value, "Snapshot reverted an unsaved voxel to its disk value.");
					var Restored = mVoxelSprite.Decode(Capture.Files[Model]);
					Check(Model.EndsWith(".van") && CustomColors(Restored).First == CustomColors(Leaf).First && CustomColors(Restored).Second == CustomColors(Leaf).Second && CustomColors(Restored).Smoothing, "Snapshot lost its format, material defaults or smoothing.");
					var Dependency = mVoxelSprite.Decode(Capture.Files["documents/000/part_Leaf.van"]);
					Check(Dependency[2, 3, 4].Value == 126 && Dependency[3, 3, 4].Value == 127, "Nested voxel snapshots cannot be decoded with the editor loader.");
					var Scene = Docs[0].GetProperty("snapshot").GetString()!;
					var SceneData = mVoxelEnvironmentJNI.Parse(System.Text.Encoding.UTF8.GetString(Capture.Files[Scene]), "bugreport snapshot");
					Check(SceneData.Instances[0].Position[0] == 24 && SceneData.Instances[0].MirrorX, "Unsaved scene/group transform was lost.");
					Check(Capture.Files.ContainsKey("documents/000/inner_Group.vgrp") && Capture.Files.ContainsKey("documents/000/part_Leaf.van"), "Nested source dependencies are missing.");
					Check(Docs[0].GetProperty("scene").GetProperty("baseHeight").GetInt32() == -48 && !Docs[0].GetProperty("scene").GetProperty("showAll").GetBoolean(), "Floor state was lost.");
					Check(Docs[1].GetProperty("view").GetProperty("dir").GetInt32() == Direction, "Camera direction was lost.");
					Check(Capture.State.GetProperty("recentInput").GetArrayLength() > 0, "Input trace is missing.");
					var Timing = Capture.State.GetProperty("renderer").GetProperty("frameTimings");
					var Frames = Timing.GetProperty("frames");
					var Latest = Frames[Frames.GetArrayLength() - 1];
					var Cpu = Latest.GetProperty("cpuMilliseconds");

					Check(
						Frames.GetArrayLength() >= 3 && Latest.GetProperty("totalMs").GetDouble() > 0
						&& Cpu[(tInt32)mVoxelFrameTimings.tPhase.Render].GetDouble() > 0
						&& Cpu[(tInt32)mVoxelFrameTimings.tPhase.SdlDrawAndPresent].GetDouble() > 0,
						"F12 omitted completed frame, renderer or presentation timing."
					);

					using var Form = new mVoxelBugReportForm(Capture, Path.Combine(Folder, Native ? "gpu" : "software"));
					Form.CreateControl();
					Form.PerformLayout();
					Form.Canvas.Size = new(1060, 430);
					var Canvas = Form.Canvas;
					var ModelImage = Canvas.Document;
					
					Point At(tReal32 X, tReal32 Y)
					{
						var Bounds = Canvas.ImageBounds;
						var Crop = ModelImage.Crop;
						return new((tInt32)MathF.Round(Bounds.X + (X - Crop.X) * Bounds.Width / Crop.Width), (tInt32)MathF.Round(Bounds.Y + (Y - Crop.Y) * Bounds.Height / Crop.Height));
					}
					
					Canvas.BeginGesture(At(20, 30), MouseButtons.Left);
					Canvas.EndGesture(At(240, 180));
					Check(ModelImage.Crop.Width is >= 218 and <= 222 && ModelImage.Crop.Height is >= 148 and <= 152, "Crop drag ignored screenshot coordinates.");
					ModelImage.Undo();
					Check(ModelImage.Crop == new Rectangle(0, 0, 480, 320), "Crop undo did not restore the full screenshot.");
					ModelImage.Redo();
					Check(ModelImage.Crop.Width < 480, "Crop redo failed.");
					ModelImage.SetCrop(new(20, 30, 220, 150));
					Canvas.Tool = mVoxelBugReportCanvas.tTool.Arrow;
					Canvas.BeginGesture(At(40, 80), MouseButtons.Left);
					Canvas.EndGesture(At(150, 130));
					Canvas.Tool = mVoxelBugReportCanvas.tTool.Rectangle;
					Canvas.BeginGesture(At(100, 70), MouseButtons.Left);
					Canvas.EndGesture(At(180, 140));
					Canvas.Tool = mVoxelBugReportCanvas.tTool.Pen;
					Canvas.BeginGesture(At(70, 110), MouseButtons.Left);
					Canvas.MoveGesture(At(100, 150));
					Canvas.EndGesture(At(160, 100));
					Canvas.Tool = mVoxelBugReportCanvas.tTool.Text;
					Canvas.Label = "Fehler äöü";
					Canvas.BeginGesture(At(45, 50), MouseButtons.Left);
					Check(ModelImage.Marks.Count == 4, "Annotation tools did not create independent editable marks.");
					Canvas.BeginGesture(At(90, 90), MouseButtons.Right);
					Check(ModelImage.Marks.Count == 4, "Right click deleted an annotation.");
					Canvas.Tool = mVoxelBugReportCanvas.tTool.Crop;
					Canvas.BeginGesture(At(90, 90), MouseButtons.Left);
					Check(Form.Shortcut(Keys.Escape) && !Form.IsDisposed && ModelImage.Marks.Count == 4, "Escape during a crop must cancel only the gesture.");
					Form.ActiveControl = Form.Comment;
					Check(!Form.Shortcut(Keys.Control | Keys.Z) && ModelImage.Marks.Count == 4, "Text undo escaped into annotation undo.");
					Form.ActiveControl = Canvas;
					Form.Shortcut(Keys.Control | Keys.Z);
					Check(ModelImage.Marks.Count == 3, "Annotation undo failed.");
					Form.Shortcut(Keys.Control | Keys.Y);
					Check(ModelImage.Marks.Count == 4, "Annotation redo failed.");
					Form.Comment.Text = "Nach dem Drehen fehlt ein Teil.\r\nErwartet: vollständiges Modell. äöü";
					
					if (aScreenshots != null)
					{
						Form.WithoutActivationForValidation = true;
						Form.ShowInTaskbar = false;
						Form.Opacity = 0;
						Form.Show();
						Form.PerformLayout();
						Check(Form.Canvas.Visible && Form.Comment.Visible && Form.Canvas.Height > 200, "Bugreport controls are hidden or the screenshot area collapsed.");
						Directory.CreateDirectory(aScreenshots);
						using var Preview = new Bitmap(Form.Width, Form.Height);
						Form.DrawToBitmap(Preview, new(Point.Empty, Preview.Size));
						Preview.Save(Path.Combine(aScreenshots, Native ? "bug-report-gpu.png" : "bug-report-software.png"));
					}
					
					Check(Form.SaveReport() && Form.SavedDirectory != null, "Report save failed: " + Form.StatusText);
					var Saved = Form.SavedDirectory!;
					var Report = mJNI.ParseTree(mJNI.ToLines(File.ReadAllText(Path.Combine(Saved, "report.jni"))), "report.jni");
					Check(mJNI.ToText(Report["comment"].Lines).Contains("vollständiges"), "Comment text/Unicode did not survive saving.");
					Check(mJNI.ParseTree(Report["annotations"].Lines, "annotations").Count == 4, "Annotations are not reconstructible.");
					using var Original = new Bitmap(Path.Combine(Saved, "screenshot-original.png"));
					using var Cropped = new Bitmap(Path.Combine(Saved, "screenshot.png"));
					Check(Original.Size == Screenshot.Size && Cropped.Size == new Size(220, 150), "Saved image/crop dimensions differ.");
					Check(Original.GetPixel(5, 5).ToArgb() == Screenshot.GetPixel(5, 5).ToArgb(), "Screenshot original was modified.");
					Check(Cropped.GetPixel(215, 145).ToArgb() == Screenshot.GetPixel(235, 175).ToArgb(), "Crop pixels were shifted or resampled.");
					Check(File.Exists(Path.Combine(Saved, "state.jni")) && File.Exists(Path.Combine(Saved, Scene.Replace('/', Path.DirectorySeparatorChar))), "State/snapshot files were not written.");
					Check(!Directory.EnumerateFiles(Saved, "*.json", SearchOption.AllDirectories).Any(), "New bugreports must use JNI, including captured catalog metadata.");
					Check(mVoxelSprite.Load(Path.Combine(Saved, Model.Replace('/', Path.DirectorySeparatorChar)))[5, 4, 3] == RGB(2, 1, 3), "Saved model snapshot cannot be reopened.");
					Check(mVoxelSprite.Load(Path.Combine(Saved, "documents/000/part_Leaf.van"))[2, 3, 4].Value == 126, "Saved group dependency cannot be reopened.");
					var Second = mVoxelBugReports.Save(Capture, ModelImage, "Zweiter Report", Path.GetDirectoryName(Saved)!);
					Check(Second != Saved && File.ReadAllText(Path.Combine(Saved, "report.md")).Contains("vollständiges"), "Timestamp collision overwrote a previous report.");
					using var Failed = new mVoxelBugReportForm(Capture, LeafPath);
					Failed.Comment.Text = "Nicht verlieren";
					Check(!Failed.SaveReport() && Failed.Comment.Text == "Nicht verlieren" && Failed.StatusText.Contains("Save failed"), "Save failure discarded the report or did not report the error.");
				};
				
				Key(SDL.Keycode.F12);
				Check(Opened == 1 && State.BugReports.Error.Length == 0, "F12 failed to capture: " + State.BugReports.Error);
				Check(State.Editor.Revision == Previous && State.History.Index == History && State.Editor.RenderEnv.Dir == Direction, "Taking a report changed document history/view.");
				Key(SDL.Keycode.F12, true);
				Key(SDL.Keycode.F12, Down: false);
				Check(Opened == 1, "F12 repeat/key-up opened another report.");
				State.BugReports.PresentForValidation = Capture => { Opened++;Check(Capture.State.GetProperty("ui").GetProperty("fileDialog").GetString() == "SaveAs", "Active file dialog was not captured."); };
				State.File.Dialog = mVoxelEditorFiles.tDialog.SaveAs;
				aContext.QueueUIAutomationRequest(new(new("file-name"), ImGUI.mUIAutomationShared.tAction.Focus, null));
				Draw();
				Key(SDL.Keycode.F12);
				Check(Opened == 2 && State.File.Dialog == mVoxelEditorFiles.tDialog.SaveAs, "F12 failed while a text/dialog field was active.");
				State.File.Dialog = mVoxelEditorFiles.tDialog.None;
				State.WorkspaceTab = mVoxelWorkspace.tTab.Settings;
				State.BugReports.PresentForValidation = _ => Opened++;
				Key(SDL.Keycode.F12);
				Check(Opened == 3, "F12 failed outside the document tab.");
				
				if (Gpu != null)
				{
					Check(Gpu.BufferReadBytes - Reads == Gpu.Statistics.PickReadBytes - Picks && Gpu.Statistics.ValidationReadBytes == Validation && Validation == 0 && Gpu.Statistics.MetadataReadBytes == 0 && Gpu.BufferCopyBytes == 0 && State.Pixels.Length == 0, "Bugreport capture introduced renderer/image/metadata readbacks.");
				}
			}
		}
		finally { Directory.Delete(Folder, true); }
		
		return Checks;
	}
}