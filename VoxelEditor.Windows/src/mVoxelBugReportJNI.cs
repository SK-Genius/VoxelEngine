using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

// The same key=value / key: + | grammar as scenes, groups and tool bindings.
// Records use field names; lists use consecutive indices. Field types follow
// the report schema; nullable fields use the scalar null. JSON is only an
// in-memory object projection and the reader for pre-release legacy reports.
internal static class mVoxelBugReportJNI
{
	internal static tText Format(object aValue) => Format(JsonSerializer.SerializeToElement(aValue, mVoxelBugReports.Json));
	internal static tText Format(JsonElement aValue)
	{
		var Lines = Entries(aValue).ToArray();
		return "# Voxel Editor / JNI\n" + tText.Join("\n", Lines) + "\n";
	}

	private static IEnumerable<tText> Entries(JsonElement aValue)
	{
		if (aValue.ValueKind == JsonValueKind.Object)
		{
			foreach (var Field in aValue.EnumerateObject()) { foreach (var Line in FieldLines(Field.Name, Field.Value)) { yield return Line; } }
		}
		else if (aValue.ValueKind == JsonValueKind.Array)
		{
			var Index = 0;
			foreach (var Item in aValue.EnumerateArray()) { foreach (var Line in FieldLines((Index++).ToString(System.Globalization.CultureInfo.InvariantCulture), Item)) { yield return Line; } }
		}
		else { throw new InvalidDataException("JNI root must be a record or list."); }
	}

	private static IEnumerable<tText> FieldLines(tText aKey, JsonElement aValue)
	{
		if (aKey.Length == 0 || aKey.IndexOfAny(['=', '\r', '\n']) >= 0 || aKey.StartsWith('|')) { throw new InvalidDataException("Invalid JNI field name: " + aKey); }
		
		if (aValue.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
		{
			yield return aKey + ":";
			foreach (var Line in Entries(aValue)) { yield return "|" + Line; }
			yield break;
		}
		
		var Text = aValue.ValueKind == JsonValueKind.String ? aValue.GetString()! : aValue.GetRawText();
		Text = Text.Replace("\r\n", "\n").Replace('\r', '\n');
		
		if (Text.Contains('\n'))
		{
			yield return aKey + ":";
			foreach (var Line in Text.Split('\n')) { yield return "|" + Line; }
		}
		else { yield return aKey + "=" + Text; }
	}

	internal static tInt32 Migrate(tText aRoot)
	{
		if (!Directory.Exists(aRoot)) { return 0; }
		var Count = 0;
		
		foreach (var Folder in Directory.EnumerateDirectories(aRoot))
		{
			if (!File.Exists(Path.Combine(Folder, "report.json")) && !File.Exists(Path.Combine(Folder, "report.jni"))) { continue; }
			var Paths = Directory.EnumerateFiles(Folder, "*.json", SearchOption.AllDirectories).ToArray();
			if (Paths.Length == 0) { continue; }
			var Names = Paths.ToDictionary(a => Path.GetRelativePath(Folder, a).Replace('\\', '/'), a => Path.ChangeExtension(Path.GetRelativePath(Folder, a), ".jni").Replace('\\', '/'), StringComparer.OrdinalIgnoreCase);
			var Nodes = Paths.ToDictionary(a => Path.GetRelativePath(Folder, a).Replace('\\', '/'), a => JsonNode.Parse(File.ReadAllText(a))!);
			foreach (var Node in Nodes.Values) { Rewrite(Node, Names); }
			var Payloads = Nodes.ToDictionary(a => Names[a.Key], a => Encoding.UTF8.GetBytes(Format(a.Value)), StringComparer.OrdinalIgnoreCase);
			
			if (Nodes.TryGetValue("report.json", out var Report) && Report["files"] is JsonArray Files)
			{
				foreach (var FileNode in Files.OfType<JsonObject>())
				{
					if (FileNode["path"]?.GetValue<tText>() is { } Name && Payloads.TryGetValue(Name, out var Bytes))
					{
						FileNode["bytes"] = Bytes.LongLength;
						FileNode["sha256"] = Convert.ToHexString(SHA256.HashData(Bytes)).ToLowerInvariant();
					}
				}
				
				Payloads["report.jni"] = Encoding.UTF8.GetBytes(Format(Report));
			}
			
			// Complete and validate all replacement metadata before removing the
			// legacy files. Image files and user comments are not edited.
			foreach (var (Name, Bytes) in Payloads)
			{
				mJNI.ParseTree(mJNI.ToLines(Encoding.UTF8.GetString(Bytes)), Name);
				var Destination = Path.Combine(Folder, Name);
				if (File.Exists(Destination) && !File.ReadAllBytes(Destination).SequenceEqual(Bytes)) { throw new IOException("JNI target already exists: " + Destination); }
			}
			
			foreach (var (Name, Bytes) in Payloads)
			{
				var Destination = Path.Combine(Folder, Name);
				if (!File.Exists(Destination)) { using var Output = new FileStream(Destination, FileMode.CreateNew);Output.Write(Bytes); }
			}
			
			var Readme = Path.Combine(Folder, "report.md");
			
			if (File.Exists(Readme))
			{
				var Text = File.ReadAllText(Readme);
				// Preserve the legacy heading to locate metadata links in existing reports.
				var Start = Text.LastIndexOf("\n## Nachstellen", StringComparison.Ordinal);
				
				if (Start >= 0)
				{
					var Tail = Text[Start..];
					foreach (var (Old, New) in Names) { Tail = Tail.Replace("`" + Old + "`", "`" + New + "`"); }
					File.WriteAllText(Readme, Text[..Start] + Tail);
				}
			}
			
			foreach (var PathName in Paths) { File.Delete(PathName);Count++; }
		}
		
		return Count;
	}

	private static void Rewrite(JsonNode aNode, Dictionary<tText, tText> aNames)
	{
		if (aNode is JsonObject Record)
		{
			foreach (var (Key, Value) in Record.ToArray())
			{
				if (Key is "state" or "snapshot" or "path" && Value is JsonValue Scalar && Scalar.TryGetValue<tText>(out var Text) && aNames.TryGetValue(Text.Replace('\\', '/'), out var Name)) { Record[Key] = Name; }
				else if (Value != null) { Rewrite(Value, aNames); }
			}
		}
		else if (aNode is JsonArray List) { foreach (var Item in List) { if (Item != null) { Rewrite(Item, aNames); } } }
	}
}