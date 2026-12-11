using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mV3;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class MeshImportChecks
{
	internal static tInt32 Run(mUIContext.tUIContext Context, tText? Screenshots)
	{
		var Checks = 0;
		var Expected = new Dictionary<tInt32, tInt32[]>();
		var Folder = Path.Combine(Path.GetTempPath(), "MeshImportUI-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);
		
		try
		{
			var Obj = Path.Combine(Folder, "cube.obj");
			File.WriteAllText(Obj, "v -1 -1 -1\nv 1 -1 -1\nv 1 1 -1\nv -1 1 -1\nv -1 -1 1\nv 1 -1 1\nv 1 1 1\nv -1 1 1\nf 1 4 3 2\nf 5 6 7 8\nf 1 2 6 5\nf 4 8 7 3\nf 1 5 8 4\nf 2 3 7 6\n");
			var OriginalFile = File.ReadAllBytes(Obj);
			var Glb = Path.Combine(Folder, "cube.glb");
			var Points = mMeshImport.Load(Obj).Triangles.SelectMany(T => new[] { T.A, T.B, T.C }).ToArray();
			var Json = System.Text.Encoding.UTF8.GetBytes("{\"asset\":{\"version\":\"2.0\"},\"buffers\":[{\"byteLength\":" + Points.Length * 12 + "}],\"bufferViews\":[{\"buffer\":0,\"byteLength\":" + Points.Length * 12 + "}],\"accessors\":[{\"bufferView\":0,\"componentType\":5126,\"count\":" + Points.Length + ",\"type\":\"VEC3\"}],\"meshes\":[{\"primitives\":[{\"attributes\":{\"POSITION\":0}}]}]}");
			var Padded = (Json.Length + 3) & ~3;
			
			using (var W = new BinaryWriter(File.Create(Glb)))
			{
				W.Write(0x46546c67u);
				W.Write(2u);
				W.Write(28 + Padded + Points.Length * 12);
				W.Write(Padded);
				W.Write(0x4e4f534au);
				W.Write(Json);
				for (var I = Json.Length; I < Padded; I++) { W.Write((byte)32); } W.Write(Points.Length * 12);
				W.Write(0x004e4942u);
				foreach (var P in Points) { W.Write(P.X); W.Write(P.Y); W.Write(P.Z); }
			}
			
			foreach (var Native in new[] { false, true })
			{
				Console.WriteLine("Mesh import SDL: " + (Native ? "GPU" : "Software"));
				using var S = new tWindowState { ActiveDocument = -1, Editor = mVoxelEditor.Create(V2(720, 640), 1), UIRenderer = Context.Renderer };
				S.File.AssetsDirectory = S.Settings.Folder = Folder;
				S.Settings.Edge = 32;
				var Existing = mVoxelSprite.Create(8);
				Existing[4, 4, 4] = RGB(4, 0, 0);
				mVoxelDocuments.Add(S, Existing, null);
				if (Native) { ToggleRenderer(S); }
				void Draw(tBool Capture = true) { mVoxelEditorUI.Draw(S, Context, mUIInput.tSnapshot.Empty); if (Capture) { NativeCapture.Read(S); } }
				void Invoke(tText Id) { Context.QueueUIAutomationRequest(new(new(Id), mUIAutomationShared.tAction.Invoke, null)); Draw(); Draw(); }
				
				void Key(SDL.Keycode Key, SDL.Keymod Mod = SDL.Keymod.None, tBool Capture = true)
				{
					var E = new SDL.Event { Type = (tNat32)SDL.EventType.KeyDown };
					E.Key.Key = Key;
					E.Key.Mod = Mod;
					S.Events.Enqueue(E);
					mVoxelEditorUI.Draw(S, Context, mUIInput.tSnapshot.Empty with { KeysPressed = [Key] });
					if (Capture) { NativeCapture.Read(S); }
				}
				
				Draw();
				mVoxelWorkspace.Show(S, mVoxelWorkspace.tTab.Library);
				Draw();
				Invoke("library-import-mesh");
				Check(S.File.Dialog == mVoxelEditorFiles.tDialog.ImportMesh, "The + tab has no working mesh import button.");
				S.File.MeshPath = Path.Combine(Folder, "missing.obj");
				Invoke("mesh-import-open");
				Check(S.Documents.Count == 1 && S.File.Error.Length > 0, "A failed import changed the open documents or hid the error.");
				S.File.MeshPath = Obj;
				Invoke("mesh-import-open");
				Check(S.Documents.Count == 2 && S.MeshImport != null && mVoxelQuadView.Enabled(S), "Import did not open a new mesh draft with axis views.");
				Check(S.Editor.TargetBlock.Cast<tColor>().All(C => C.IsEmpty()) && S.History.Index == 0, "The mesh was voxelized before confirmation.");
				var VoxelizeButton = Context.State.ElementRectsPrev[new("mesh-voxelize")];
				Check(VoxelizeButton.Pos.Y + VoxelizeButton.Size.Y < 650, "The primary voxelization action is hidden below the viewport.");
				var Mesh = S.MeshImport!;
				var Matrix = Mesh.Matrix;
				mVoxelEditorFiles.Save(S, Context);
				Check(S.File.Dialog == mVoxelEditorFiles.tDialog.None && S.File.Error.Contains("Voxelize"), "An unconverted mesh was saved as an empty voxel model.");
				S.File.Error = "";
				
				Vector2 At(Vector3 P)
				{
					var Local = mVoxelSelection.ProjectHandle(P, S.Editor.RenderEnv.Camera, S.Editor.Canvas.Size, S.DisplayZoom, mVoxelQuadView.ContentSize(S.QuadView, S.QuadView.Active), S.Editor.ViewCenter);
					var Rect = Context.State.ElementRectsPrev[new("voxel-view-" + S.QuadView.Active)];
					return Local + new Vector2(Rect.Pos.X, Rect.Pos.Y);
				}
				
				void Mouse(SDL.EventType Type, Vector2 P)
				{
					SDL.RenderCoordinatesToWindow(Context.Renderer, P.X, P.Y, out var X, out var Y);
					var E = new SDL.Event { Type = (tNat32)Type };
					if (Type == SDL.EventType.MouseMotion) { E.Motion.X = X; E.Motion.Y = Y; } else { E.Button.X = X; E.Button.Y = Y; E.Button.Button = 1; E.Button.Clicks = 1; }
					S.Events.Enqueue(E);
					Draw();
				}
				
				for (var Pane = 0; Pane < 3; Pane++)
				foreach (var Reverse in new[] { false, true })
				{
					Mesh.Matrix = Matrix;
					Mesh.Update();
					S.Mouse = null;
					mVoxelQuadView.Activate(S, Pane);
					S.QuadView.Panes[Pane].Reverse = Reverse;
					mVoxelQuadView.LockCamera(S);
					Draw();
					var (U, V) = mVoxelSelection.PlaneAxes(Pane);
					var Corner = (Mesh.Min + Mesh.Max) / 2;
					Corner[U] = Mesh.Max[U];
					Corner[V] = Mesh.Max[V];
					var Start = At(Corner);
					var Smaller = Corner;
					Smaller[U] -= 3;
					Smaller[V] -= 2;
					Mouse(SDL.EventType.MouseButtonDown, Start);
					Mouse(SDL.EventType.MouseMotion, At(Smaller));
					Check(Mesh.Drag != null && Mesh.Matrix != Matrix && S.Editor.TargetBlock.Cast<tColor>().All(C => C.IsEmpty()), "The mesh scale grips edited voxels or failed to transform.");
					Key(SDL.Keycode.Escape);
					Check(Mesh.Matrix == Matrix && S.History.Index == 0, "Escape did not restore the mesh without document history.");
					Start = At(Corner);
					Start += Vector2.Normalize(Start - At(Vector3.Zero)) * 19;
					var Center = At(Vector3.Zero);
					var Offset = Start - Center;
					var End = Center + new Vector2(Offset.X * MathF.Cos(.2f) - Offset.Y * MathF.Sin(.2f), Offset.X * MathF.Sin(.2f) + Offset.Y * MathF.Cos(.2f));
					Mouse(SDL.EventType.MouseButtonDown, Start);
					Mouse(SDL.EventType.MouseMotion, End);
					Mouse(SDL.EventType.MouseButtonUp, End);
					Check(Mesh.Matrix != Matrix && Mesh.Drag == null && S.History.Index == 0, "Mesh rotation did not commit as an editable draft transform.");
				}
				
				Mesh.Matrix = Matrix;
				Mesh.Update();
				mVoxelDocuments.Activate(S, 0);
				Draw();
				Check(S.MeshImport == null && S.Editor.TargetBlock[4, 4, 4] == RGB(4, 0, 0), "Mesh import changed an existing document.");
				mVoxelDocuments.Activate(S, 1);
				Draw();
				Check(ReferenceEquals(S.MeshImport, Mesh), "Tab switching lost the import draft.");
				Mesh.Rotate[2] = "45";
				mVoxelMeshImport.Numeric(S, true);
				mVoxelMeshImport.StartVoxelize(S);
				Check(Mesh.Job == null && Mesh.Error.Length > 0 && !Mesh.Fits, "Voxelization clipped a mesh extending outside the grid.");
				mVoxelMeshImport.Fit(Mesh);
				Mesh.Scale[0] = Mesh.Scale[1] = Mesh.Scale[2] = "0.6";
				mVoxelMeshImport.Numeric(S, false);
				if (Screenshots != null) { Screenshot("mesh-draft"); }
				Key(SDL.Keycode.F11);
				Check(S.Layout.Compact, "The mesh draft could not collapse its UI before voxelization.");
				var Gpu = S.Editor.RenderEnv.Renderer as mGpuResidentRenderer.tRenderer;
				var Validation = Gpu?.Statistics.ValidationReadBytes ?? 0;
				var Metadata = Gpu?.Statistics.MetadataReadBytes ?? 0;
				var Copy = Gpu?.BufferCopyBytes ?? 0;
				var Reads = (Gpu?.BufferReadBytes ?? 0) - (Gpu?.Statistics.PickReadBytes ?? 0);
				Key(SDL.Keycode.Return, Capture: false);
				for (var I = 0; I < 500 && S.MeshImport != null; I++) { Draw(false); Thread.Sleep(2); }
				Check(S.MeshImport == null && S.Editor.TargetBlock.Cast<tColor>().Any(C => !C.IsEmpty()) && S.History.Index == 1, "Final voxelization failed or did not create one undo step.");
				if (Gpu != null) { Check(Gpu.Statistics.ValidationReadBytes == Validation && Gpu.Statistics.MetadataReadBytes == Metadata && Gpu.BufferCopyBytes == Copy && Gpu.BufferReadBytes - Gpu.Statistics.PickReadBytes == Reads, "Mesh import used forbidden renderer readbacks or buffer copies."); }
				
				Key(SDL.Keycode.F11);
				
				for (var I = 0; I < 4; I++)
				{
					S.Mouse = null;
					mVoxelQuadView.Activate(S, I);
					Draw();
					if (Native) { Check(Expected[I].SequenceEqual(S.Pixels), "Imported mesh rendering differs between software and GPU."); } else { Expected[I] = S.Pixels.ToArray(); }
				}
				
				if (Screenshots != null) { Screenshot("mesh-voxelized"); }
				Key(SDL.Keycode.Z, SDL.Keymod.Ctrl);
				Check(S.MeshImport != null && S.Editor.TargetBlock.Cast<tColor>().All(C => C.IsEmpty()), "Undo did not restore the editable mesh draft.");
				Key(SDL.Keycode.Z, SDL.Keymod.Ctrl | SDL.Keymod.Shift);
				Check(S.MeshImport == null && S.Editor.TargetBlock.Cast<tColor>().Any(C => !C.IsEmpty()), "Redo did not restore voxelized mesh data.");
				mVoxelWorkspace.Show(S, mVoxelWorkspace.tTab.Library);
				Draw();
				var Data = Marshal.StringToCoTaskMemUTF8(Glb);
				
				try { unsafe { var E = new SDL.Event { Type = (tNat32)SDL.EventType.DropFile }; E.Drop.Data = Data; S.Events.Enqueue(E); Draw(); } }
				finally { Marshal.FreeCoTaskMem(Data); }
				
				Check(S.MeshImport is { YUp: true } && S.Documents.Count == 3 && S.Editor.TargetBlock.Cast<tColor>().All(C => C.IsEmpty()), "Dropping a GLB did not open a separate mesh draft with the source up axis.");
				Check(File.ReadAllBytes(Obj).SequenceEqual(OriginalFile), "Import modified the source mesh file.");
				mVoxelWorkspace.Show(S, mVoxelWorkspace.tTab.Library);
				S.MeshDrops.Enqueue(Obj);
				Draw();
				Check(S.MeshImport != null && S.Documents.Count == 4, "Managed native-drop paths were not opened on the UI thread.");
				var Canceled = S.MeshImport!;
				Canceled.Edge = 128;
				S.Editor.TargetBlock = mVoxelSprite.Create(128);
				S.Selection = new();
				mVoxelMeshImport.StartVoxelize(S);
				Key(SDL.Keycode.Escape);
				for (var I = 0; I < 100 && Canceled.Job != null; I++) { Draw(); Thread.Sleep(2); }
				Check(S.MeshImport == Canceled && Canceled.Job == null && S.Editor.TargetBlock.Cast<tColor>().All(C => C.IsEmpty()) && S.History.Index == 0, "Escape did not cancel voxelization while retaining an empty editable draft.");
				Key(SDL.Keycode.Escape);
				Check(S.MeshImport != Canceled && S.Documents.Count == 3, "Escape did not close the idle mesh draft.");

				
				void Screenshot(tText Name)
				{
					Directory.CreateDirectory(Screenshots!);
					SDL.GetCurrentRenderOutputSize(Context.Renderer, out var W, out var H);
					var Target = SDL.CreateTexture(Context.Renderer, SDL.PixelFormat.ARGB8888, SDL.TextureAccess.Target, W, H);
					
					try
					{
						SDL.SetRenderTarget(Context.Renderer, Target);
						SDL.SetRenderScale(Context.Renderer, Context.Scale, Context.Scale);
						Draw();
						var Surface = SDL.RenderReadPixels(Context.Renderer, null);
						try { Check(Surface != IntPtr.Zero && SDL.SaveBMP(Surface, Path.Combine(Screenshots!, Name + (Native ? "-gpu" : "-software") + ".bmp")), "Mesh screenshot failed."); } finally { if (Surface != IntPtr.Zero) { SDL.DestroySurface(Surface); } }
					}
					finally { SDL.SetRenderTarget(Context.Renderer, IntPtr.Zero); SDL.DestroyTexture(Target); }
				}
			}
		}
		finally { Directory.Delete(Folder, true); }
		
		return Checks;
		void Check(tBool Value, tText Message) { if (!Value) { throw new Exception(Message); } Checks++; }
	}
}