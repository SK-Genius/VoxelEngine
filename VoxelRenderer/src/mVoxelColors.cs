using System.Runtime.InteropServices;

public static partial class mVoxelRenderer
{
	public const tNat8 cCustomColor1 = 126;
	public const tNat8 cCustomColor2 = 127;
	public const tNat8 cTransparent = 128;

	public enum tSmoothingMode : byte
	{
		Off,
		Shrink3,
		Shrink2,
		Stay3,
		Expand2,
		Expand3,
	}

	public static tInt32 SmoothingScale(tSmoothingMode aMode) =>
	aMode is tSmoothingMode.Shrink2 or tSmoothingMode.Expand2 ? 2 : 3;

	public static tBool SmoothingExpands(tSmoothingMode aMode) =>
	aMode is tSmoothingMode.Expand2 or tSmoothingMode.Expand3;

	public static tText SmoothingName(tSmoothingMode aMode) => aMode switch
	{
		tSmoothingMode.Off => "Off",
		tSmoothingMode.Shrink3 => "3xShrink",
		tSmoothingMode.Shrink2 => "2xShrink",
		tSmoothingMode.Stay3 => "3xStay",
		tSmoothingMode.Expand2 => "2xExpand",
		tSmoothingMode.Expand3 => "3xExpand",
		_ => throw new System.ArgumentOutOfRangeException(nameof(aMode)),
	};

	public sealed class tCustomColors
	{
		public tColor First = RGB(4, 4, 4);
		public tColor Second = RGB(0, 0, 0);
		public tSmoothingMode SmoothMode;
		// Compatibility with clients using boolean smoothing.
		public tBool Smoothing
		{
			get => SmoothMode != tSmoothingMode.Off;
			set => SmoothMode = value ? (Smoothing ? SmoothMode : tSmoothingMode.Shrink3) : tSmoothingMode.Off;
		}

		public tCustomColors Copy() =>
		new()
		{
			First = First,
			Second = Second,
			SmoothMode = SmoothMode,
		};

		public tBool Same(tCustomColors aOther) =>
		First == aOther.First && Second == aOther.Second && SmoothMode == aOther.SmoothMode;
	}

	private static readonly ConditionalWeakTable<tColor[,,], tCustomColors> cCustomColors = new();

	public static tCustomColors CustomColors(tColor[,,] aVoxels) => cCustomColors.GetValue(aVoxels, _ => new());

	internal static void CopyCustomColors(tColor[,,] aSource, tColor[,,] aTarget) =>
	cCustomColors.AddOrUpdate(aTarget, CustomColors(aSource).Copy());

	public static void ShareCustomColors(tColor[,,] aSource, tColor[,,] aTarget)
	{
		if (ReferenceEquals(aSource, aTarget))
		{
			return;
		}
		
		cCustomColors.Remove(aTarget);
		cCustomColors.Add(aTarget, CustomColors(aSource));
	}

	public static tColor[,,] CloneVoxels(tColor[,,] aSource)
	{
		var Copy = (tColor[,,])aSource.Clone();
		CopyCustomColors(aSource, Copy);
		return Copy;
	}

	public static tBool IsEmpty(this tColor aColor) => (aColor.Value & 127) == 0;

	public static tBool IsTransparent(this tColor aColor) => (aColor.Value & cTransparent) != 0;

	public static tColor WithTransparency(this tColor aColor, tBool aTransparent) =>
	new() { Value = (tNat8)((aColor.Value & 127) | (aTransparent ? cTransparent : 0)) };

	public static tColor ResolveColor(tColor aColor, tCustomColors aColors)
	{
		var Index = aColor.Value & 127;
		
		var Value =
		Index == cCustomColor1 ? aColors.First.Value
		: Index == cCustomColor2 ? aColors.Second.Value
		: Index;
		
		return new() { Value = (tNat8)(Value | (aColor.Value & cTransparent)) };
	}

	public static tNat8 MaterialMask(tColor[,,] aVoxels)
	{
		if (aVoxels.Length == 0)
		{
			return 0;
		}
		
		tNat8 Mask = 0;

		foreach (var Color in MemoryMarshal.CreateReadOnlySpan(ref aVoxels[0, 0, 0], aVoxels.Length))
		{
			if (!Color.IsEmpty())
			{
				Mask |= (tNat8)(Color.IsTransparent() ? 2 : 1);
			}
			
			if ((Color.Value & 127) >= cCustomColor1)
			{
				Mask |= 4;
			}
			
			if (Mask == 7)
			{
				break;
			}
		}

		return Mask;
	}

	public sealed class tSpriteLayer(tSprite aSprite)
	{
		public tSprite Sprite = aSprite;
	}

	public static tSprite SpriteLayer(tSprite aSprite, tBool aTransparent) =>
	aTransparent
	? aSprite.IsTransparent
	? aSprite
	: aSprite.Transparent?.Sprite ?? default
	: aSprite.IsTransparent
	? default
	: aSprite;

	public static tSprite SampleLayer(tSprite aSprite, mV2.tV2 aUV, mV2.tV2 aScreen)
	{
		var Opaque = SpriteLayer(aSprite, false);
		var Transparent = SpriteLayer(aSprite, true);

		return
		((aScreen.X + aScreen.Y) & 1) == 0
		&& Transparent.Size != mV2.V2()
		&& !Transparent.Color[aUV.X, aUV.Y].IsEmpty()
		&& (Opaque.Size == mV2.V2() || Transparent.Deep[aUV.X, aUV.Y] <= Opaque.Deep[aUV.X, aUV.Y])
		? Transparent
		: Opaque;
	}
}