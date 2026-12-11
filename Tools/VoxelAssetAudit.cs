// Run with: dotnet run --file Tools/VoxelAssetAudit.cs -p:OutputType=Exe -- <workspace> --catalog-hashes
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

class VoxelAssetAudit
{
	static readonly Regex Legacy = new Regex(@"\.(vxx|v\d+)$", RegexOptions.IgnoreCase);
	static int Models;
	static int Packed;
	static int Catalogs;
	static int Scenes;
	static bool CatalogHashes;
	static readonly List<string> Errors = new List<string>();
	static int Edge(byte[] data, string path)
	{
		using var input = new MemoryStream(data, false);
		using var reader = new BinaryReader(input);
		if (!reader.ReadBytes(4).AsSpan().SequenceEqual("VAN2"u8)) throw new InvalidDataException("Invalid VAN header: " + path);
		int x = reader.ReadUInt16();
		int y = reader.ReadUInt16();
		int z = reader.ReadUInt16();
		if (x < 1 || x > 256 || (x & (x - 1)) != 0 || x != y || y != z) throw new InvalidDataException("Unsupported VAN cube: " + path);
		float fps = reader.ReadSingle();
		int mode = reader.ReadByte();
		int frames = reader.ReadInt32();
		int c1 = reader.ReadByte();
		int c2 = reader.ReadByte();
		int smooth = reader.ReadByte();
		int[] size = [reader.ReadUInt16(), reader.ReadUInt16(), reader.ReadUInt16()];
		for (int axis = 0; axis < 3; axis++) reader.ReadInt16(); // Offset relative to the origin.
		int center = reader.ReadByte();
		if (!float.IsFinite(fps) || fps <= 0 || mode > 3 || frames <= 0 || frames > (data.Length - input.Position) / 6 || c1 < 1 || c1 > 125 || c2 < 1 || c2 > 125 || smooth > 5 || center > 1) throw new InvalidDataException("Invalid VAN metadata: " + path);
		if (!size.All(n => n == 0) && size.Any(n => n == 0 || n > x)) throw new InvalidDataException("Invalid VAN box size: " + path);
		
		for (int frame = 0; frame < frames; frame++)
		{
			int back = reader.ReadByte();
			int length = reader.ReadInt32();
			if (back > frame || length <= 0 || length > input.Length - input.Position) throw new InvalidDataException("Invalid VAN frame: " + path);
			long end = input.Position + length;
			int count = 0;
			int last = -1;
			
			while (input.Position < end)
			{
				int value = reader.ReadByte();
				int run = 1;
				
				if (value == 128)
				{
					if (input.Position == end) throw new InvalidDataException("Truncated RLE: " + path);
					int n = reader.ReadByte();
					if (n != 0) { if (last < 0) throw new InvalidDataException("RLE without literal: " + path); value = last; run = n + 2; }
				}
				
				last = value;
				count += run;
				if (count > x*x*x) throw new InvalidDataException("RLE overflow: " + path);
			}
			
			if (count != x*x*x) throw new InvalidDataException("Incomplete cube: " + path);
		}
		
		if (input.Position != input.Length) throw new InvalidDataException("Trailing VAN data: " + path);
		return x;
	}
	static IEnumerable<string> Files(string root)
	{
		foreach (var p in Directory.EnumerateFiles(root)) yield return p;
		
		foreach (var d in Directory.EnumerateDirectories(root))
		{
			if (new[] { ".git", "GUI_Lib", "bin", "obj", "__pycache__" }.Contains(Path.GetFileName(d))) continue;
			foreach (var p in Files(d)) yield return p;
		}
	}
	static void Catalog(string path)
	{
		using (var json = JsonDocument.Parse(File.ReadAllText(path)))
		{
			JsonElement assets;
			if (json.RootElement.ValueKind != JsonValueKind.Object || !json.RootElement.TryGetProperty("assets", out assets) || assets.ValueKind != JsonValueKind.Array) return;
			Catalogs++;
			
			foreach (var asset in assets.EnumerateArray())
			{
				JsonElement file;
				if (!asset.TryGetProperty("file", out file)) continue;
				string name = file.GetString()!;
				string full = Path.Combine(Path.GetDirectoryName(path)!, name);
				if (!File.Exists(full)) { Errors.Add("Missing catalog file: " + full); continue; }
				if (Legacy.IsMatch(name)) { Errors.Add("Legacy catalog reference: " + full); continue; }
				if (!name.EndsWith(".van", StringComparison.OrdinalIgnoreCase)) continue;
				var bytes = File.ReadAllBytes(full);
				int edge = Edge(bytes, full);
				JsonElement stored;
				if (asset.TryGetProperty("edge", out stored) && stored.GetInt32() != edge) Errors.Add("Catalog edge mismatch: " + full);
				if (CatalogHashes && asset.TryGetProperty("sha256", out stored) && !Convert.ToHexString(SHA256.HashData(bytes)).Equals(stored.GetString(), StringComparison.OrdinalIgnoreCase)) Errors.Add("Catalog hash mismatch: " + full);
			}
		}
	}
	static int Main(string[] args)
	{
		CatalogHashes = args.Contains("--catalog-hashes");
		string root = Path.GetFullPath(args.Length == 0 ? @"D:\Projekte\VoxelGames" : args[0]);
		
		foreach (var path in Files(root))
		{
			try
			{
				string ext = Path.GetExtension(path).ToLowerInvariant();
				if (Legacy.IsMatch(path)) Errors.Add("Legacy model remains: " + path);
				if (ext == ".van") { Edge(File.ReadAllBytes(path), path); Models++; }
				if (ext == ".json") Catalog(path);
				
				if (ext == ".venv" || ext == ".vgrp")
				{
					if (Regex.IsMatch(File.ReadAllText(path), @"\.(vxx|v\d+)\b")) Errors.Add("Legacy scene reference: " + path);
					Scenes++;
				}
				
				if (ext == ".zip")
				{
					using (var zip = ZipFile.OpenRead(path)) foreach (var entry in zip.Entries)
					{
						if (Legacy.IsMatch(entry.FullName)) Errors.Add("Legacy archive entry: " + path + " / " + entry.FullName);
						if (!entry.FullName.EndsWith(".van", StringComparison.OrdinalIgnoreCase)) continue;
						using (var input = entry.Open()) using (var output = new MemoryStream()) { input.CopyTo(output); Edge(output.ToArray(), path + " / " + entry.FullName); Packed++; }
					}
				}
			}
			catch (Exception error) { Errors.Add(path + ": " + error.Message); }
		}
		
		foreach (var error in Errors) Console.Error.WriteLine(error);
		Console.WriteLine("Audited " + Models + " VAN files, " + Packed + " archived VAN files, " + Catalogs + " catalogs and " + Scenes + " scenes/groups; errors=" + Errors.Count);
		return Errors.Count == 0 ? 0 : 1;
	}
}