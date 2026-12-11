using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using static mV3;
using static mVoxelRenderer;

public static class mVoxelEnvironment
{
	public sealed class tEnvironment
	{
		public List<tText> Assets { get; set; } = [];
		public List<tInstance> Instances { get; set; } = [];
		public tInt32[]? FloorHeights { get; set; }
		public tInt32? VoxelsPerMeter { get; set; }
		public tInt32? GridStep { get; set; }
		public tInt32? RoomHeight { get; set; }
		public tInt32? StoreyHeight { get; set; }
		public tSceneLighting? Lighting { get; set; }
	}

	public readonly record struct tSceneLighting(tLightColors Colors, tV3 Direction)
	{
		public static readonly tSceneLighting Default = new(tLightColors.Default, V3(5, -3, -9));
	}

	public sealed class tInstance
	{
		public tInt32 AssetIndex { get; set; }
		public tInt32[] Position { get; set; } = [0, 0, 0];
		public tInt32 Rotation { get; set; }
		public tInt32 Frame { get; set; }
		public tInt32 Tilt { get; set; }
		public tReal32 Yaw { get; set; }
		public tBool MirrorX { get; set; }
		public tBool MirrorY { get; set; }
		public tNat8? CustomColor1 { get; set; }
		public tNat8? CustomColor2 { get; set; }
		public Dictionary<tText, tNat8>? PartColors { get; set; }
		public tPointLight? Light { get; set; }

		public tInstance Copy() =>
		new()
		{
			AssetIndex = AssetIndex,
			Position = (tInt32[])Position.Clone(),
			Rotation = Rotation,
			Frame = Frame,
			Tilt = Tilt,
			Yaw = Yaw,
			MirrorX = MirrorX,
			MirrorY = MirrorY,
			CustomColor1 = CustomColor1,
			CustomColor2 = CustomColor2,
			PartColors = PartColors == null ? null : new(PartColors, StringComparer.Ordinal),
			Light = Light?.Copy(),
		};
	}

	public sealed class tPointLight
	{
		public tInt32[] Color { get; set; } = [255, 240, 210];
		public tReal32 Brightness { get; set; } = 2;
		public mPointLighting.tShadowMode Shadows { get; set; } = mPointLighting.tShadowMode.VoxelSpace;

		public tPointLight Copy() =>
		new()
		{
			Color = (tInt32[])Color.Clone(),
			Brightness = Brightness,
			Shadows = Shadows,
		};

		public tBool Same(tPointLight? aOther) =>
		aOther != null
		&& Brightness == aOther.Brightness
		&& Shadows == aOther.Shadows
		&& Color.SequenceEqual(aOther.Color);
	}

	// Local reflections precede the face tilt and yaw. GPU commands use the same bits.
	public static tInt32 Orientation(tInstance aInstance) =>
	aInstance.Rotation | (aInstance.MirrorX ? 4 : 0) | (aInstance.MirrorY ? 8 : 0) | (aInstance.Tilt << 4);

	public static mVoxelRenderer.tColor[,,] Transform(mVoxelRenderer.tColor[,,] aSource, tInt32 aOrientation)
	{
		if (aOrientation == 0)
		{
			return aSource;
		}
		
		var Size = aSource.GetSize();
		var TransformedSize = mVoxelOrientation.Direction(Size, aOrientation).Abs();
		var Result = new mVoxelRenderer.tColor[TransformedSize.X, TransformedSize.Y, TransformedSize.Z];

		for (var Z = 0; Z < Size.Z; Z++)
		{
			for (var Y = 0; Y < Size.Y; Y++)
			{
				for (var X = 0; X < Size.X; X++)
				{
					var P = mVoxelOrientation.Point(mV3.V3(X, Y, Z), aOrientation, Size);
					Result[P.X, P.Y, P.Z] = aSource[X, Y, Z];
				}
			}
		}

		mVoxelRenderer.ShareCustomColors(aSource, Result);
		return Result;
	}

	public static mVoxelRenderer.tCustomColors Colors(tInstance aInstance, mVoxelRenderer.tColor[,,] aVoxels)
	{
		var Defaults = mVoxelRenderer.CustomColors(aVoxels);
		
		if (aInstance.CustomColor1 == null && aInstance.CustomColor2 == null)
		{
			return Defaults;
		}
		
		return new()
		{
			First = new() { Value = aInstance.CustomColor1 ?? Defaults.First.Value },
			Second = new() { Value = aInstance.CustomColor2 ?? Defaults.Second.Value },
		};
	}

	public static tBool IsEnvironment(tText aPath) =>
	Path.GetExtension(aPath).Equals(".venv", StringComparison.OrdinalIgnoreCase) || mVoxelGroups.IsGroup(aPath);

