using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Threading;
using static mVoxelRenderer;

internal static class MeshImportChecks
{
	internal static tInt32 Run()
	{
		var Checks = 0;
		var Folder = Path.Combine(Path.GetTempPath(), "MeshImport-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);
		
		try
		{
			var Obj = Path.Combine(Folder, "cube.obj");
			File.WriteAllText(Path.Combine(Folder, "cube.mtl"), "newmtl red\nKd 1 0 0\nd 1\n");
			File.WriteAllText(Obj, "mtllib cube.mtl\nusemtl red\nv -1 -1 -1\nv 1 -1 -1\nv 1 1 -1\nv -1 1 -1\nv -1 -1 1\nv 1 -1 1\nv 1 1 1\nv -1 1 1\nf 1/1 4/4 3/3 2/2\nf -4 -3 -2 -1\nf 1 2 6 5\nf 4 8 7 3\nf 1 5 8 4\nf 2 3 7 6\n");
			var Mesh = mMeshImport.Load(Obj);
			Check(Mesh.Triangles.Length == 12 && Mesh.Min == new Vector3(-1) && Mesh.Max == new Vector3(1), "OBJ faces, slashed or negative indices failed.");
			Check(Mesh.Triangles.All(T => T.Color == new Vector4(1, 0, 0, 1)), "MTL diffuse color was lost.");
			var Surface = mMeshImport.Voxelize(Mesh, Matrix4x4.CreateScale(4), 16, false);
			var Solid = mMeshImport.Voxelize(Mesh, Matrix4x4.CreateScale(4), 16, true);
			Check(Surface[8, 8, 8].IsEmpty() && Solid[8, 8, 8] == RGB(4, 0, 0), "Closed-mesh fill did not fill only the interior using source material.");
			Check(Solid.Cast<tColor>().Count(C => !C.IsEmpty()) > Surface.Cast<tColor>().Count(C => !C.IsEmpty()) && Solid[0, 0, 0].IsEmpty(), "Volume fill filled outside the mesh.");
			Reject(() => mMeshImport.Voxelize(Mesh, Matrix4x4.CreateScale(100), 16));
			using var Cancel = new CancellationTokenSource();
			Cancel.Cancel();
			try { mMeshImport.Voxelize(Mesh, Matrix4x4.Identity, 16, Cancel: Cancel.Token); throw new Exception("Cancellation ignored."); } catch (OperationCanceledException) { Checks++; }
			var Concave = Path.Combine(Folder, "concave.obj");
			File.WriteAllText(Concave, "v 0 0 0\nv 3 0 0\nv 3 1 0\nv 1 1 0\nv 1 3 0\nv 0 3 0\nf 1 2 3 4 5 6\n");
			var L = mMeshImport.Load(Concave);
			var Area = L.Triangles.Sum(T => Vector3.Cross(T.B - T.A, T.C - T.A).Length() / 2);
			Check(L.Triangles.Length == 4 && MathF.Abs(Area - 5) < .001f, "Concave OBJ polygon was triangulated as a convex fan.");
			var Open = mMeshImport.Voxelize(L, Matrix4x4.Identity, 16, true);
			Check(Open[8, 8, 7].IsEmpty() && Open[10, 10, 8].IsEmpty(), "An open/concave mesh was incorrectly filled.");
			var Bytes = new byte[48];
			
			for (var I = 0; I < 3; I++)
			{
				var P = new[] { new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(0, 1, 0) }[I];
				Buffer.BlockCopy(BitConverter.GetBytes(P.X), 0, Bytes, I * 16, 4);
				Buffer.BlockCopy(BitConverter.GetBytes(P.Y), 0, Bytes, I * 16 + 4, 4);
				Buffer.BlockCopy(BitConverter.GetBytes(P.Z), 0, Bytes, I * 16 + 8, 4);
			}
			
			var Json = """
			{"asset":{"version":"2.0"},"buffers":[{"byteLength":48}],"bufferViews":[{"buffer":0,"byteOffset":0,"byteLength":48,"byteStride":16}],"accessors":[{"bufferView":0,"componentType":5126,"count":3,"type":"VEC3"}],"materials":[{"pbrMetallicRoughness":{"baseColorFactor":[0,1,0,1]}}],"meshes":[{"primitives":[{"attributes":{"POSITION":0},"material":0}]}],"nodes":[{"translation":[3,4,5],"children":[1]},{"mesh":0,"scale":[2,2,2]}],"scenes":[{"nodes":[0]}],"scene":0}
			""";
			
			var Glb = Path.Combine(Folder, "triangle.glb");
			var JsonBytes = Encoding.UTF8.GetBytes(Json);
			var Padded = (JsonBytes.Length + 3) & ~3;
			
			using (var Writer = new BinaryWriter(File.Create(Glb)))
			{
				Writer.Write(0x46546c67u);
				Writer.Write(2u);
				Writer.Write(12 + 8 + Padded + 8 + Bytes.Length);
				Writer.Write(Padded);
				Writer.Write(0x4e4f534au);
				Writer.Write(JsonBytes);
				for (var I = JsonBytes.Length; I < Padded; I++) { Writer.Write((byte)32); } Writer.Write(Bytes.Length);
				Writer.Write(0x004e4942u);
				Writer.Write(Bytes);
			}
			
			var G = mMeshImport.Load(Glb);
			Check(G.Triangles.Length == 1 && G.Min == new Vector3(3, 4, 5) && G.Max == new Vector3(5, 6, 5), "GLB stride, scene hierarchy or node transforms failed.");
			Check(G.Triangles[0].Color == new Vector4(0, 1, 0, 1), "GLB base material color was lost.");
			File.WriteAllBytes(Path.Combine(Folder, "data.bin"), Bytes);
			var Gltf = Path.Combine(Folder, "triangle.gltf");
			File.WriteAllText(Gltf, Json.Replace("\"byteLength\":48}", "\"byteLength\":48,\"uri\":\"data.bin\"}"));
			Check(mMeshImport.Load(Gltf).Min == G.Min, "External glTF buffers failed.");
			File.WriteAllText(Gltf, Json.Replace("\"byteLength\":48}", "\"byteLength\":48,\"uri\":\"data:application/octet-stream;base64," + Convert.ToBase64String(Bytes) + "\"}"));
			Check(mMeshImport.Load(Gltf).Max == G.Max, "glTF data URIs failed.");
			var Sparse = new byte[46];
			Sparse[0] = 1;
			Sparse[1] = 2;
			for (var I = 0; I < 6; I++) { Buffer.BlockCopy(BitConverter.GetBytes(I == 0 || I == 4 ? 1f : 0f), 0, Sparse, 4 + I * 4, 4); }
			for (var I = 0; I < 3; I++) { Sparse[28 + I * 4] = 255; Sparse[31 + I * 4] = 255; Buffer.BlockCopy(BitConverter.GetBytes((ushort)I), 0, Sparse, 40 + I * 2, 2); }
			
			var SparseJson = """
			{"asset":{"version":"2.0"},"buffers":[{"byteLength":46,"uri":"DATA"}],"bufferViews":[{"buffer":0,"byteOffset":0,"byteLength":2},{"buffer":0,"byteOffset":4,"byteLength":24},{"buffer":0,"byteOffset":28,"byteLength":12},{"buffer":0,"byteOffset":40,"byteLength":6}],"accessors":[{"componentType":5126,"count":3,"type":"VEC3","sparse":{"count":2,"indices":{"bufferView":0,"componentType":5121},"values":{"bufferView":1}}},{"bufferView":2,"componentType":5121,"normalized":true,"count":3,"type":"VEC4"},{"bufferView":3,"componentType":5123,"count":3,"type":"SCALAR"}],"meshes":[{"primitives":[{"attributes":{"POSITION":0,"COLOR_0":1},"indices":2}]}]}
			""";
			
			File.WriteAllText(Gltf, SparseJson.Replace("DATA", "data:application/octet-stream;base64," + Convert.ToBase64String(Sparse)));
			var SparseMesh = mMeshImport.Load(Gltf);
			Check(SparseMesh.Triangles[0].B == Vector3.UnitX && SparseMesh.Triangles[0].C == Vector3.UnitY && SparseMesh.Triangles[0].Color == new Vector4(1, 0, 0, 1), "Sparse positions, normalized colors or indexed triangles failed.");
			File.WriteAllBytes(Path.Combine(Folder, "bad.glb"), [1, 2, 3]);
			Reject(() => mMeshImport.Load(Path.Combine(Folder, "bad.glb")));
			File.WriteAllText(Path.Combine(Folder, "bad.obj"), "v 0 0 0\nf 0 1 2\n");
			Reject(() => mMeshImport.Load(Path.Combine(Folder, "bad.obj")));
		}
		finally { Directory.Delete(Folder, true); }
		
		return Checks;
		void Check(tBool V, tText Message) { if (!V) { throw new Exception(Message); } Checks++; }
		void Reject(Action Action) { try { Action(); } catch (Exception Error) when (Error is InvalidDataException or IOException or ArgumentException) { Checks++; return; } throw new Exception("Invalid mesh operation accepted."); }
	}
}