using System;
using System.IO;
using System.Linq;
using static mV2;
using static mV3;
using static mVoxelRenderer;

internal static class AssetSmoothingChecks
{
	internal static tInt32 Run()
	{
		var Checks = 0;
		
		void Check(tBool aValue, tText aMessage)
		{
			if (!aValue)
			{
				throw new Exception(aMessage);
			}
			
			Checks++;
		}
		
		var Identity = mM3x3.M3x3(V3(1, 0, 0), V3(0, 1, 0), V3(0, 0, 1));
		
		var Camera = new tCamera
		{
			M = Identity,
			InvM = Identity,
			Det = 1,
		};

		for (var Count = 0; Count <= 9; Count++)
		{
			var Samples = CreateSprite(V2(3))._Clear();
			
			for (var I = 0; I < Count; I++)
			{
				Samples.Color[I % 3, I / 3] = RGB(4, 0, 0);
				Samples.Deep[I % 3, I / 3] = 30;
			}
			
			var Low = mSpriteSmoothing.Reduce(Samples, Camera, V2(1), V2(1), V2(), V3(9));
			
			Check(
				Low.Color[0, 0].IsEmpty() == (Count < 5),
				"The 3x3 majority must require at least five occupied samples."
			);
			
			if (Count >= 5)
			{
				Check(
					Low.Deep[0, 0] == 10 && mSpriteSmoothing.PixelRgb(Low, 0, 0) == V3(252, 0, 0),
					"Reduction did not restore original depth units or RGB."
				);
			}
		}

		var Mixed = CreateSprite(V2(3))._Clear();
		
		for (var Count = 0; Count <= 4; Count++)
		{
			var Samples = CreateSprite(V2(2))._Clear();
			for (var I = 0; I < Count; I++) { Samples.Color[I % 2, I / 2] = RGB(4, 0, 0); Samples.Deep[I % 2, I / 2] = 20; }
			var Low = mSpriteSmoothing.Reduce(Samples, Camera, V2(1), V2(1), V2(), V3(9), aScale: 2);
			Check(Low.Color[0, 0].IsEmpty() == (Count < 3), "2x2 reduction must require a strict occupied majority.");
			if (Count >= 3) { Check(Low.Deep[0, 0] == 10, "2x reduction lost original depth units."); }
		}
		
		for (var I = 0; I < 5; I++)
		{
			Mixed.Color[I % 3, I / 3] = I < 3 ? RGB(4, 0, 0) : RGB(0, 0, 4);
			Mixed.Deep[I % 3, I / 3] = (tInt16)(30 + 3 * I);
			Mixed.Normal[I % 3, I / 3] = I < 3 ? ((tInt8)127, (tInt8)0) : ((tInt8)0, (tInt8)(-127));
		}
		
		var Average = mSpriteSmoothing.Reduce(Mixed, Camera, V2(1), V2(1), V2(), V3(9));
		
		Check(
			Average.Color[0, 0] == RGB(0, 0, 4) && Average.Deep[0, 0] == 12,
			"Reduction must keep a covered material and average depth over occupied samples."
		);
		
		Check(
			Math.Abs(Average.Normal[0, 0].U - 106) <= 1 && Math.Abs(Average.Normal[0, 0].V + 70) <= 1,
			"Normals must average directions and be normalized."
		);
		
		for (var I = 0; I < 5; I++)
		{
			Mixed.Color[I % 3, I / 3] = new() { Value = I < 3 ? cCustomColor1 : cCustomColor2 };
		}
		
		var Custom = mSpriteSmoothing.Reduce(Mixed, Camera, V2(1), V2(1), V2(), V3(9));
		
		Check(
			mSpriteSmoothing.PixelRgb(Custom, 0, 0, new() { First = RGB(4, 0, 0), Second = RGB(0, 0, 4) })
			== V3(0, 0, 252),
			"Reduction lost the chosen custom color slot."
		);
		
		Check(
			mSpriteSmoothing.PixelRgb(Custom, 0, 0, new() { First = RGB(0, 4, 0), Second = RGB(4, 0, 0) })
			== V3(252, 0, 0),
			"The chosen slot must resolve against the instance palette."
		);

		var Cream = RGB(4, 4, 2);
		var Green = RGB(2, 4, 1);
		var Tile = CreateSprite(V2(6, 3))._Clear();

		for (var X = 0; X < 6; X++)
		for (var Y = 0; Y < 3; Y++)
		{
			Tile.Color[X, Y] = X is >= 2 and <= 3 ? Green : Cream;
			Tile.Deep[X, Y] = 30;
		}

		var Reduced = mSpriteSmoothing.Reduce(Tile, Camera, V2(2, 1), V2(2, 1), V2(), V3(9));
		Check(Reduced.Color[0, 0] == Green && Reduced.Color[1, 0] == Cream && Reduced.Rgb.Cast<tInt32>().All(C => C == 0), "An axis-aligned material pattern acquired intermediate colors.");
		
		var High = CreateSprite(V2(15, 9))._Clear();

		void Cell(tSprite aHigh, tInt32 aX, tInt32 aY, (tInt8, tInt8) aNormal, tColor aColor, tInt16 aDepth, tInt32 aCount = 9)
		{
			for (var I = 0; I < aCount; I++)
			{
				var X = aX * 3 + I % 3;
				var Y = aY * 3 + I / 3;
				aHigh.Color[X, Y] = aColor;
				aHigh.Normal[X, Y] = aNormal;
				aHigh.Deep[X, Y] = aDepth;
			}
		}

		Cell(High, 0, 0, (127, 0), RGB(4, 0, 0), 30);
		Cell(High, 1, 0, (0, -127), RGB(0, 0, 4), 60, 5);
		Cell(High, 1, 1, (0, 0), RGB(0, 4, 0), 45);
		Cell(High, 2, 0, (0, 0), RGB(4, 4, 4), 90, 4);
		Cell(High, 3, 0, (0, 0), RGB(4, 4, 0), 90);
		Cell(High, 4, 2, (0, 0), RGB(4, 0, 4), 30);
		var HighNormals = High.Normal.Cast<(tInt8, tInt8)>().ToArray();
		var Blur = mSpriteSmoothing.Reduce(High, Camera, V2(5, 3), V2(5, 3), V2(), V3(9));
		
		Check(
			Blur.Size == V2(5, 3)
			&& Blur.Color.Cast<tColor>().Count(a => !a.IsEmpty()) == 5
			&& Blur.Color[2, 0].IsEmpty(),
			"The normal blur must preserve size and occupancy, including the downscale majority."
		);
		
		Check(
			Blur.Normal[0, 0] == ((tInt8)111, (tInt8)(-55)) && Blur.Normal[1, 1] == ((tInt8)28, (tInt8)(-55)),
			"The normal blur must weight center/side/diagonal samples 4/2/1 and include valid Z normals."
		);
		
		Check(
			Blur.Normal[1, 0] == ((tInt8)52, (tInt8)(-104)),
			"Weighted normal filtering must read the original reduced map, without in-place feedback or coverage weighting."
		);
		
		Check(
			Blur.Normal[3, 0] == default && Blur.Normal[4, 2] == default,
			"The normal blur exceeded its 3x3 window or changed an isolated normal."
		);
		
		Check(
			Blur.Color[0, 0] == RGB(4, 0, 0)
			&& Blur.Color[1, 0] == RGB(0, 0, 4)
			&& mSpriteSmoothing.PixelRgb(Blur, 0, 0) == V3(252, 0, 0),
			"Normal filtering changed colors."
		);
		
		Check(
			Blur.Deep[0, 0] == 10 && Blur.Deep[1, 0] == 20 && Blur.PosBits[0, 0] == 44 && Blur.PosBits[1, 0] == 60,
			"Normal filtering changed depth or original position bits."
		);
		
		Check(
			HighNormals.SequenceEqual(High.Normal.Cast<(tInt8, tInt8)>()),
			"The normal filter changed the temporary high-resolution normal map."
		);
		
		var Glass = CreateSprite(High.Size)._Clear();
		Glass.IsTransparent = true;
		Cell(Glass, 0, 0, (-127, 0), RGB(4, 4, 4).WithTransparency(true), 30);
		Cell(Glass, 1, 1, (0, 0), RGB(4, 4, 4).WithTransparency(true), 30);
		High.Transparent = new(Glass);
		var Layered = mSpriteSmoothing.Reduce(High, Camera, V2(5, 3), V2(5, 3), V2(), V3(9));
		
		Check(
			Layered.Normal[0, 0] == Blur.Normal[0, 0]
			&& Layered.Transparent!.Sprite.Normal[0, 0] == ((tInt8)(-123), (tInt8)0)
			&& Layered.Transparent.Sprite.Normal[1, 1] == ((tInt8)(-31), (tInt8)0),
			"Opaque and transparent normal maps must be weighted independently."
		);
		
		Check(
			Layered.Transparent!.Sprite.Size == Blur.Size
			&& Layered.Transparent.Sprite.IsTransparent
			&& Layered.Transparent.Sprite.Color[0, 0].IsTransparent()
			&& Layered.Transparent.Sprite.Color[1, 0].IsEmpty(),
			"Normal filtering changed the transparent material layer or expanded its mask."
		);
		
		var Source = mVoxelSprite.Create(4);
		Source[1, 1, 1] = RGB(4, 0, 0);
		CustomColors(Source).First = RGB(2, 3, 4);
		CustomColors(Source).Second = RGB(1, 2, 3);
		CustomColors(Source).Smoothing = true;
		var Clone = CloneVoxels(Source);
		
		Check(
			CustomColors(Clone).Smoothing && CustomColors(Clone).Same(CustomColors(Source)),
			"Cloning lost asset options."
		);
		
		CustomColors(Clone).Smoothing = false;
		Check(CustomColors(Source).Smoothing, "Clone options alias the original.");
		
		Check(
			CreateBlock(Source).Smoothing && !CreateBlock(Source).Equals(CreateBlock(Clone)),
			"Sprite cache keys must distinguish smoothing options."
		);
		
		var Folder = Path.Combine(Path.GetTempPath(), "AssetSmoothing-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);

		try
		{
			var PathName = Path.Combine(Folder, "item_Test.van");
			mVoxelSprite.Save(PathName, Source);
			var Bytes = File.ReadAllBytes(PathName);
			
			Check(
				Bytes.Length >= mVoxelAnimation.cHeaderSize + 6
				&& Bytes[21] == (tNat8)CustomColors(Source).SmoothMode
				&& Bytes[19] == CustomColors(Source).First.Value
				&& Bytes[20] == CustomColors(Source).Second.Value,
				"The VAN header must preserve smoothing and both material defaults."
			);
			
			var Loaded = mVoxelSprite.Load(PathName);
			
			Check(
				CustomColors(Loaded).Same(CustomColors(Source))
				&& Loaded.Cast<tColor>().SequenceEqual(Source.Cast<tColor>()),
				"Asset flag round trip changed geometry or colors."
			);
		}
		finally
		{
			Directory.Delete(Folder, true);
		}

		return Checks;
	}
}