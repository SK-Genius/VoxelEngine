using System;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using static mV3;
using static mVoxelEditing;
using static mVoxelRenderer;

// Portable session state for headless clients. Ordinary .vxx exports use Merge().
public static class mVoxelEditingJNI
{
	public static tText Serialize(tDocument aDocument)
	{
		var Colors = CustomColors(aDocument.Original);
		
		return new StringBuilder("# Voxel editing session / JNI\nversion=2\norder=z-fastest\n")
		.Append("edge=").Append(aDocument.Edge).Append('\n')
		.Append("sizeX=").Append(aDocument.Size.X).Append('\n')
		.Append("sizeY=").Append(aDocument.Size.Y).Append('\n')
		.Append("sizeZ=").Append(aDocument.Size.Z).Append('\n')
		.Append("first=").Append(Colors.First.Value).Append('\n')
		.Append("second=").Append(Colors.Second.Value).Append('\n')
		.Append("smoothing=").Append(Colors.Smoothing ? "true" : "false").Append('\n')
		.Append("smoothMode=").Append(Colors.SmoothMode).Append('\n')
		.Append("pivotX=").Append(aDocument.Pivot.X.ToString(CultureInfo.InvariantCulture)).Append('\n')
		.Append("pivotY=").Append(aDocument.Pivot.Y.ToString(CultureInfo.InvariantCulture)).Append('\n')
		.Append("pivotZ=").Append(aDocument.Pivot.Z.ToString(CultureInfo.InvariantCulture)).Append('\n')
		.Append("original=").Append(Encode(aDocument.Original)).Append('\n')
		.Append("selected=").Append(Encode(aDocument.Selected)).ToString();
	}

	public static tDocument Deserialize(tText aText, tText aSource = "voxel-editing-session")
	{
		var Fields = mJNI.ParseTree(mJNI.ToLines(aText), aSource);
		tText Text(tText Key) => Fields.TryGetValue(Key, out var Entry) ? mJNI.ToText(Entry.Lines) : throw new FormatException("Missing session field: " + Key);
		tInt32 Integer(tText Key) => int.Parse(Text(Key), NumberStyles.Integer, CultureInfo.InvariantCulture);
		tReal32 Number(tText Key) { var Value = float.Parse(Text(Key), NumberStyles.Float, CultureInfo.InvariantCulture); return float.IsFinite(Value) ? Value : throw new FormatException("Non-finite session value: " + Key); }
		if (Text("version") != "2" || Text("order") != "z-fastest") { throw new FormatException("Unsupported voxel editing session."); }
		var Size = V3(Integer("sizeX"), Integer("sizeY"), Integer("sizeZ"));
		var Original = Decode(Text("original"), Size);
		var Selected = Decode(Text("selected"), Size);
		var First = Integer("first");
		var Second = Integer("second");
		if (First is < 1 or > 125 || Second is < 1 or > 125) { throw new FormatException("Invalid custom material colors."); }
		CustomColors(Original).First = new() { Value = (tNat8)First };
		CustomColors(Original).Second = new() { Value = (tNat8)Second };
		CustomColors(Original).Smoothing = bool.Parse(Text("smoothing"));
		
		if (Fields.ContainsKey("smoothMode"))
		{
			if (!Enum.TryParse<tSmoothingMode>(Text("smoothMode"), out var Mode) || !Enum.IsDefined(Mode)) { throw new FormatException("Invalid smoothing mode."); }
			CustomColors(Original).SmoothMode = Mode;
		}
		
		var Document = new tDocument(Original);
		Document.Restore(new(Original, Selected, new Vector3(Number("pivotX"), Number("pivotY"), Number("pivotZ"))));
		return Document;
	}

	private static tText Encode(tColor[,,] aGrid) => Convert.ToBase64String(MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(ref aGrid[0, 0, 0], aGrid.Length)));
	private static tColor[,,] Decode(tText aText, tV3 aSize)
	{
		var Grid = mVoxelSprite.Create(aSize);
		var Bytes = Convert.FromBase64String(aText);
		if (Bytes.Length != Grid.Length) { throw new FormatException("Voxel session grid length does not match its edge."); }
		Bytes.CopyTo(MemoryMarshal.AsBytes(MemoryMarshal.CreateSpan(ref Grid[0, 0, 0], Grid.Length)));
		return Grid;
	}
}