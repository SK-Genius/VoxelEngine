using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using static mV3;

public static class mVoxelEnvironmentJNI
{
	private static readonly CultureInfo cCulture = CultureInfo.InvariantCulture;

	public static mVoxelEnvironment.tEnvironment Parse(tText aText, tText aSource)
	{
		var Fields = Record(
			mJNI.ToLines(aText),
			aSource,
			"assets",
			"instances",
			"floorHeights",
			"voxelsPerMeter",
			"gridStep",
			"roomHeight",
			"storeyHeight",
			"lighting"
		);
		
		mJNI.tEntry Required(tText aKey) =>
		Fields.TryGetValue(aKey, out var Entry)
		? Entry
		: throw new InvalidDataException($"{aSource}: Missing '{aKey}'.");

		var Result = new mVoxelEnvironment.tEnvironment
		{
			Assets = List(Required("assets"), aSource).Select(a => mJNI.ToText(a.Lines)).ToList(),
			Instances = List(Required("instances"), aSource).Select(a => Instance(a, aSource)).ToList(),
			FloorHeights = Fields.TryGetValue("floorHeights", out var Floors) ? Integers(Floors, aSource) : null,
			VoxelsPerMeter = OptionalInteger(Fields, "voxelsPerMeter", aSource),
			GridStep = OptionalInteger(Fields, "gridStep", aSource),
			RoomHeight = OptionalInteger(Fields, "roomHeight", aSource),
			StoreyHeight = OptionalInteger(Fields, "storeyHeight", aSource),
			Lighting = Fields.TryGetValue("lighting", out var Light) ? Lighting(Light, aSource) : null,
		};

		mVoxelEnvironment.Validate(Result);
		return Result;
	}

	private static mVoxelEnvironment.tSceneLighting Lighting(mJNI.tEntry aEntry, tText aSource)
	{
		var Fields = Record(aEntry.Lines, aSource, "ambient", "directional", "direction");
		return new(new(RequiredVector("ambient"), RequiredVector("directional")), RequiredVector("direction"));

		tV3 RequiredVector(tText aKey)
		{
			if (!Fields.TryGetValue(aKey, out var Entry)) { throw Error(aEntry, aSource, $"Missing '{aKey}'."); }
			var Parts = Integers(Entry, aSource);
			if (Parts.Length != 3) { throw Error(Entry, aSource, "Expected three integers."); }
			return V3(Parts[0], Parts[1], Parts[2]);
		}
	}

	private static mVoxelEnvironment.tInstance Instance(mJNI.tEntry aEntry, tText aSource)
	{
		var Fields = Record(
			aEntry.Lines,
			aSource,
			"assetIndex",
			"position",
			"rotation",
			"frame",
			"tilt",
			"yaw",
			"mirrorX",
			"mirrorY",
			"customColor1",
			"customColor2",
			"partColors",
			"light"
		);
		
		mJNI.tEntry Required(tText aKey) =>
		Fields.TryGetValue(aKey, out var Entry) ? Entry : throw Error(aEntry, aSource, $"Missing '{aKey}'.");

		var Result = new mVoxelEnvironment.tInstance
		{
			AssetIndex = Integer(Required("assetIndex"), aSource),
			Position = Integers(Required("position"), aSource),
			Rotation = OptionalInteger(Fields, "rotation", aSource) ?? 0,
			Frame = OptionalInteger(Fields, "frame", aSource) ?? 0,
			Tilt = OptionalInteger(Fields, "tilt", aSource) ?? 0,
			Yaw = Fields.TryGetValue("yaw", out var Yaw) && tReal32.TryParse(mJNI.ToText(Yaw.Lines), NumberStyles.Float, cCulture, out var Angle)
			? Angle : Fields.ContainsKey("yaw") ? throw Error(Fields["yaw"], aSource, "Expected a decimal angle.") : 0,
			MirrorX = Fields.TryGetValue("mirrorX", out var MX) && Boolean(MX, aSource),
			MirrorY = Fields.TryGetValue("mirrorY", out var MY) && Boolean(MY, aSource),
			CustomColor1 = Color(Fields, "customColor1", aSource),
			CustomColor2 = Color(Fields, "customColor2", aSource),
			PartColors = Fields.TryGetValue("partColors", out var PartColors) ? mJNI.ParseTree(PartColors.Lines, aSource).ToDictionary(P => P.Key, P => Color(new() { [P.Key] = P.Value }, P.Key, aSource)!.Value, StringComparer.Ordinal) : null,
		};

		if (Fields.TryGetValue("light", out var LightEntry))
		{
			var LightFields = Record(LightEntry.Lines, aSource, "color", "brightness", "shadows");
			var Light = new mVoxelEnvironment.tPointLight();
			
			if (LightFields.TryGetValue("color", out var ColorEntry))
			{
				Light.Color = Integers(ColorEntry, aSource);
			}

			if (LightFields.TryGetValue("brightness", out var Brightness))
			{
				if (!tReal32.TryParse(mJNI.ToText(Brightness.Lines), NumberStyles.Float, cCulture, out var Value))
				{
					throw Error(Brightness, aSource, "Expected a decimal number.");
				}
				
				Light.Brightness = Value;
			}

			if (LightFields.TryGetValue("shadows", out var Shadows))
			{
				Light.Shadows = (mPointLighting.tShadowMode)Integer(Shadows, aSource);
			}
			
			Result.Light = Light;
		}

		return Result;
	}

