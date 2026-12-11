using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;

// Mesh import is a document conversion. It never produces render-time voxels.
public static partial class mMeshImport
{
	public readonly record struct tTriangle(Vector3 A, Vector3 B, Vector3 C, Vector4 Color);
	public sealed class tMesh
	{
		public readonly tTriangle[] Triangles;
		public readonly Vector3 Min;
		public readonly Vector3 Max;
		public readonly tText[] Notes;
		public tMesh(IEnumerable<tTriangle> aTriangles, IEnumerable<tText>? aNotes = null)
		{
			Triangles = aTriangles.ToArray();
			if (Triangles.Length == 0 || Triangles.Length > 1_000_000) { throw new InvalidDataException("The mesh must contain 1 to 1,000,000 triangles."); }
			Min = new(float.PositiveInfinity);
			Max = new(float.NegativeInfinity);
			
			foreach (var T in Triangles)
			{
				if (!float.IsFinite(T.Color.X) || !float.IsFinite(T.Color.Y) || !float.IsFinite(T.Color.Z) || !float.IsFinite(T.Color.W)) { throw new InvalidDataException("Mesh colors must be finite."); }
			}
			
			foreach (var T in Triangles)
			foreach (var P in new[] { T.A, T.B, T.C })
			{
				if (!Finite(P) || Vector3.Abs(P).Length() > 1e15f) { throw new InvalidDataException("Mesh coordinates must be finite and within the supported range."); }
				Min = Vector3.Min(Min, P);
				Max = Vector3.Max(Max, P);
			}
			
			if ((Max - Min).Length() < 1e-10f) { throw new InvalidDataException("The mesh has no spatial extent."); }
			Notes = aNotes?.Distinct().ToArray() ?? [];
		}
	}
	public static tBool IsMesh(tText aPath) => new[] { ".obj", ".glb", ".gltf" }.Contains(Path.GetExtension(aPath), StringComparer.OrdinalIgnoreCase);
	public static tMesh Load(tText aPath)
	{
		if (new FileInfo(aPath).Length > 256L * 1024 * 1024) { throw new InvalidDataException("Mesh files must be smaller than 256 MB."); }
		
		try { return Path.GetExtension(aPath).Equals(".obj", StringComparison.OrdinalIgnoreCase) ? LoadObj(aPath) : IsMesh(aPath) ? LoadGltf(aPath) : throw new InvalidDataException("Choose an OBJ, GLB or glTF mesh."); }
		catch (Exception Error) when (Error is FormatException or OverflowException or IndexOutOfRangeException or KeyNotFoundException or ArgumentException or InvalidOperationException or System.Text.Json.JsonException)
		{ throw new InvalidDataException("Invalid mesh data: " + Error.Message, Error); }
	}
	private static tBool Finite(Vector3 P) => float.IsFinite(P.X) && float.IsFinite(P.Y) && float.IsFinite(P.Z);
	private static tReal32 Number(tText Text) => float.Parse(Text, CultureInfo.InvariantCulture);
	private static tMesh LoadObj(tText PathName)
	{
		var Vertices = new List<Vector3>();
		var Colors = new List<Vector4>();
		var Triangles = new List<tTriangle>();
		var Materials = new Dictionary<tText, Vector4>();
		var Notes = new List<tText>();
		var Material = Vector4.One;
		var Pending = "";
		
		foreach (var Raw in File.ReadLines(PathName))
		{
			var Line = Pending + Raw.Split('#')[0].Trim();
			if (Line.EndsWith('\\')) { Pending = Line[..^1] + " "; continue; }
			Pending = "";
			var P = Line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
			if (P.Length == 0) { continue; }
			
			switch (P[0])
			{
				case "v":
				if (P.Length < 4 || Vertices.Count >= 3_000_000) { throw new InvalidDataException("Invalid vertex or vertex limit exceeded."); }
				Vertices.Add(new(Number(P[1]), Number(P[2]), Number(P[3])));
				Colors.Add(P.Length >= 7 ? new(Number(P[4]), Number(P[5]), Number(P[6]), 1) : Vector4.One);
				break;
				case "mtllib":
				var Mtl = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(PathName)!, string.Join(" ", P.Skip(1)));
				
				if (File.Exists(Mtl)) { LoadMtl(Mtl, Materials, Notes); }
				else { Notes.Add("Material library missing; using default colors."); }
				
				break;
				case "usemtl": Material = Materials.GetValueOrDefault(string.Join(" ", P.Skip(1)), Vector4.One);
				break;
				case "f":
				var Face = P.Skip(1).Select(
					Value =>
					{
						var I = int.Parse(Value.Split('/')[0], CultureInfo.InvariantCulture);
						I = I > 0 ? I - 1 : I < 0 ? Vertices.Count + I : -1;
						if (I < 0 || I >= Vertices.Count) { throw new InvalidDataException("OBJ face refers to a missing vertex."); }
						return I;
					}
				).ToList();
				
				Triangulate(Face, Vertices, Colors, Material, Triangles);
				if (Triangles.Count > 1_000_000) { throw new InvalidDataException("Mesh triangle limit exceeded."); }
				break;
				case "surf": case "curv": throw new InvalidDataException("Export OBJ curves and surfaces as a polygon mesh first.");
			}
		}
		
