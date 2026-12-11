using System;
using System.Globalization;
using System.IO;
using System.Linq;

internal static class Program
{
	private static tInt32 cChecks;

	private static void Check(tBool aCondition, tText aMessage)
	{
		if (!aCondition)
		{
			throw new Exception(aMessage);
		}
		
		cChecks += 1;
	}

	private static void Reject(Action aAction, tText aMessage)
	{
		try
		{
			aAction();
		}
		catch (InvalidDataException)
		{
			cChecks += 1;
			return;
		}
		
		throw new Exception(aMessage);
	}

	private static tInt32 Main(tText[] aArguments)
	{
		try
		{
			if (aArguments.Length == 2 && aArguments[0] == "--asset-format-checks") { return AssetFormatChecks.Run(aArguments[1]); }
			Console.WriteLine($"PASS: {AnimationChecks.Run()} VAN animation codec and playback checks.");
			Console.WriteLine($"PASS: {OctreeChecks.Run()} immutable octree and VAN checks.");
			Console.WriteLine($"PASS: {PlaneChecks.Run()} bounded plane drawing checks.");
			if (aArguments.Contains("--octree-checks")) { return 0; }
			Console.WriteLine($"PASS: {GroupColorChecks.Run()} recursive group color checks.");
			Console.WriteLine($"PASS: {ReferenceChecks.Run()} headless voxel reference checks.");
			Console.WriteLine($"PASS: {EditingChecks.Run()} headless voxel editing checks.");
			Console.WriteLine($"PASS: {SelectionTransformChecks.Run()} lossless selection transform checks.");
			Console.WriteLine($"PASS: {MeshImportChecks.Run()} mesh parser and voxelization checks.");
			if (aArguments.Contains("--editing-checks")) { return 0; }
			Console.WriteLine($"PASS: {SmoothScaleChecks.Run()} smooth 3x voxel checks.");
			Console.WriteLine($"PASS: {DownscaleChecks.Run()} voxel downscale checks.");
			Console.WriteLine($"PASS: {AssetSmoothingChecks.Run()} asset smoothing checks.");
			Console.WriteLine($"PASS: {SmoothingModeChecks.Run()} smoothing mode plane, thickness and persistence checks.");
			Console.WriteLine($"PASS: {GroupChecks.Run()} voxel group checks.");
			
			var Entries = mJNI.ParseList(
				"# comment\rfirst= a=b:c \r\nblock:\n|x=1\n\n# skipped\n||literal\n|\nlast=z",
				"grammar"
			);
			
			Check(
				Entries.Length == 3 && Entries[0].Key == "first" && mJNI.ToText(Entries[0].Lines) == " a=b:c ",
				"JNI inline values or newline normalization changed."
			);
			
			Check(
				mJNI.ToText(Entries[1].Lines) == "x=1\n|literal\n" && Entries[1].Lines[1].LineNr == 7,
				"JNI multiline stripping, empty values or source lines changed."
			);
			
			Check(mJNI.ParseList("a=1\na=2", "list").Length == 2, "JNI lists must allow duplicate keys.");
			Reject(() => mJNI.ParseTree(mJNI.ToLines("a=1\na=2"), "tree"), "JNI tree accepted duplicate keys.");
			
			foreach (var Invalid in new[] { "|orphan", "bare", "=empty", ":\n|value", "  |orphan=1" })
			{
				Reject(() => mJNI.ParseList(Invalid, "syntax"), "Malformed JNI accepted.");
			}

			try
			{
				mJNI.ParseList(mJNI.ToLines("\nwrong", 40), "source");
			}
			catch (InvalidDataException Error)
			{
				Check(
					Error.Message.StartsWith("source:42:", StringComparison.Ordinal),
					"Source line offsets were lost."
				);
			}

			const tText Fixture = """
				# Native JNI, nested lists and records
				floorHeights=-104,0,104
				voxelsPerMeter=32
				gridStep=8
				roomHeight=96
				storeyHeight=104
				assets:
				|0=shape
				instances:
				|0:
				||assetIndex=0
				||position=-4,32,2
				||rotation=3
				||mirrorX=true
				||mirrorY=true
				||customColor1=1
				||customColor2=125
				|1:
				||assetIndex=-1
				||position=0,0,96
				||light:
				|||color=0,128,255
				|||brightness=2.75
				|||shadows=1
				""";

			var PreviousCulture = CultureInfo.CurrentCulture;

			try
			{
				CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
				var Scene = mVoxelEnvironmentJNI.Parse(Fixture, "fixture");
				var Output = mVoxelEnvironmentJNI.Format(Scene);
				var Again = mVoxelEnvironmentJNI.Parse(Output, "roundtrip");
				
				Check(
					Scene.Instances.Count == 2
					&& Again.Instances[0].MirrorX
					&& Again.Instances[0].MirrorY
					&& Again.Instances[0].Position[0] == -4
					&& Again.Instances[0].CustomColor2 == 125,
					"Transforms or instance colors were lost."
				);
				
				Check(
					Again.Instances[1].Light is { Brightness: 2.75f, Shadows: mPointLighting.tShadowMode.ScreenSpace }
					&& Again.Instances[1].Light!.Color.SequenceEqual(new[] { 0, 128, 255 }),
					"Nested point light or invariant decimals were lost."
				);
				
				Check(
					Again.FloorHeights!.SequenceEqual(new[] { -104, 0, 104 })
					&& mVoxelMetrics.For(Again) == new mVoxelMetrics.tMetrics(32, 8, 96, 104),
					"Metrics or floors were lost."
				);
				
				Check(
					Output == mVoxelEnvironmentJNI.Format(Again)
					&& Output.Contains("brightness=2.75", StringComparison.Ordinal),
					"JNI output is not stable or invariant."
				);
			}
			finally
			{
				CultureInfo.CurrentCulture = PreviousCulture;
			}

			const tText Empty = "assets:\ninstances:\n";
			Check(mVoxelEnvironmentJNI.Format(new()) == Empty, "Empty scenes must round trip.");
			
			var DefaultLight = mVoxelEnvironmentJNI
			.Parse("assets:\ninstances:\n|0:\n||assetIndex=-1\n||position=0,0,0\n||light:\n", "defaults")
			.Instances[0]
			.Light!;
			
			Check(
				DefaultLight.Brightness == 2 && DefaultLight.Shadows == mPointLighting.tShadowMode.VoxelSpace,
				"Point light defaults changed."
			);

			foreach (
				var Invalid in new[]
				{
					"",
					"{}",
					"{\"version\":1,\"assets\":[],\"instances\":[]}",
					"assets:\n",
					Empty + "assets:\n",
					Empty + "extra=1\n",
					Empty + "floorHeights=0,0\n",
					Empty + "gridStep=0\n",
					Fixture.Replace("|0=shape", "|1=shape"),
					Fixture.Replace("|0=shape", "|0=shape\n|1=SHAPE"),
					Fixture.Replace("||assetIndex=0", "||assetIndex=2"),
					Fixture.Replace("||position=-4,32,2", "||position=0,0"),
					Fixture.Replace("||rotation=3", "||rotation=4"),
					Fixture.Replace("||mirrorX=true", "||mirrorX=1"),
					Fixture.Replace("||customColor1=1", "||customColor1=256"),
					Fixture.Replace("||customColor1=1", "||typo=1"),
					Fixture.Replace("|||brightness=2.75", "|||brightness=NaN"),
					Fixture.Replace("|||shadows=1", "|||shadows=3"),
					Fixture.Replace("|||color=0,128,255", "|||color=0,128,256"),
					Fixture.Replace("|||shadows=1", "|||shadows=1\n|||shadows=2"),
				}
			)
			{
				Reject(() => mVoxelEnvironmentJNI.Parse(Invalid, "invalid"), "Invalid scene accepted: " + Invalid);
			}

			var Scratch = Path.Combine(Path.GetTempPath(), "VoxelJNI-" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(Scratch);

			try
			{
				var PathName = Path.Combine(Scratch, "roundtrip.VENV");
				mVoxelEnvironment.Save(PathName, mVoxelEnvironmentJNI.Parse(Fixture, "fixture"));
				
				Check(
					mVoxelEnvironment.Load(PathName).Instances.Count == 2
					&& !File.ReadAllText(PathName).StartsWith('{'),
					"Disk persistence did not use JNI."
				);
				
				var Original = File.ReadAllBytes(PathName);
				Reject(() => mVoxelEnvironment.Save(PathName, new() { GridStep = 0 }), "Invalid save succeeded.");
				
				Check(
					Original.SequenceEqual(File.ReadAllBytes(PathName))
					&& Directory.GetFiles(Scratch, "*.tmp").Length == 0,
					"Failed save damaged the existing file."
				);
			}
			finally
			{
				Directory.Delete(Scratch, true);
			}

			var SceneCount = 0;

			foreach (var Root in aArguments)
			{
				foreach (var PathName in Directory.EnumerateFiles(Root, "*.venv", SearchOption.AllDirectories))
				{
					var Scene = mVoxelEnvironment.Load(PathName);
					var Canonical = mVoxelEnvironmentJNI.Format(Scene);
					
					Check(
						Canonical == mVoxelEnvironmentJNI.Format(mVoxelEnvironmentJNI.Parse(Canonical, PathName)),
						"Shipped scene round trip changed: " + PathName
					);

					SceneCount += 1;
				}
			}

			Console.WriteLine($"PASS: {cChecks} JNI parser / scene checks, {SceneCount} shipped scenes.");
			return 0;
		}
		catch (Exception Error)
		{
			Console.Error.WriteLine(Error);
			return 1;
		}
	}
}