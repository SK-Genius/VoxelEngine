using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;

public static partial class mMeshImport
{
	private static tInt32 Int(JsonElement E, tText Key, tInt32 Default = 0) => E.TryGetProperty(Key, out var V) ? V.GetInt32() : Default;
	private static tMesh LoadGltf(tText PathName)
	{
		var Data = File.ReadAllBytes(PathName);
		tNat8[]? Bin = null;
		ReadOnlyMemory<tNat8> Json = Data;
		
		if (Path.GetExtension(PathName).Equals(".glb", StringComparison.OrdinalIgnoreCase))
		{
			if (Data.Length < 20 || BitConverter.ToUInt32(Data, 0) != 0x46546c67 || BitConverter.ToUInt32(Data, 4) != 2 || BitConverter.ToUInt32(Data, 8) != Data.Length) { throw new InvalidDataException("Invalid GLB 2.0 header."); }
			var Offset = 12;
			Json = default;
			
			while (Offset < Data.Length)
			{
				if (Offset > Data.Length - 8) { throw new InvalidDataException("Truncated GLB chunk."); }
				var Length = checked((tInt32)BitConverter.ToUInt32(Data, Offset));
				var Type = BitConverter.ToUInt32(Data, Offset + 4);
				Offset += 8;
				if (Length < 0 || Length % 4 != 0 || Length > Data.Length - Offset) { throw new InvalidDataException("Invalid GLB chunk length."); }
				if (Type == 0x4e4f534a) { if (!Json.IsEmpty || Offset != 20) { throw new InvalidDataException("Invalid GLB JSON chunk order."); } Json = Data.AsMemory(Offset, Length); }
				if (Type == 0x004e4942) { if (Bin != null) { throw new InvalidDataException("Duplicate GLB binary chunk."); } Bin = Data.AsSpan(Offset, Length).ToArray(); }
				Offset += Length;
			}
			
			if (Json.IsEmpty) { throw new InvalidDataException("GLB JSON chunk missing."); }
		}
		
		using var Document = JsonDocument.Parse(Json);
		var Root = Document.RootElement;
		if (Root.GetProperty("asset").GetProperty("version").GetString() != "2.0") { throw new InvalidDataException("Only glTF 2.0 is supported."); }
		if (Root.TryGetProperty("extensionsRequired", out var Required) && Required.EnumerateArray().Any(E => E.GetString() != "KHR_mesh_quantization")) { throw new InvalidDataException("The mesh requires an unsupported glTF extension. Export an uncompressed glTF 2.0 mesh."); }
		
		var Buffers = Root.GetProperty("buffers").EnumerateArray().Select(
			(E, I) =>
			{
				tNat8[] B;
				
				if (!E.TryGetProperty("uri", out var Uri)) { B = I == 0 && Bin != null ? Bin : throw new InvalidDataException("glTF buffer URI missing."); }
				else
				{
					var Text = Uri.GetString()!;
					
					if (Text.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) { var Comma = Text.IndexOf(','); if (Comma < 0 || !Text[..Comma].EndsWith(";base64")) { throw new InvalidDataException("Only base64 data buffers are supported."); } B = Convert.FromBase64String(Text[(Comma + 1)..]); }
					else { if (System.Uri.TryCreate(Text, UriKind.Absolute, out _)) { throw new InvalidDataException("glTF buffers must be local files."); } B = File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(PathName)!, System.Uri.UnescapeDataString(Text))); }
				}
				
				if (B.Length < Int(E, "byteLength")) { throw new InvalidDataException("Truncated glTF buffer."); }
				return B;
			}
		).ToArray();
		
		var Views = Root.TryGetProperty("bufferViews", out var BV) ? BV.EnumerateArray().ToArray() : [];
		var Accessors = Root.GetProperty("accessors").EnumerateArray().ToArray();
		var Cache = new Dictionary<tInt32, tReal32[][]>();
		
		tReal32[][] Access(tInt32 Index)
		{
			if (Cache.TryGetValue(Index, out var Known)) { return Known; }
			var A = Accessors[Index];
			var Components = A.GetProperty("type").GetString() switch { "SCALAR" => 1, "VEC2" => 2, "VEC3" => 3, "VEC4" => 4, _ => throw new InvalidDataException("Unsupported mesh accessor type.") };
			var Count = Int(A, "count");
			if (Count < 0 || Count > 3_000_000) { throw new InvalidDataException("Accessor count exceeds mesh limits."); }
			var Type = Int(A, "componentType");
			var Normalize = A.TryGetProperty("normalized", out var Norm) && Norm.GetBoolean();
			var Values = Enumerable.Range(0, Count).Select(_ => new tReal32[Components]).ToArray();
			
			void Read(tInt32 ViewIndex, tInt32 ByteOffset, tInt32 N, tInt32 ComponentType, tBool Strided, Action<tInt32, tInt32, tReal32> Set)
			{
				var View = Views[ViewIndex];
				var Buffer = Buffers[Int(View, "buffer")];
				var Bytes = ComponentType switch { 5120 or 5121 => 1, 5122 or 5123 => 2, 5125 or 5126 => 4, _ => throw new InvalidDataException("Unsupported accessor component type.") };
				var Width = Strided ? Components : 1;
				var Stride = Strided ? Int(View, "byteStride", Bytes * Width) : Bytes;
				var Start = checked(Int(View, "byteOffset") + ByteOffset);
				var End = checked((long)Start + (long)Math.Max(0, N - 1) * Stride + (N == 0 ? 0 : Width * Bytes));
				if (ByteOffset < 0 || Stride < Width * Bytes || Start < 0 || End > Buffer.Length || End > (long)Int(View, "byteOffset") + Int(View, "byteLength")) { throw new InvalidDataException("Accessor is outside its buffer view."); }
				
				for (var I = 0; I < N; I++)
				for (var C = 0; C < Width; C++)
				{
					var O = Start + I * Stride + C * Bytes;
					tReal32 Value = ComponentType switch { 5120 => (sbyte)Buffer[O], 5121 => Buffer[O], 5122 => BinaryPrimitives.ReadInt16LittleEndian(Buffer.AsSpan(O)), 5123 => BinaryPrimitives.ReadUInt16LittleEndian(Buffer.AsSpan(O)), 5125 => BinaryPrimitives.ReadUInt32LittleEndian(Buffer.AsSpan(O)), _ => BitConverter.ToSingle(Buffer, O) };
					if (Normalize && Strided) { Value = ComponentType switch { 5120 => MathF.Max(-1, Value / 127), 5121 => Value / 255, 5122 => MathF.Max(-1, Value / 32767), 5123 => Value / 65535, _ => Value }; }
					Set(I, C, Value);
				}
			}
			
			if (A.TryGetProperty("bufferView", out var BaseView)) { Read(BaseView.GetInt32(), Int(A, "byteOffset"), Count, Type, true, (I, C, V) => Values[I][C] = V); }
			
			if (A.TryGetProperty("sparse", out var Sparse))
			{
				var N = Int(Sparse, "count");
				if (N < 0 || N > Count) { throw new InvalidDataException("Invalid sparse accessor count."); }
				var Indices = Sparse.GetProperty("indices");
				var SV = Sparse.GetProperty("values");
				var Targets = new tInt32[N];
				Read(Int(Indices, "bufferView"), Int(Indices, "byteOffset"), N, Int(Indices, "componentType"), false, (I, C, V) => Targets[I] = checked((tInt32)V));
				Read(Int(SV, "bufferView"), Int(SV, "byteOffset"), N, Type, true, (I, C, V) => Values[Targets[I]][C] = V);
			}
			
			Cache[Index] = Values;
			return Values;
		}
		
		var Meshes = Root.GetProperty("meshes").EnumerateArray().ToArray();
		var Nodes = Root.TryGetProperty("nodes", out var NS) ? NS.EnumerateArray().ToArray() : [];
		var Materials = Root.TryGetProperty("materials", out var MS) ? MS.EnumerateArray().ToArray() : [];
		var Notes = new List<tText>();
		var Triangles = new List<tTriangle>();
		
		void Mesh(tInt32 Index, Matrix4x4 Matrix)
		{
			foreach (var P in Meshes[Index].GetProperty("primitives").EnumerateArray())
			{
				var Mode = Int(P, "mode", 4);
				if (Mode < 4 || Mode > 6) { Notes.Add("Point/line primitives were skipped."); continue; }
				var Attributes = P.GetProperty("attributes");
				var Positions = Access(Int(Attributes, "POSITION", -1));
				if (Positions.Any(V => V.Length != 3)) { throw new InvalidDataException("Positions require VEC3 accessors."); }
				var Colors = Attributes.TryGetProperty("COLOR_0", out var CI) ? Access(CI.GetInt32()) : null;
				
				if (P.TryGetProperty("indices", out var IndexAccessor))
				{
					var IndexSpec = Accessors[IndexAccessor.GetInt32()];
					if (IndexSpec.GetProperty("type").GetString() != "SCALAR" || Int(IndexSpec, "componentType") is not (5121 or 5123 or 5125) || IndexSpec.TryGetProperty("normalized", out var NI) && NI.GetBoolean()) { throw new InvalidDataException("Triangle indices require an unsigned, unnormalized SCALAR accessor."); }
				}
				
				var Indices = P.TryGetProperty("indices", out var II) ? Access(II.GetInt32()).Select(V => checked((tInt32)V[0])).ToArray() : Enumerable.Range(0, Positions.Length).ToArray();
				var Color = Vector4.One;
				var AlphaMode = P.TryGetProperty("material", out var AM) && Materials[AM.GetInt32()].TryGetProperty("alphaMode", out var AV) ? AV.GetString() : "OPAQUE";
				
				if (P.TryGetProperty("material", out var MI) && Materials[MI.GetInt32()].TryGetProperty("pbrMetallicRoughness", out var Pbr))
				{
					if (Pbr.TryGetProperty("baseColorFactor", out var BC)) { var V = BC.EnumerateArray().Select(X => X.GetSingle()).ToArray(); Color = new(V[0], V[1], V[2], V[3]); }
					if (Pbr.TryGetProperty("baseColorTexture", out _)) { Notes.Add("Texture images are not sampled; base material and vertex colors are imported."); }
				}
				
				void Triangle(tInt32 IA, tInt32 IB, tInt32 IC)
				{
					Vector3 Point(tInt32 I) { var V = Positions[I]; return Vector3.Transform(new Vector3(V[0], V[1], V[2]), Matrix); }
					Vector4 VertexColor(tInt32 I) { if (Colors == null) { return Vector4.One; } var V = Colors[I]; return new(V[0], V[1], V[2], V.Length > 3 ? V[3] : 1); }
					var Combined = Color * (VertexColor(IA) + VertexColor(IB) + VertexColor(IC)) / 3;
					if (AlphaMode == "OPAQUE") { Combined.W = 1; }
					if (AlphaMode == "MASK") { var Mat = Materials[P.GetProperty("material").GetInt32()]; var Cutoff = Mat.TryGetProperty("alphaCutoff", out var AC) ? AC.GetSingle() : .5f; Combined.W = Combined.W >= Cutoff ? 1 : 0; }
					Triangles.Add(new(Point(IA), Point(IB), Point(IC), Combined));
					if (Triangles.Count > 1_000_000) { throw new InvalidDataException("Mesh triangle limit exceeded."); }
				}
				
				if (Mode == 4 && Indices.Length % 3 != 0) { throw new InvalidDataException("Triangle index count must be divisible by three."); }
				for (var I = 0; I + 2 < Indices.Length; I += Mode == 4 ? 3 : 1) { Triangle(Indices[Mode == 6 ? 0 : I + (Mode == 5 && I % 2 != 0 ? 1 : 0)], Indices[Mode == 5 && I % 2 != 0 ? I : I + 1], Indices[I + 2]); }
			}
		}
		
		var Stack = new HashSet<tInt32>();
		
		void Node(tInt32 Index, Matrix4x4 Parent, tInt32 Depth)
		{
			if (Depth > 128 || !Stack.Add(Index)) { throw new InvalidDataException("Invalid glTF node hierarchy."); }
			var N = Nodes[Index];
			tReal32[] Array(tText Key, tReal32[] Default) => N.TryGetProperty(Key, out var A) ? A.EnumerateArray().Select(V => V.GetSingle()).ToArray() : Default;
			Matrix4x4 Local;
			
			if (N.TryGetProperty("matrix", out var M)) { var V = M.EnumerateArray().Select(X => X.GetSingle()).ToArray(); Local = new(V[0], V[1], V[2], V[3], V[4], V[5], V[6], V[7], V[8], V[9], V[10], V[11], V[12], V[13], V[14], V[15]); }
			else { var T = Array("translation", [0, 0, 0]); var S = Array("scale", [1, 1, 1]); var R = Array("rotation", [0, 0, 0, 1]); Local = Matrix4x4.CreateScale(S[0], S[1], S[2]) * Matrix4x4.CreateFromQuaternion(new(R[0], R[1], R[2], R[3])) * Matrix4x4.CreateTranslation(T[0], T[1], T[2]); }
			
			var World = Local * Parent;
			if (N.TryGetProperty("mesh", out var MeshIndex)) { Mesh(MeshIndex.GetInt32(), World); }
			if (N.TryGetProperty("skin", out _)) { Notes.Add("Skinned meshes use their unanimated mesh pose."); }
			if (N.TryGetProperty("children", out var Children)) { foreach (var Child in Children.EnumerateArray()) { Node(Child.GetInt32(), World, Depth + 1); } }
			Stack.Remove(Index);
		}
		
		if (Root.TryGetProperty("scenes", out var Scenes) && Scenes.GetArrayLength() > 0)
		{ foreach (var N in Scenes[Int(Root, "scene")].GetProperty("nodes").EnumerateArray()) { Node(N.GetInt32(), Matrix4x4.Identity, 0); } }
		else if (Nodes.Length > 0)
		{ var Children = Nodes.Where(N => N.TryGetProperty("children", out _)).SelectMany(N => N.GetProperty("children").EnumerateArray()).Select(N => N.GetInt32()).ToHashSet(); foreach (var I in Enumerable.Range(0, Nodes.Length).Where(I => !Children.Contains(I))) { Node(I, Matrix4x4.Identity, 0); } }
		else { for (var I = 0; I < Meshes.Length; I++) { Mesh(I, Matrix4x4.Identity); } }
		
		return new(Triangles, Notes);
	}
}