		return new(Triangles, Notes);
	}
	private static void LoadMtl(tText PathName, Dictionary<tText, Vector4> Materials, List<tText> Notes)
	{
		var Name = "";
		
		foreach (var Line in File.ReadLines(PathName))
		{
			var P = Line.Split('#')[0].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
			if (P.Length == 0) { continue; }
			if (P[0] == "newmtl") { Name = string.Join(" ", P.Skip(1)); Materials[Name] = Vector4.One; }
			if (P[0] == "Kd" && P.Length >= 4) { var C = Materials.GetValueOrDefault(Name, Vector4.One); Materials[Name] = new(Number(P[1]), Number(P[2]), Number(P[3]), C.W); }
			if ((P[0] == "d" || P[0] == "Tr") && P.Length >= 2) { var C = Materials.GetValueOrDefault(Name, Vector4.One); C.W = P[0] == "d" ? Number(P[1]) : 1 - Number(P[1]); Materials[Name] = C; }
			if (P[0] == "map_Kd") { Notes.Add("Texture images are not sampled; diffuse/material and vertex colors are imported."); }
		}
	}
	// Ear clipping also handles concave polygons; fan triangulation would fill holes.
	private static void Triangulate(List<tInt32> Face, List<Vector3> Vertices, List<Vector4> Colors, Vector4 Material, List<tTriangle> Output)
	{
		if (Face.Count > 3 && Face[0] == Face[^1]) { Face.RemoveAt(Face.Count - 1); }
		if (Face.Count < 3 || Face.Count > 10000) { throw new InvalidDataException("OBJ polygons require 3 to 10,000 vertices."); }
		var Normal = Vector3.Zero;
		for (var I = 0; I < Face.Count; I++) { Normal += Vector3.Cross(Vertices[Face[I]], Vertices[Face[(I + 1) % Face.Count]]); }
		var N = Vector3.Abs(Normal);
		var Axis = N.X >= N.Y && N.X >= N.Z ? 0 : N.Y >= N.Z ? 1 : 2;
		Vector2 Project(tInt32 I) { var V = Vertices[I]; return Axis == 0 ? new(V.Y, V.Z) : Axis == 1 ? new(V.Z, V.X) : new(V.X, V.Y); }
		tReal32 Cross(Vector2 A, Vector2 B, Vector2 C) => (B.X - A.X) * (C.Y - A.Y) - (B.Y - A.Y) * (C.X - A.X);
		var Sign = Math.Sign(Normal[Axis]);
		
		while (Face.Count > 3)
		{
			var Found = false;
			
			for (var I = 0; I < Face.Count; I++)
			{
				var A = Face[(I + Face.Count - 1) % Face.Count];
				var B = Face[I];
				var C = Face[(I + 1) % Face.Count];
				if (Cross(Project(A), Project(B), Project(C)) * Sign <= 1e-12f) { continue; }
				if (Face.Any(J => J != A && J != B && J != C && Cross(Project(A), Project(B), Project(J)) * Sign >= 0 && Cross(Project(B), Project(C), Project(J)) * Sign >= 0 && Cross(Project(C), Project(A), Project(J)) * Sign >= 0)) { continue; }
				Output.Add(new(Vertices[A], Vertices[B], Vertices[C], Material * (Colors[A] + Colors[B] + Colors[C]) / 3));
				Face.RemoveAt(I);
				Found = true;
				break;
			}
			
			if (!Found) { throw new InvalidDataException("OBJ polygon is degenerate or self-intersecting; triangulate it before exporting."); }
		}
		
		Output.Add(new(Vertices[Face[0]], Vertices[Face[1]], Vertices[Face[2]], Material * (Colors[Face[0]] + Colors[Face[1]] + Colors[Face[2]]) / 3));
	}
}