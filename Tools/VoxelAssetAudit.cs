// Run with: dnx cs-script.cli@4.9.6 -- Tools/VoxelAssetAudit.cs <workspace>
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
	static readonly Regex Legacy = new Regex(@"\.v\d+$", RegexOptions.IgnoreCase);
	static int Models;
	static int Packed;
	static int Catalogs;
	static int Scenes;
	static bool CatalogHashes;
	static readonly List<string> Errors = new List<string>();
	static int Edge(byte[] data, string path)
	{
		if (data.Length < 9) throw new InvalidDataException("Missing VXX header/payload/footer: " + path);
		int x = data[0] | data[1] << 8;
		int y = data[2] | data[3] << 8;
		int z = data[4] | data[5] << 8;
		if (x < 1 || x > 256 || (x & (x - 1)) != 0 || x != y || y != z) throw new InvalidDataException("Unsupported VXX cube: " + path);
		bool extended = (data[data.Length-1] & 128) != 0;
		int end = data.Length - (extended ? 3 : 2);
		if (extended && (data[data.Length-3] < 2 || data[data.Length-3] > 5 || (data[data.Length-2] & 128) == 0)) throw new InvalidDataException("Invalid smoothing mode: " + path);
		if ((data[data.Length-2] & 127) < 1 || (data[data.Length-2] & 127) > 125 || (data[data.Length-1] & 127) < 1 || (data[data.Length-1] & 127) > 125) throw new InvalidDataException("Invalid materials: " + path);
		int count = 0;
		int last = -1;
		
		for (int i = 6; i < end; i++)
		{
			int value = data[i];
			int run = 1;
			
			if (value == 128)
			{
				if (++i >= end) throw new InvalidDataException("Truncated RLE: " + path);
				int n = data[i];
				if (n != 0) { if (last < 0) throw new InvalidDataException("RLE without literal: " + path); value = last; run = n + 2; }
			}
			
			last = value;
			count += run;
			if (count > x*x*x) throw new InvalidDataException("RLE overflow: " + path);
		}
		
		if (count != x*x*x) throw new InvalidDataException("Incomplete cube: " + path);
		return x;
	}
	static IEnumerable<string> Files(string root)
	{
		foreach (var p in Directory.EnumerateFiles(root)) yield return p;
		
		foreach (var d in Directory.EnumerateDirectories(root))
		{
			if (new[] { ".git", "bin", "obj", "__pycache__" }.Contains(Path.GetFileName(d))) continue;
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
				string name = file.GetString();
				string full = Path.Combine(Path.GetDirectoryName(path), name);
				if (!File.Exists(full)) { Errors.Add("Missing catalog file: " + full); continue; }
				if (Legacy.IsMatch(name)) { Errors.Add("Legacy catalog reference: " + full); continue; }
				if (!name.EndsWith(".vxx", StringComparison.OrdinalIgnoreCase)) continue;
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
				if (ext == ".vxx") { Edge(File.ReadAllBytes(path), path); Models++; }
				if (ext == ".json") Catalog(path);
				
				if (ext == ".venv" || ext == ".vgrp")
				{
					if (Regex.IsMatch(File.ReadAllText(path), @"\.v\d+\b")) Errors.Add("Legacy scene reference: " + path);
					Scenes++;
				}
				
				if (ext == ".zip")
				{
					using (var zip = ZipFile.OpenRead(path)) foreach (var entry in zip.Entries)
					{
						if (Legacy.IsMatch(entry.FullName)) Errors.Add("Legacy archive entry: " + path + " / " + entry.FullName);
						if (!entry.FullName.EndsWith(".vxx", StringComparison.OrdinalIgnoreCase)) continue;
						using (var input = entry.Open()) using (var output = new MemoryStream()) { input.CopyTo(output); Edge(output.ToArray(), path + " / " + entry.FullName); Packed++; }
					}
				}
			}
			catch (Exception error) { Errors.Add(path + ": " + error.Message); }
		}
		
		foreach (var error in Errors) Console.Error.WriteLine(error);
		Console.WriteLine("Audited " + Models + " VXX files, " + Packed + " archived VXX files, " + Catalogs + " catalogs and " + Scenes + " scenes/groups; errors=" + Errors.Count);
		return Errors.Count == 0 ? 0 : 1;
	}
}
