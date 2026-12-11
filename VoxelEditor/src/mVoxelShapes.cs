using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using static mV3;
using static mVoxelRenderer;

// Plugins describe geometry and parameters. SDL, UI state and document history
// belong to the host. Distances and dimensions use unscaled voxel coordinates.
public static class mVoxelShapes
{
	public enum tParameterType { Integer, Flag, Choice }
	public readonly record struct tValue(tInt32 Number = 0, tBool Flag = false, tText Choice = "")
	{
		public static tValue Int(tInt32 aValue) => new(Number: aValue);
		public static tValue Bool(tBool aValue) => new(Flag: aValue);
		public static tValue Option(tText aValue) => new(Choice: aValue);
	}
	public sealed record tParameter(tText Id, tText Name, tText Description, tParameterType Type, tValue Default, tInt32 Minimum = 0, tInt32 Maximum = 256, tText[]? Choices = null);
	public sealed record tDescriptor(tText Id, tText Name, tText Description, IReadOnlyList<tParameter> Parameters);
	public interface iShapePlugin
	{
		tDescriptor Descriptor { get; }
		// Negative distances are inside. Zero is the boundary. The host samples
		// voxel centres and uses distance for wall thickness and material layers.
		tReal32 Distance(Vector3 aPoint, Vector3 aSize, tValues aParameters);
	}
	public sealed class tValues
	{
		private readonly Dictionary<tText, tValue> Values;
		public tValues(tDescriptor aDescriptor) { Values = aDescriptor.Parameters.ToDictionary(P => P.Id, P => P.Default, StringComparer.Ordinal); }
		private tValues(Dictionary<tText, tValue> aValues) { Values = aValues; }
		public tValues Copy() => new(new Dictionary<tText, tValue>(Values, StringComparer.Ordinal));
		public tValue this[tText aId] { get => Values[aId]; set => Values[aId] = value; }
		public tInt32 Int(tText aId) => Values[aId].Number;
		public tBool Flag(tText aId) => Values[aId].Flag;
		public tText Choice(tText aId) => Values[aId].Choice;
		public void Validate(tDescriptor aDescriptor)
		{
			foreach (var P in aDescriptor.Parameters)
			{
				if (!Values.TryGetValue(P.Id, out var V) || P.Type == tParameterType.Integer && (V.Number < P.Minimum || V.Number > P.Maximum) || P.Type == tParameterType.Choice && P.Choices?.Contains(V.Choice, StringComparer.Ordinal) != true) { throw new ArgumentException("Invalid shape parameter: " + P.Id); }
			}
		}
	}
	
	public static readonly tParameter[] StandardParameters =
	[
		new("filled", "Filled", "Fill the volume. Disable to create a hollow shell.", tParameterType.Flag, tValue.Bool(true)),
		new("wall", "Wall thickness", "Thickness of a hollow shell, measured in voxels.", tParameterType.Integer, tValue.Int(2), 1, 64),
		new("outside", "Outside color", "Palette color on the outside surface.", tParameterType.Choice, tValue.Option("73"), Choices: Enumerable.Range(1, 125).Select(I => I.ToString(CultureInfo.InvariantCulture)).ToArray()),
		new("inside", "Inside color", "Palette color inside the volume or on the inner shell surface.", tParameterType.Choice, tValue.Option("38"), Choices: Enumerable.Range(1, 125).Select(I => I.ToString(CultureInfo.InvariantCulture)).ToArray()),
		new("axis", "Axis", "Orientation of the shape's longitudinal axis.", tParameterType.Choice, tValue.Option("Z"), Choices: ["X", "Y", "Z"]),
	];
	
