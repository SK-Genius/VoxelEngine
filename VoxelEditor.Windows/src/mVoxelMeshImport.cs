using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mV3;
using static mVoxelRenderer;
using static mVoxelEditorWin;

internal static class mVoxelMeshImport
{
	internal readonly record struct tEdge(Vector3 A, Vector3 B, Vector3 Normal, Vector3 Other, tBool Feature);
	internal sealed class tSession
	{
		internal required mMeshImport.tMesh Mesh;
		internal required tText Path;
		internal required tEdge[] Edges;
		internal Matrix4x4 Matrix;
		internal Vector3 Min;
		internal Vector3 Max;
		internal tInt32 Edge;
		internal tBool Fill = true;
		internal tBool YUp;
		internal readonly tText[] Rotate = ["0", "0", "0"];
		internal readonly tText[] Scale = ["1", "1", "1"];
		internal tText Error = "";
		internal tDrag? Drag;
		internal Task<tColor[,,]>? Job;
		internal CancellationTokenSource? Cancel;
		internal tReal32 Progress;
		internal tSession Copy()
		{
			var Result = new tSession { Mesh = Mesh, Path = Path, Edges = Edges, Matrix = Matrix, Min = Min, Max = Max, Edge = Edge, Fill = Fill, YUp = YUp };
			Array.Copy(Rotate, Result.Rotate, 3);
			Array.Copy(Scale, Result.Scale, 3);
			return Result;
		}
		internal void Update() { (Min, Max) = mMeshImport.Bounds(Mesh, Matrix); }
		internal void Transform(Matrix4x4 Value)
		{
			var B = mMeshImport.Bounds(Mesh, Value);
			if (!float.IsFinite(B.Min.Length() + B.Max.Length()) || B.Min.Length() > 1e6f || B.Max.Length() > 1e6f || !Matrix4x4.Invert(Value, out _)) { Error = "The mesh transformation is outside the supported range."; return; }
			Matrix = Value;
			Min = B.Min;
			Max = B.Max;
			Error = "";
		}
		internal tBool Fits => Min.X >= -Edge / 2f - .5f && Min.Y >= -Edge / 2f - .5f && Min.Z >= -Edge / 2f - .5f && Max.X <= Edge / 2f - .5f && Max.Y <= Edge / 2f - .5f && Max.Z <= Edge / 2f - .5f;
	}
	internal sealed class tDrag
	{
		internal Matrix4x4 Before;
		internal Vector3 Start;
		internal Vector3 Min;
		internal Vector3 Max;
		internal Vector3 Pivot;
		internal tInt32 Pane;
		internal tInt32 U;
		internal tInt32 V;
		internal tInt32 H;
		internal tInt32 K;
		internal tBool Rotate;
	}
	internal static void Request(tWindowState S)
	{
		mVoxelEditorFiles.CancelInteraction(S);
		S.File.Dialog = mVoxelEditorFiles.tDialog.ImportMesh;
		S.File.Error = "";
		S.RequestedFocus = new("mesh-import-path");
	}
	internal static tBool Open(tWindowState S, tText PathName)
	{
		try
		{
			PathName = System.IO.Path.GetFullPath(PathName.Trim().Trim('"'));
			var Mesh = mMeshImport.Load(PathName);
			var RequestedEdge = S.Settings.Edge;
			if (S.WorkspaceTab == mVoxelWorkspace.tTab.Library && int.TryParse(S.Library.Edge, out var LibraryEdge) && mVoxelSprite.IsEdge(LibraryEdge)) { RequestedEdge = LibraryEdge; }
			var Edge = mVoxelSprite.IsEdge(RequestedEdge) ? Math.Max(8, RequestedEdge) : 32;
			var Draft = new tSession { Mesh = Mesh, Path = PathName, Edges = Contours(Mesh), Edge = Edge, YUp = System.IO.Path.GetExtension(PathName).Equals(".glb", StringComparison.OrdinalIgnoreCase) || System.IO.Path.GetExtension(PathName).Equals(".gltf", StringComparison.OrdinalIgnoreCase) };
			Fit(Draft);
			var Directory = S.WorkspaceTab == mVoxelWorkspace.tTab.Library && S.Library.Directory.Length > 0 ? S.Library.Directory : S.File.AssetsDirectory;
			mVoxelEditorFiles.Cancel(S);
			mVoxelDocuments.Add(S, mVoxelSprite.Create(Edge), null, aDirectory: Directory);
			S.MeshImport = Draft;
			S.Settings.QuadView = true;
			S.MouseTools.Mode = mVoxelMouseTools.tMode.Edit;
			S.Editor.ViewCenter = V3();
			mVoxelMouseBindings.LoadDefaults(S);
			mVoxelDocuments.Capture(S);
			return true;
		}
		catch (Exception Error) when (Error is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
		{ S.File.Error = Error.Message; return false; }
	}
	internal static void Fit(tSession M)
	{
		var Center = (M.Mesh.Min + M.Mesh.Max) / 2;
		var Extent = M.Mesh.Max - M.Mesh.Min;
		var Scale = (M.Edge - 2) / MathF.Max(Extent.X, MathF.Max(Extent.Y, Extent.Z));
		M.Matrix = Matrix4x4.CreateTranslation(-Center) * Matrix4x4.CreateScale(Scale) * (M.YUp ? Matrix4x4.CreateRotationX(MathF.PI / 2) : Matrix4x4.Identity);
		M.Update();
		M.Error = "";
	}
	private static tEdge[] Contours(mMeshImport.tMesh Mesh)
	{
		var Edges = new Dictionary<(Vector3 A, Vector3 B), tEdge>();
		int Compare(Vector3 A, Vector3 B) => A.X != B.X ? A.X.CompareTo(B.X) : A.Y != B.Y ? A.Y.CompareTo(B.Y) : A.Z.CompareTo(B.Z);
		
		foreach (var T in Mesh.Triangles)
		{
			var Cross = Vector3.Cross(T.B - T.A, T.C - T.A);
			if (Cross.LengthSquared() < 1e-20f) { continue; }
			var N = Vector3.Normalize(Cross);
			
			foreach (var (A, B) in new[] { (T.A, T.B), (T.B, T.C), (T.C, T.A) })
			{
				var Key = Compare(A, B) <= 0 ? (A, B) : (B, A);
				
				if (Edges.TryGetValue(Key, out var Old)) { Edges[Key] = Old with { Other = N, Feature = Old.Feature || MathF.Abs(Vector3.Dot(Old.Normal, N)) < .999f }; }
				else { Edges.Add(Key, new(Key.Item1, Key.Item2, N, Vector3.Zero, false)); }
			}
		}
		
		// Boundary and crease edges form the contour, with coplanar diagonals removed.
		var Counts = new Dictionary<(Vector3, Vector3), int>();
		
		foreach (var T in Mesh.Triangles)
		foreach (var (A, B) in new[] { (T.A, T.B), (T.B, T.C), (T.C, T.A) }) { var Key = Compare(A, B) <= 0 ? (A, B) : (B, A); Counts[Key] = Counts.GetValueOrDefault(Key) + 1; }
		
		return Edges.Select(E => E.Value with { Feature = E.Value.Feature || Counts.GetValueOrDefault(E.Key) != 2 }).ToArray();
	}
	internal static void Tick(tWindowState S)
	{
		if (S.MeshImport is not { } M) { return; }
		
		if (M.Job is { IsCompleted: true } Job)
		{
			M.Job = null;
			M.Cancel?.Dispose();
			M.Cancel = null;
			
			try
			{
				var Voxels = Job.GetAwaiter().GetResult();
				mVoxelHistory.Begin(S);
				S.Editor.TargetBlock = Voxels;
				S.Selection = new();
				S.MeshImport = null;
				S.File.Error = "";
				mVoxelHistory.Commit(S);
				mVoxelDocuments.Capture(S);
				return;
			}
			catch (OperationCanceledException) { M.Error = "Voxelization canceled. The mesh remains editable."; }
			catch (Exception Error) when (Error is ArgumentException or InvalidDataException or IOException) { M.Error = Error.Message; }
		}
	}

	internal static void Draw(mRef.tRef<tUIPanel> Panel, tWindowState S)
	{
		var M = S.MeshImport!;
		Panel.AddText("3D MESH IMPORT", T => T with { Color = new(80, 200, 255) });
		Panel.AddText(System.IO.Path.GetFileName(M.Path));
		Panel.AddText($"{M.Mesh.Triangles.Length} triangles");
		
		if (M.Job != null)
		{
			Panel.AddText($"Voxelizing: {M.Progress * 100:0}%");
			if (mVoxelChrome.Button(Panel, S, "mesh-stop", mVoxelIcons.tIcon.Stop, "Stop voxelization", "Stop voxelization | Esc")) { M.Cancel!.Cancel(); }
			return;
		}
		
		var Aborted = false;
		
		Panel.AddListH(
			T => T with { MinSpacing = 6 },
			Row =>
			{
				if (mVoxelChrome.Button(Row, S, "mesh-voxelize", mVoxelIcons.tIcon.Voxelize, "Voxelize", "Voxelize mesh | Enter", aCaption: "Voxelize")) { StartVoxelize(S); }
				if (mVoxelChrome.Button(Row, S, "mesh-cancel", mVoxelIcons.tIcon.Close, "Cancel import", "Discard mesh import | Esc")) { CancelImport(S); Aborted = true; }
			}
		);
		
		if (Aborted || M.Job != null) { return; }
		if (S.File.Error.Length > 0) { Text(Panel, S.File.Error); }
		
		Panel.AddListH(
			T => T with { MinSpacing = 4 },
			Row =>
			{
				foreach (var Edge in new[] { 16, 32, 64, 128, 256 })
				{ if (Row.AddButton(new("mesh-grid-" + Edge), Edge.ToString())) { End(S, false); M.Edge = Edge; S.Editor.TargetBlock = mVoxelSprite.Create(Edge); S.Selection = new(); } }
			}
		);
		
		if (mVoxelChrome.Button(Panel, S, "mesh-up", mVoxelIcons.tIcon.Axis, "Source up: " + (M.YUp ? "Y" : "Z"), "Switch the source up axis", aCaption: M.YUp ? "Y up" : "Z up")) { M.YUp = !M.YUp; Fit(M); }
		if (mVoxelChrome.Button(Panel, S, "mesh-fit", mVoxelIcons.tIcon.Fit, "Fit mesh to grid", "Fit mesh to grid")) { Fit(M); }
		Panel.AddText($"Size: {M.Max.X - M.Min.X:0.#} x {M.Max.Y - M.Min.Y:0.#} x {M.Max.Z - M.Min.Z:0.#}");
		if (mVoxelChrome.Button(Panel, S, "mesh-fill", M.Fill ? mVoxelIcons.tIcon.Solid : mVoxelIcons.tIcon.Wireframe, M.Fill ? "Fill closed meshes" : "Surface only", "Toggle filling the interior of closed meshes", M.Fill, aCaption: M.Fill ? "Solid" : "Surface only")) { M.Fill = !M.Fill; }
		if (!M.Fits) { Panel.AddText("Mesh exceeds grid. Fit or resize.", T => T with { Color = new(255, 120, 80) }); }
		Panel.AddText("Rotate XYZ (degrees)");
		Inputs(Panel, "rotate", M.Rotate);
		if (mVoxelChrome.Button(Panel, S, "mesh-rotate", mVoxelIcons.tIcon.Rotate, "Apply rotation", "Apply rotation | Enter")) { Numeric(S, true); }
		Panel.AddText("Scale XYZ (factors)");
		Inputs(Panel, "scale", M.Scale);
		if (mVoxelChrome.Button(Panel, S, "mesh-scale", mVoxelIcons.tIcon.Scale, "Apply scale", "Apply scale | Enter")) { Numeric(S, false); }

		foreach (var Note in M.Mesh.Notes) { Text(Panel, Note); }
		if (M.Error.Length > 0) { Text(Panel, M.Error); }
	}
	private static void Text(mRef.tRef<tUIPanel> Panel, tText Value) { for (var I = 0; I < Value.Length; I += 34) { Panel.AddText(Value.Substring(I, Math.Min(34, Value.Length - I))); } }
	private static void Inputs(mRef.tRef<tUIPanel> Panel, tText Kind, tText[] Values) => Panel.AddListH(T => T with { MinSpacing = 3 }, Row => { for (var I = 0; I < 3; I++) { Row.AddTextInput(new("mesh-value-" + Kind + "-" + I), ref Values[I], "XYZ"[I].ToString(), T => T with { Length = 86 }); } });
	internal static void Numeric(tWindowState S, tBool Rotate)
	{
		var M = S.MeshImport!;
		if (M.Job != null) { return; }
		var Fields = Rotate ? M.Rotate : M.Scale;
		var V = new Vector3();
		for (var I = 0; I < 3; I++) { if (!mVoxelSelection.Number(Fields[I], out var Value) || MathF.Abs(Value) > 10000 || !Rotate && Value <= 0) { M.Error = "Enter valid angles or positive scale factors."; return; } V[I] = Value; }
		var Linear = Rotate ? Matrix4x4.CreateRotationX(V.X * MathF.PI / 180) * Matrix4x4.CreateRotationY(V.Y * MathF.PI / 180) * Matrix4x4.CreateRotationZ(V.Z * MathF.PI / 180) : Matrix4x4.CreateScale(V);
		var Center = (M.Min + M.Max) / 2;
		M.Transform(M.Matrix * Matrix4x4.CreateTranslation(-Center) * Linear * Matrix4x4.CreateTranslation(Center));
	}
	internal static void StartVoxelize(tWindowState S)
	{
		var M = S.MeshImport!;
		End(S, true);
		if (M.Job != null) { return; }
		if (!M.Fits) { M.Error = "Fit the complete mesh inside the grid before voxelizing."; return; }
		M.Cancel = new();
		M.Progress = 0;
		M.Error = "";
		var Matrix = M.Matrix;
		var Edge = M.Edge;
		var Fill = M.Fill;
		var Token = M.Cancel.Token;
		M.Job = Task.Run(() => mMeshImport.Voxelize(M.Mesh, Matrix, Edge, Fill, Token, P => M.Progress = P), Token);
	}
	internal static void CancelImport(tWindowState S)
	{
		mVoxelPointer.Cancel(S);
		S.MeshImport = null;
		mVoxelDocuments.RemoveActive(S);
		S.ClearTextFocus = true;
	}

	internal static void End(tWindowState S, tBool Apply)
	{
		if (S.MeshImport is not { Drag: { } Drag } M) { return; }
		M.Drag = null;
		if (!Apply) { M.Matrix = Drag.Before; M.Update(); }
	}
	internal static tBool Drop(tWindowState S, SDL.Event E)
	{
		if ((SDL.EventType)E.Type != SDL.EventType.DropFile) { return false; }
		var PathName = System.Runtime.InteropServices.Marshal.PtrToStringUTF8(E.Drop.Data);
		if (PathName != null) { OpenDropped(S, PathName); }
		return true;
	}
	internal static void OpenDropped(tWindowState S, tText PathName)
	{
		if (mMeshImport.IsMesh(PathName)) { if (!Open(S, PathName)) { S.File.MeshPath = PathName; S.File.Dialog = mVoxelEditorFiles.tDialog.ImportMesh; } }
		else { mVoxelEditorFiles.OpenPath(S, PathName); }
	}
}