	private static Dictionary<tText, mJNI.tEntry> Record(
		IReadOnlyList<(tInt32 LineNr, tText Line)> aLines,
		tText aSource,
		params tText[] aKeys
	)
	{
		var Fields = mJNI.ParseTree(aLines, aSource);

		foreach (var Entry in Fields.Values)
		{
			if (!aKeys.Contains(Entry.Key, StringComparer.Ordinal))
			{
				throw Error(Entry, aSource, $"Unknown key '{Entry.Key}'.");
			}
		}

		return Fields;
	}

	private static mJNI.tEntry[] List(mJNI.tEntry aEntry, tText aSource)
	{
		var Entries = mJNI.ParseList(aEntry.Lines, aSource);

		for (var Index = 0; Index < Entries.Length; Index += 1)
		{
			if (Entries[Index].Key != Index.ToString(cCulture))
			{
				throw Error(Entries[Index], aSource, "List keys must be consecutive indices starting at 0.");
			}
		}

		return Entries;
	}

	private static InvalidDataException Error(mJNI.tEntry aEntry, tText aSource, tText aMessage) =>
	new($"{aSource}:{aEntry.KeyLineNr}: {aEntry.Key}: {aMessage}");

	private static tInt32 Integer(mJNI.tEntry aEntry, tText aSource) =>
	tInt32.TryParse(mJNI.ToText(aEntry.Lines), NumberStyles.AllowLeadingSign, cCulture, out var Value)
	? Value
	: throw Error(aEntry, aSource, "Expected an integer.");

	private static tInt32? OptionalInteger(Dictionary<tText, mJNI.tEntry> aFields, tText aKey, tText aSource) =>
	aFields.TryGetValue(aKey, out var Entry) ? Integer(Entry, aSource) : null;

	private static tInt32[] Integers(mJNI.tEntry aEntry, tText aSource) =>
	mJNI.ToText(aEntry.Lines)
	.Split(',')
	.Select(a => Integer(aEntry with { Lines = [(aEntry.KeyLineNr, a.Trim())] }, aSource))
	.ToArray();

	private static tBool Boolean(mJNI.tEntry aEntry, tText aSource) =>
	mJNI.ToText(aEntry.Lines) switch
	{
		"true" => true,
		"false" => false,
		_ => throw Error(aEntry, aSource, "Expected true or false."),
	};

