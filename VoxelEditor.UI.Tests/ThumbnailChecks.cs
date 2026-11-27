using System;
using System.IO;
using System.Linq;
using static mVoxelRenderer;

internal static class ThumbnailChecks
{
	internal static tInt32 Run(IntPtr aRenderer, tBool aGpu = false)
	{
		var Checks = 0;
		var Scratch = Path.Combine(Path.GetTempPath(), "VoxelThumbnails-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Scratch);

		try
		{
			using var Cache = new mVoxelThumbnails.tCache();
			Cache.UseGpu(aGpu);
			var Voxels = mVoxelSprite.Create(16);
			var Empty = Cache.GetCurrent(aRenderer, Voxels, 0);
			
			Check(
				Empty.Empty
				&& Empty.Texture != IntPtr.Zero
				&& Empty.ReadPixelsForValidation().All(aPixel => aPixel == mVoxelThumbnails.cBackground),
				"Empty sprites must have an explicit empty preview."
			);
			
			Voxels[4, 4, 4] = RGB(4, 4, 4);
			var Cube = Cache.GetCurrent(aRenderer, Voxels, 1);
			
			Check(
				!Cube.Empty
				&& Cube.ReadPixelsForValidation().Length == 128 * 128
				&& Cube.ReadPixelsForValidation()
				.Where(aPixel => aPixel != mVoxelThumbnails.cBackground)
				.Distinct()
				.Count() >= 3,
				"The isometric preview must show three shaded faces."
			);
			
			Check(
				Empty.Texture == IntPtr.Zero && ReferenceEquals(Cube, Cache.GetCurrent(aRenderer, Voxels, 1)),
				"Changed previews were not released or unchanged previews were rendered again."
			);
			
			var Shifted = mVoxelSprite.Create(16);
			Shifted[0, 8, 0] = Voxels[4, 4, 4];
			
			Check(
				Cube.ReadPixelsForValidation()
				.SequenceEqual(Cache.GetCurrent(aRenderer, Shifted, 1).ReadPixelsForValidation()),
				"Sparse sprites were not cropped and centered consistently."
			);
			
			Check(
				Voxels[4, 4, 4] == RGB(4, 4, 4) && Voxels.Cast<tColor>().Count(aColor => aColor.Value != 0) == 1,
				"Creating a preview modified the voxel data."
			);
			
			var EvenBounds = mVoxelSprite.Create(16);

			for (var X = 7; X < 9; X += 1)
			{
				for (var Y = 6; Y < 9; Y += 1)
				{
					for (var Z = 6; Z < 9; Z += 1)
					{
						EvenBounds[X, Y, Z] = RGB(4, 4, 4);
					}
				}
			}

			Check(
				!Cache.GetCurrent(aRenderer, EvenBounds, 0).Empty,
				"Even occupied bounds at the array edge crashed the supersampled thumbnail."
			);

			var Solid = mVoxelSprite.Create(4);

			for (var X = 0; X < 3; X += 1)
			{
				for (var Y = 0; Y < 3; Y += 1)
				{
					for (var Z = 0; Z < 3; Z += 1)
					{
						Solid[X, Y, Z] = RGB(4, 1, 2);
					}
				}
			}

			var SolidPixels = Cache.GetCurrent(aRenderer, Solid, 0).ReadPixelsForValidation().ToArray();
			Solid[1, 1, 1] = RGB(0, 0, 4);
			
			Check(
				SolidPixels.SequenceEqual(Cache.GetCurrent(aRenderer, Solid, 1).ReadPixelsForValidation()),
				"An occluded inner voxel leaked into the thumbnail."
			);

			Solid[1, 1, 2] = RGB(0, 4, 0);
			var TopPixels = Cache.GetCurrent(aRenderer, Solid, 3).ReadPixelsForValidation().ToArray();

			var TopFace = TopPixels
			.Select((aPixel, aIndex) => (Pixel: aPixel, Y: aIndex / 128))
			.Where(a => ((a.Pixel >> 8) & 255) > Math.Max((a.Pixel >> 16) & 255, a.Pixel & 255) * 2)
			.ToArray();

			Check(TopFace.Length > 0, "The +Z face is hidden: the preview looks up from below.");
			
			var Visible = TopPixels
			.Select((aPixel, aIndex) => (Pixel: aPixel, Y: aIndex / 128))
			.Where(a => a.Pixel != mVoxelThumbnails.cBackground);
			
			Check(TopFace.Average(a => a.Y) < Visible.Average(a => a.Y), "Positive Z must project upward on screen.");
			Solid[1, 1, 0] = RGB(0, 0, 4);
			
			Check(
				TopPixels.SequenceEqual(Cache.GetCurrent(aRenderer, Solid, 4).ReadPixelsForValidation()),
				"The hidden -Z face leaked into the view from above."
			);

			var PathName = Path.Combine(Scratch, "asset.vxx");
			mVoxelSprite.Save(PathName, Solid);
			var FileImage = Cache.GetFileForValidation(aRenderer, PathName);
			
			Check(
				ReferenceEquals(FileImage, Cache.GetFileForValidation(aRenderer, PathName)),
				"Unchanged asset thumbnails were rendered again."
			);
			
			mVoxelSprite.Save(PathName, mVoxelSprite.Create(4));
			File.SetLastWriteTimeUtc(PathName, DateTime.UtcNow.AddMinutes(1));
			
			Check(
				Cache.GetFileForValidation(aRenderer, PathName).Empty
				&& ReferenceEquals(FileImage, Cache.GetFileForValidation(aRenderer, PathName)),
				"Changed files retained an outdated thumbnail."
			);
			
			Cache.Invalidate(PathName);
			File.WriteAllBytes(PathName, new tNat8[1]);
			var Invalid = Cache.GetFileForValidation(aRenderer, PathName);
			
			Check(
				Invalid.Error != null
				&& !Invalid.Loading
				&& ReferenceEquals(Invalid, Cache.GetFileForValidation(aRenderer, PathName)),
				"Invalid asset files need a cached placeholder."
			);
			
			var Missing = Cache.GetFileForValidation(aRenderer, Path.Combine(Scratch, "missing.vxx"));
			Check(Missing.Error != null, "Missing files crashed thumbnail generation.");

			mVoxelThumbnails.tImage? Oldest = null;

			for (var I = 0; I <= 160; I += 1)
			{
				var Path = System.IO.Path.Combine(Scratch, $"cache-{I}.vxx");
				mVoxelSprite.Save(Path, mVoxelSprite.Create(1));
				var Image = Cache.GetFileForValidation(aRenderer, Path);
				
				if (I == 0)
				{
					Oldest = Image;
				}
			}

			Check(
				Oldest!.Texture != IntPtr.Zero
				&& ReferenceEquals(
					Oldest,
					Cache.GetFileForValidation(aRenderer, System.IO.Path.Combine(Scratch, "cache-0.vxx"))
				),
				"Scrolling evicted or replaced a loaded thumbnail."
			);
			
			var Last = Cache.GetCurrent(aRenderer, Voxels, 3);
			Cache.Dispose();
			Check(Last.Texture == IntPtr.Zero, "Closing the cache did not release the current preview.");
		}
		finally
		{
			Directory.Delete(Scratch, recursive: true);
		}

		return Checks;

		void Check(tBool aCondition, tText aMessage)
		{
			if (!aCondition)
			{
				throw new Exception(aMessage);
			}
			
			Checks += 1;
		}
	}
}