	public static void Validate(tEnvironment aEnvironment)
	{
		if (aEnvironment.Assets == null || aEnvironment.Instances == null)
		{
			throw new InvalidDataException("Invalid scene or voxel group format.");
		}

		if (
			aEnvironment.Lighting is { } Lighting &&
			(
				!Lighting.Colors.Ambient.IsInRange(V3(), V3(255))
				|| !Lighting.Colors.Directional.IsInRange(V3(), V3(255))
				|| !Lighting.Direction.IsInRange(V3(-9), V3(9))
				|| Lighting.Direction != V3() && Lighting.Direction.Abs().Max() != 9
			)
		)
		{
			throw new InvalidDataException("Scene lighting requires RGB colors from 0 to 255 and a normalized integer direction.");
		}
		
		if (
			aEnvironment.Assets.Any(a => !mVoxelAssets.IsId(a))
			|| aEnvironment.Assets.Distinct(StringComparer.OrdinalIgnoreCase).Count() != aEnvironment.Assets.Count
		)
		{
			throw new InvalidDataException("The asset list must contain unique plain IDs.");
		}
		
		var Metrics = mVoxelMetrics.For(aEnvironment);
		
		if (
			(Metrics.Meter < 1 || Metrics.Meter > mVoxelSprite.cMaxEdge)
			|| Metrics.Substep < 1
			|| Metrics.Meter % Metrics.Substep != 0
			|| Metrics.RoomHeight < 1
			|| Metrics.StoreyHeight < Metrics.RoomHeight
			|| Metrics.StoreyHeight > 999000
		)
		{
			throw new InvalidDataException("Invalid scene dimensions or grid steps.");
		}
		
		if (
			aEnvironment.FloorHeights is { } Floors
			&& (
				Floors.Length is < 1 or > 128
				|| Floors.Any(a => a is < -999000 or > 999000)
				|| !Floors.SequenceEqual(Floors.Distinct().Order())
			)
		)
		{
			throw new InvalidDataException("Floor heights must be ascending and unique.");
		}

		foreach (var Instance in aEnvironment.Instances)
		{
			if (
				Instance == null
				|| (
					Instance.Light == null
					? Instance.AssetIndex < 0 || Instance.AssetIndex >= aEnvironment.Assets.Count
					: Instance.AssetIndex != -1
				)
				|| Instance.Position == null
				|| Instance.Position.Length != 3
				|| Instance.Rotation is < 0 or > 3
				|| Instance.Frame < 0
				|| Instance.Tilt is < 0 or > 5
				|| !tReal32.IsFinite(Instance.Yaw) || Instance.Yaw is < 0 or >= 360
				|| Instance.Light != null && Instance.Yaw != 0
				|| Instance.Position.Any(a => a is < -1000000 or > 1000000)
				|| Instance.CustomColor1 is < 1 or > 125
				|| Instance.CustomColor2 is < 1 or > 125
				|| Instance.PartColors?.Any(C => !mVoxelGroups.IsColorPath(C.Key) || C.Value is < 1 or > 125) == true
			)
			{
				throw new InvalidDataException(
					"Instance: invalid asset index, XYZ position, rotation, or custom color."
				);
			}

			if (
				Instance.Light is { } Light
				&& (
					Light.Color == null
					|| Light.Color.Length != 3
					|| Light.Color.Any(a => a is < 0 or > 255)
					|| !tReal32.IsFinite(Light.Brightness)
					|| Light.Brightness is < 0 or > 32
					|| !Enum.IsDefined(Light.Shadows)
				)
			)
			{
				throw new InvalidDataException(
					"Light source: specify RGB 0-255, brightness 0-32, and a valid shadow mode."
				);
			}
		}
	}

	public static mVoxelRenderer.tColor[,,]? ClipHeight(mVoxelRenderer.tColor[,,] aSource, tInt32 aMaxZ)
	{
		if (aMaxZ <= 0)
		{
			return null;
		}
		
		if (aMaxZ >= aSource.GetLength(2))
		{
			return aSource;
		}
		
		var Result = new mVoxelRenderer.tColor[aSource.GetLength(0), aSource.GetLength(1), aSource.GetLength(2)];
		
		// CLR multidimensional arrays store the final index contiguously.
		for (var X = 0; X < aSource.GetLength(0); X++)
		{
			for (var Y = 0; Y < aSource.GetLength(1); Y++)
			{
				for (var Z = 0; Z < aMaxZ; Z++)
				{
					Result[X, Y, Z] = aSource[X, Y, Z];
				}
			}
		}
		
		mVoxelRenderer.ShareCustomColors(aSource, Result);
		return Result;
	}

	public static tEnvironment Load(tText aPath)
	{
		if (!IsEnvironment(aPath))
		{
			throw new InvalidDataException("Scene or group files must have the .venv or .vgrp extension.");
		}
		
		var Result = mVoxelEnvironmentJNI.Parse(File.ReadAllText(aPath), aPath);
		ValidateGroup(aPath, Result);
		return Result;
	}

	private static void ValidateGroup(tText aPath, tEnvironment aEnvironment)
	{
		if (!mVoxelGroups.IsGroup(aPath)) { return; }
		
		if (aEnvironment.Lighting != null)
		{
			throw new InvalidDataException("Scene lighting is only supported in .venv files.");
		}

		if (aEnvironment.Instances.Any(I => I.Yaw != 0))
		{
			throw new InvalidDataException("Object perspective rotation is only supported in scenes, not voxel groups.");
		}
	}

	public static void Save(tText aPath, tEnvironment aEnvironment)
	{
		if (!IsEnvironment(aPath))
		{
			throw new InvalidDataException("Scene or group files must have the .venv or .vgrp extension.");
		}
		
		Validate(aEnvironment);
		ValidateGroup(aPath, aEnvironment);
		var Destination = Path.GetFullPath(aPath);
		Directory.CreateDirectory(Path.GetDirectoryName(Destination)!);
		var Temporary = Destination + "." + Guid.NewGuid().ToString("N") + ".tmp";

		try
		{
			File.WriteAllText(Temporary, mVoxelEnvironmentJNI.Format(aEnvironment));
			File.Move(Temporary, Destination, true);
		}
		finally
		{
			if (File.Exists(Temporary))
			{
				File.Delete(Temporary);
			}
		}
	}
}