	private static tNat8? Color(Dictionary<tText, mJNI.tEntry> aFields, tText aKey, tText aSource)
	{
		if (!aFields.TryGetValue(aKey, out var Entry))
		{
			return null;
		}
		
		var Value = Integer(Entry, aSource);
		
		return Value is >= 1 and <= 125
		? (tNat8)Value
		: throw Error(Entry, aSource, "Expected a palette index from 1 to 125.");
	}

	public static tText Format(mVoxelEnvironment.tEnvironment aEnvironment)
	{
		mVoxelEnvironment.Validate(aEnvironment);
		var Text = new StringBuilder();
		
		void Scalar(tText aPrefix, tText aKey, System.Object aValue)
		{
			Text.Append(aPrefix).Append(aKey).Append('=').Append(Convert.ToString(aValue, cCulture)).Append('\n');
		}
		
		void Optional(tText aKey, tInt32? aValue)
		{
			if (aValue is { } Value)
			{
				Scalar("", aKey, Value);
			}
		}

		void Vector(tText aKey, tV3 aValue) =>
		Scalar("|", aKey, FormattableString.Invariant($"{aValue.X},{aValue.Y},{aValue.Z}"));
		
		if (aEnvironment.FloorHeights is { } Floors)
		{
			Scalar("", "floorHeights", tText.Join(',', Floors.Select(a => a.ToString(cCulture))));
		}
		
		Optional("voxelsPerMeter", aEnvironment.VoxelsPerMeter);
		Optional("gridStep", aEnvironment.GridStep);
		Optional("roomHeight", aEnvironment.RoomHeight);
		Optional("storeyHeight", aEnvironment.StoreyHeight);

		if (aEnvironment.Lighting is { } SceneLight)
		{
			Text.Append("lighting:\n");
			Vector("ambient", SceneLight.Colors.Ambient);
			Vector("directional", SceneLight.Colors.Directional);
			Vector("direction", SceneLight.Direction);
		}

		Text.Append("assets:\n");
		
		for (var Index = 0; Index < aEnvironment.Assets.Count; Index += 1)
		{
			Scalar("|", Index.ToString(cCulture), aEnvironment.Assets[Index]);
		}
		
		Text.Append("instances:\n");

		for (var Index = 0; Index < aEnvironment.Instances.Count; Index += 1)
		{
			var Instance = aEnvironment.Instances[Index];
			Text.Append('|').Append(Index.ToString(cCulture)).Append(":\n");
			Scalar("||", "assetIndex", Instance.AssetIndex);
			Scalar("||", "position", tText.Join(',', Instance.Position.Select(a => a.ToString(cCulture))));
			Scalar("||", "rotation", Instance.Rotation);
			if (Instance.Frame != 0) { Scalar("||", "frame", Instance.Frame); }
			
			if (Instance.Yaw != 0) { Scalar("||", "yaw", Instance.Yaw.ToString("R", cCulture)); }
			
			if (Instance.Tilt != 0)
			{
				Scalar("||", "tilt", Instance.Tilt);
			}
			
			if (Instance.MirrorX)
			{
				Scalar("||", "mirrorX", "true");
			}
			
			if (Instance.MirrorY)
			{
				Scalar("||", "mirrorY", "true");
			}
			
			if (Instance.CustomColor1 is { } First)
			{
				Scalar("||", "customColor1", First);
			}
			
			if (Instance.CustomColor2 is { } Second)
			{
				Scalar("||", "customColor2", Second);
			}

			if (Instance.Light is { } Light)
			{
				Text.Append("||light:\n");
				Scalar("|||", "color", tText.Join(',', Light.Color.Select(a => a.ToString(cCulture))));
				Scalar("|||", "brightness", Light.Brightness.ToString("R", cCulture));
				Scalar("|||", "shadows", (tInt32)Light.Shadows);
			}
			
			if (Instance.PartColors is { Count: > 0 } Colors)
			{
				Text.Append("||partColors:\n");
				foreach (var Color in Colors.OrderBy(C => C.Key, StringComparer.Ordinal)) { Scalar("|||", Color.Key, Color.Value); }
			}
		}

		return Text.ToString();
	}
}