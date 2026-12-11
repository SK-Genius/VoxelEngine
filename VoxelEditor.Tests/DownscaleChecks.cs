using System;
using System.Linq;
using static mVoxelDownscale.tMode;
using static mVoxelRenderer;

internal static class DownscaleChecks
{
	internal static tInt32 Run()
	{
		var Checks = 0;
		var Red = RGBA(4, 0, 0, true);
		var Blocks = new tColor[10, 2, 2];
		var Counts = new[] { 0, 1, 4, 5, 8 };
		Blocks[0, 0, 0] = new() { Value = cTransparent };
		
		for (var Box = 0; Box < Counts.Length; Box++)
		{
			for (var I = 0; I < Counts[Box]; I++)
			{
				Blocks[Box * 2 + I / 4, I / 2 % 2, I % 2] = Red;
			}
		}

		Check(Blocks.Downscale(2, Shrink).Cast<tColor>().SequenceEqual([default, default, default, default, Red]), "Shrink must keep only the full box.");
		Check(Blocks.Downscale(2, Stay).Cast<tColor>().SequenceEqual([default, default, default, Red, Red]), "Stay must keep a strict occupied majority.");
		Check(Blocks.Downscale(2, Expand).Cast<tColor>().SequenceEqual([default, Red, Red, Red, Red]), "Expand must keep every occupied box.");

		var Solid = new tColor[6, 6, 6];
		var Blue = RGB(0, 0, 4);
		
		for (var X = 0; X < 6; X++)
		{
			for (var Y = 0; Y < 6; Y++)
			{
				for (var Z = 0; Z < 6; Z++)
				{
					Solid[X, Y, Z] = X is 0 or 5 || Y is 0 or 5 || Z is 0 or 5 ? Red : Blue;
				}
			}
		}

		CustomColors(Solid).First = RGB(0, 4, 0);
		CustomColors(Solid).SmoothMode = tSmoothingMode.Stay3;
		Solid[0, 0, 0] = new() { Value = cCustomColor1 | cTransparent };
		Solid[2, 2, 2] = default;
		Solid[3, 2, 2] = Solid[2, 3, 2] = Solid[2, 2, 3] = RGBA(0, 4, 0, true);
		Solid[2, 3, 3] = Solid[3, 2, 3] = Blue.WithTransparency(true);
		var Reduced = Solid.Downscale(2, Stay);
		Check(Reduced[0, 0, 0] == RGBA(3, 1, 0, true), "An outer voxel must average only outer RGB values, resolving custom colors first.");
		Check(Reduced[1, 1, 1] == Blue, "An inner voxel must exclude cavity surfaces from the RGB and transparency votes, with opaque ties.");
		Check(CustomColors(Reduced).Same(CustomColors(Solid)), "Downscaling lost material settings.");

		var Partial = new tColor[3, 2, 2];
		System.Runtime.InteropServices.MemoryMarshal.CreateSpan(ref Partial[0, 0, 0], Partial.Length).Fill(Red);
		Check(Partial.Downscale(2, Stay).Cast<tColor>().SequenceEqual([Red, default]), "A half-full box at the edge must remain empty in Stay mode.");
		Check(Partial.Downscale(2, Shrink)[1, 0, 0].IsEmpty(), "Shrink treated a partial edge box as full.");
		Check(Partial.Downscale(2, Expand)[1, 0, 0] == Red, "Expand discarded the final partial box.");
		Check(Partial.Downscale(tInt32.MaxValue, Expand)[0, 0, 0] == Red, "A large integer factor must collapse Expand to one box without overflow.");
		Check(Partial.Downscale(tInt32.MaxValue, Stay)[0, 0, 0].IsEmpty(), "A large factor must still use the full box volume for the majority.");

		var Sparse = new tColor[6, 6, 6];
		
		for (var X = 0; X < 6; X += 2)
		{
			for (var Y = 0; Y < 6; Y += 2)
			{
				for (var Z = 0; Z < 6; Z += 2)
				{
					Sparse[X, Y, Z] = Red;
				}
			}
		}

		Check(Sparse.Downscale(2, Expand)[1, 1, 1] == RGB(4, 4, 4), "A missing inner class must preserve the target occupancy with the default material.");
		Sparse[3, 4, 4] = Sparse[5, 4, 4] = Blue;
		Sparse[4, 3, 4] = Sparse[4, 5, 4] = Blue;
		Sparse[4, 4, 3] = Sparse[4, 4, 5] = Blue;
		var Donor = RGBA(1, 3, 2, true);
		Sparse[4, 4, 4] = Donor;
		Check(Sparse.Downscale(2, Expand)[1, 1, 1] == Donor, "The material fallback must use the matching source class.");
		return Checks;

		void Check(tBool aCondition, tText aMessage)
		{
			if (!aCondition)
			{
				throw new Exception(aMessage);
			}

			Checks++;
		}
	}
}