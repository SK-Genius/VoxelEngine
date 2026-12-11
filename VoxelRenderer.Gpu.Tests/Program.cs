using System;
using System.IO;
using System.Linq;

internal static class Program
{
	[STAThread]
	private static tInt32 Main(tText[] aArguments)
	{
		Directory.SetCurrentDirectory(AppContext.BaseDirectory);

		try
		{
			if (aArguments.Contains("--benchmark"))
			{
				return Benchmark.Run();
			}

			var Checks =
			aArguments.Contains("--smoothing-position-checks") ? SmoothingPositionChecks.Run()
			: aArguments.Contains("--voxel-brick-checks") ? VoxelBrickChecks.Run()
			: aArguments.Contains("--material-checks") ? MaterialChecks.Run()
			: aArguments.Contains("--atlas-checks") ? AtlasChecks.Run()
			: aArguments.Contains("--smoothing-checks") ? SmoothingChecks.Run()
			: aArguments.Contains("--smoothing-tile-checks") ? SmoothingChecks.Run(true)
			: aArguments.Contains("--batch-checks") ? BatchChecks.Run()
			: ResidentChecks.Run()
			+ BatchChecks.Run()
			+ VisibilityChecks.Run()
			+ AtlasChecks.Run()
			+ MaterialChecks.Run()
			+ VoxelBrickChecks.Run()
			+ SmoothingChecks.Run();

			Console.WriteLine($"PASS: {Checks} resident GPU/CPU checks.");
			return 0;
		}
		catch (Exception Error)
		{
			Console.Error.WriteLine(Error);
			return 1;
		}
	}
}