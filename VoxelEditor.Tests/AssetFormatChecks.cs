using System;
using System.IO;
using System.Linq;

internal static class AssetFormatChecks
{
	internal static tInt32 Run(tText aRoot)
	{
		var Count = 0;
		
		foreach (var PathName in Directory.EnumerateFiles(aRoot, "*", SearchOption.AllDirectories))
		{
			var Extension = Path.GetExtension(PathName);
			if (Extension.Equals(".vxx", StringComparison.OrdinalIgnoreCase)) { throw new Exception("Removed format remains: " + PathName); }
			if (!mVoxelAnimation.IsFile(PathName)) { continue; }
			var Bytes = File.ReadAllBytes(PathName);
			var Clip = mVoxelAnimation.Decode(Bytes);
			if (!Bytes.SequenceEqual(mVoxelAnimation.Encode(Clip))) { throw new Exception("VAN clip did not round-trip byte for byte: " + PathName); }
			Count++;
			if (Count % 250 == 0) { Console.WriteLine($"Validated {Count} VAN clips."); }
		}
		
		Console.WriteLine($"PASS: {Count} VAN files decoded and encoded byte for byte; no removed files remain.");
		return 0;
	}
}