	public sealed class tRegistry
	{
		public readonly List<iShapePlugin> Plugins = new();
		public readonly List<tText> Errors = new();
		public void Load(tText aDirectory)
		{
			Plugins.Clear();
			Errors.Clear();
			if (!Directory.Exists(aDirectory)) { Errors.Add("Shape plugin directory not found: " + aDirectory); return; }
			
			foreach (var PathName in Directory.EnumerateFiles(aDirectory, "*.dll").Order(StringComparer.OrdinalIgnoreCase))
			{
				try
				{
					var Assembly = System.Reflection.Assembly.LoadFrom(Path.GetFullPath(PathName));
					
					foreach (var Type in Assembly.GetTypes().Where(T => typeof(iShapePlugin).IsAssignableFrom(T) && T is { IsClass: true, IsAbstract: false }))
					{
						try
						{
							var Plugin = (iShapePlugin)Activator.CreateInstance(Type)!;
							Validate(Plugin.Descriptor);
							if (Plugins.Any(P => P.Descriptor.Id == Plugin.Descriptor.Id)) { throw new ArgumentException("Duplicate shape ID: " + Plugin.Descriptor.Id); }
							Plugins.Add(Plugin);
						}
						catch (Exception Error) { Errors.Add(Type.Name + ": " + Error.GetBaseException().Message); }
					}
				}
				catch (Exception Error) when (Error is IOException or BadImageFormatException or ReflectionTypeLoadException or ArgumentException) { Errors.Add(Path.GetFileName(PathName) + ": " + Error.Message); }
			}
		}
	}
	public static void Validate(tDescriptor aDescriptor)
	{
		if (!Id(aDescriptor.Id) || string.IsNullOrWhiteSpace(aDescriptor.Name) || aDescriptor.Parameters.Select(P => P.Id).Distinct(StringComparer.Ordinal).Count() != aDescriptor.Parameters.Count) { throw new ArgumentException("Shape IDs, names and parameter IDs must be unique and valid."); }
		
		foreach (var P in aDescriptor.Parameters)
		{
			if (!Id(P.Id) || !Enum.IsDefined(P.Type) || P.Minimum > P.Maximum || P.Type == tParameterType.Choice && (P.Choices is not { Length: > 0 } || P.Choices.Any(string.IsNullOrWhiteSpace) || P.Choices.Distinct(StringComparer.Ordinal).Count() != P.Choices.Length)) { throw new ArgumentException("Invalid shape parameter descriptor: " + P.Id); }
		}
		
		foreach (var P in StandardParameters) { if (!aDescriptor.Parameters.Any(V => V.Id == P.Id && V.Type == P.Type)) { throw new ArgumentException("Missing standard shape parameter: " + P.Id); } }
		new tValues(aDescriptor).Validate(aDescriptor);
		static tBool Id(tText S) => S.Length is > 0 and <= 80 && S.All(C => char.IsAsciiLetterOrDigit(C) || C is '-' or '_');
	}
	public static tColor[,,] Voxelize(iShapePlugin aPlugin, tValues aValues, tV3 aSize)
	{
		if (!aSize.IsInRange(V3(1), V3(256))) { throw new ArgumentException("Shape dimensions must be from 1 to 256 voxels."); }
		aValues.Validate(aPlugin.Descriptor);
		var Result = new tColor[aSize.X, aSize.Y, aSize.Z];
		var Filled = aValues.Flag("filled");
		var Wall = aValues.Int("wall");
		var Outside = (tNat8)tInt32.Parse(aValues.Choice("outside"), CultureInfo.InvariantCulture);
		var Inside = (tNat8)tInt32.Parse(aValues.Choice("inside"), CultureInfo.InvariantCulture);
		if (Outside is < 1 or > 125 || Inside is < 1 or > 125 || Wall is < 1 or > 64) { throw new ArgumentException("Invalid shape material or wall thickness."); }
		var Axis = aValues.Choice("axis");
		Vector3 Orient(Vector3 P) => Axis switch { "X" => new(P.Y, P.Z, P.X), "Y" => new(P.X, P.Z, P.Y), "Z" => P, _ => throw new ArgumentException("Invalid shape axis.") };
		var Size = new Vector3(aSize.X, aSize.Y, aSize.Z);
		
		for (var Z = 0; Z < aSize.Z; Z++)
		for (var Y = 0; Y < aSize.Y; Y++)
		for (var X = 0; X < aSize.X; X++)
		{
			var Distance = aPlugin.Distance(Orient(new Vector3(X + .5f, Y + .5f, Z + .5f) - Size / 2), Orient(Size), aValues);
			if (!float.IsFinite(Distance)) { throw new ArgumentException("The shape plugin returned a nonfinite distance."); }
			if (Distance > 0 || !Filled && Distance < -Wall) { continue; }
			Result[X, Y, Z] = new tColor { Value = Distance >= -1 || !Filled && Distance > -Wall / 2f ? Outside : Inside };
		}
		
		return Result;
	}
}