using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using static mFileWatcher;
using static mHotReload;
using static mM3x3;
using static mMath;
using static mStd;
using static mV2;
using static mV3;

public static partial class mVoxelRenderer
{
	public interface iRenderer : System.IDisposable
	{
		tText Name { get; }
		tPixel ReadPixel(tV2 aPixel);
	}

	public readonly record struct tPixel(
		tColor Color,
		tInt32 Depth,
		(tInt8 U, tInt8 V) Normal,
		tV3 Position,
		tInt32 Instance
	);

	public static tPixel GetPixel(this ref tRenderEnv aEnvironment, tSprite aSprite, tV2 aPixel)
	{
		if (aEnvironment.Renderer is { } Native)
		{
			return Native.ReadPixel(aPixel);
		}
		
		if (!aPixel.IsInRange(V2(), aSprite.Size - V2(1)))
		{
			return new(default, tInt16.MaxValue, default, V3(), -1);
		}
		
		aPixel = OccupiedSample(aEnvironment.Camera, aSprite, aPixel);
		var Position = aEnvironment.To3D(aSprite, aPixel);
		
		return new(
			aSprite.Color[aPixel.X, aPixel.Y],
			aSprite.Deep[aPixel.X, aPixel.Y],
			aSprite.Normal[aPixel.X, aPixel.Y],
			Position,
			-1
		);
	}

	// Prefer the subpixel under the cursor. The other colors of the box can still
	// make a voxel visible in the output when that subpixel is empty.
	public static tV2 OccupiedSample(tCamera aCamera, tSprite aSprite, tV2 aPixel)
	{
		if (aCamera.Samples != 2 || aSprite.Deep[aPixel.X, aPixel.Y] != tInt16.MaxValue) { return aPixel; }
		var X = aPixel.X ^ 1;
		var Y = aPixel.Y ^ 1;
		if (X < aSprite.Size.X && aSprite.Deep[X, aPixel.Y] != tInt16.MaxValue) { return V2(X, aPixel.Y); }
		if (Y < aSprite.Size.Y && aSprite.Deep[aPixel.X, Y] != tInt16.MaxValue) { return V2(aPixel.X, Y); }
		return X < aSprite.Size.X && Y < aSprite.Size.Y && aSprite.Deep[X, Y] != tInt16.MaxValue ? V2(X, Y) : aPixel;
	}

	public class tRendererDLL
	{
		public required tFunc<tCamera, tSprite, tV2, tV3> To3D;
		public required tMeth<tRenderEnv, tSprite, tShadow, System.IntPtr, tV2, tDebugRenderMode> _RenderToBuffer;
		public required tMeth<tRenderEnv, tSprite, tShadow, tBlock, tV3> _DrawTo;
		
		public required tMeth<
			tRenderEnv,
			tSprite,
			tShadow,
			IReadOnlyList<(tV3 Pos, tBlock Block)>,
			IReadOnlyList<(tV3 Pos, tBlock Block)>?
		> _DrawScene;
		
		public required tMeth<tRenderEnv, IReadOnlyList<tBlock>> _PrepareSprites;
		public required System.Func<tCamera, tBlock, tV2, tV2, tV2, tSprite> BuildSprite;
	}

	public struct tBlock
	{
		public tInt32 Id;
		public tColor[,,] Colors;
		public tNat8 Materials;
		public tCustomColors CustomColors;
		public tBool Smoothing;
		public tSmoothingMode SmoothMode;
		public tObjectView? View;

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public override tInt32 GetHashCode() => System.HashCode.Combine(this.Id, this.Smoothing, this.SmoothMode, this.View);

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public override tBool Equals(System.Object? a) =>
		a is tBlock Block && this.Id == Block.Id && this.Smoothing == Block.Smoothing && this.SmoothMode == Block.SmoothMode && this.View == Block.View;
	}

	[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tBlock CreateBlock(tColor[,,] aColors) =>
	new tBlock
	{
		Id = HashBlock(aColors),
		Colors = aColors,
		Materials = MaterialMask(aColors),
		CustomColors = CustomColors(aColors),
		Smoothing = CustomColors(aColors).Smoothing,
		SmoothMode = CustomColors(aColors).SmoothMode,
	};

	[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tInt32 HashBlock(tColor[,,] aColors)
	{
		var Size = aColors.GetSize();

		var Hash = 0;
		AddToHash(ref Hash, Size.X);
		AddToHash(ref Hash, Size.Y);
		AddToHash(ref Hash, Size.Z);

		for (var Z = 0; Z < Size.Z; Z += 1)
		{
			for (var Y = 0; Y < Size.Y; Y += 1)
			{
				for (var X = 0; X < Size.X; X += 1)
				{
					AddToHash(ref Hash, aColors[X, Y, Z].Value);
				}
			}
		}

		return Hash;
	}

	[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tV3 GetSize(this tBlock a) => a.Colors.GetSize();

	[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static tInt32 AddToHash(ref tInt32 aHash, tInt32 aValue)
	{
		aHash ^= aHash << 13;
		aHash ^= aHash >> 17;
		aHash ^= aHash << 5;
		aHash ^= 0x12_34_56_78;
		aHash ^= aValue;
		return aHash;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tV3 To3D(this ref tRenderEnv aRenderEnv, tSprite aSprite, tV2 aV2)
	{
		if (aV2.X < 0 || aV2.Y < 0 || aV2.X >= aSprite.Size.X || aV2.Y >= aSprite.Size.Y)
		{
			return V3();
		}
		
		if (aRenderEnv.Renderer is { } Native)
		{
			return Native.ReadPixel(aV2).Position;
		}

		return aRenderEnv.HotReload.DLL.To3D(aRenderEnv.Camera, aSprite, aV2);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static unsafe ref tRenderEnv _RenderToBuffer(
		this ref tRenderEnv aRenderEnv,
		tSprite aSprite,
		tShadow aShadow,
		System.IntPtr aBuffer,
		tV2 aBufferSize,
		tDebugRenderMode aDebugRenderMode
	)
	{
		if (aRenderEnv.Renderer != null)
		{
			throw new System.InvalidOperationException("GPU frames must use the resident renderer.");
		}
		
		aRenderEnv.HotReload.DLL._RenderToBuffer(
			ref aRenderEnv,
			aSprite,
			aShadow,
			aBuffer,
			aBufferSize,
			aDebugRenderMode
		);

		return ref aRenderEnv;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static unsafe ref tRenderEnv _DrawTo(
		this ref tRenderEnv aRenderEnv,
		tSprite aCanvas,
		tShadow aShadow,
		tBlock aBlock,
		tV3 aOffset
	)
	{
		return ref aRenderEnv.HotReload.DLL._DrawTo(ref aRenderEnv, aCanvas, aShadow, aBlock, aOffset);
	}

	// Complete software scene: prepare cache misses before composing disjoint tiles.
	public static ref tRenderEnv _PrepareSprites(this ref tRenderEnv aEnv, IReadOnlyList<tBlock> aBlocks) =>
	ref aEnv.HotReload.DLL._PrepareSprites(ref aEnv, aBlocks);

	public static ref tRenderEnv _DrawScene(
		this ref tRenderEnv aEnv,
		tSprite aCanvas,
		tShadow aShadow,
		IReadOnlyList<(tV3 Pos, tBlock Block)> aItems,
		IReadOnlyList<(tV3 Pos, tBlock Block)>? aShadowItems = null
	)
	{
		return ref aEnv.HotReload.DLL._DrawScene(ref aEnv, aCanvas, aShadow, aItems, aShadowItems);
	}

	[System.Flags]
	public enum tAxis
	{
		_ = 0,
		X = 1,
		Y = 2,
		Z = 4,
	};

	public struct tCamera
	{
		public tM3x3 M;
		public tM3x3 InvM;
		public tInt32 Det;
		public tInt32 DepthOffset;

		// Screen sample spacing in projection pixels is Step / Samples.
		// A 2x canvas keeps odd zoom factors by alternating integer sample gaps.
		public tInt32 PixelStep;
		public readonly tInt32 Step => System.Math.Max(1, this.PixelStep);
		public tInt32 PixelSamples;
		public readonly tInt32 Samples => System.Math.Max(1, this.PixelSamples);
		public readonly tReal32 SampleSpacing => (tReal32)this.Step / this.Samples;
		public readonly tV2 SampleOffset(tV2 aPixel) => aPixel * this.Step / this.Samples;

		public tAxis[,] NormalPattern;
		public tInt16[,] DeepPattern;
	}

	public readonly record struct tLightColors(tV3 Ambient, tV3 Directional)
	{
		public static readonly tLightColors Default = new(V3(50), V3(255));
		public const tInt32 cIrradianceScale = 255 * 256;

		public tV3 ScaledIrradiance(tInt32 aDirect) => this.Ambient * 255 + this.Directional * aDirect;
	}

	public struct tRenderEnv
	{
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public tRenderEnv() { }

		public tCamera Camera;
		public iRenderer? Renderer;

		public tBool ParallelSoftware = true;
		public mPointLighting.tFrame? PointLighting;
		public tInt32 DepthOutlineThreshold;
		public tInt32 DepthOutlineRadius256;
		public tV2? DepthOutlineCursor;

		public tInt32 Dir;
		public tInt32 Angle;

		public tM3x3[,] Matrixes = new tM3x3[0, 0];
		public tAxis[,][,] NormalPatterns = new tAxis[0, 0][,];
		public tInt16[,][,] DeepPatterns = new tInt16[0, 0][,];
		public tInt32 PatternScale = 1;

		public tHotReload<tRendererDLL> HotReload = new(new FileInfo("./VoxelRenderer.HotReload.dll"));

		public tFileWatcher PatternFileWatcher = new(
			//new FileInfo("./Patterns1_2x5.txt")
			//new FileInfo("./Patterns2_3x7.txt")
			//new FileInfo("./Patterns3_4x7.txt")
			new FileInfo("./Patterns4_6x9.txt")
		);

		public tV3 LightDirection;
		public tLightColors LightColors = tLightColors.Default;
		public readonly tBool HasDirectionalLight => this.LightDirection != V3() && this.LightColors.Directional != V3();
		public tBool SmoothingEnabled = true;

		public Dictionary<(tM3x3, tBlock), tSprite> SpriteBuffer = new();
		public Dictionary<(tM3x3 Matrix, tBlock Block, tV2 Min, tV2 Size), tSprite> SpriteClips = new();
		public Dictionary<(tV3 LightDirection, tInt32 LayerOffset, tBlock Block), tShadow> ShadowBuffer = new();
	}

	[DebuggerDisplay("{Value}")]
	public struct tColor : System.IEquatable<tColor>
	{
		public readonly tBool Equals(tColor aOther) => this.Value == aOther.Value;

		public override readonly tBool Equals(System.Object? aOther) => aOther is tColor Value && this.Equals(Value);

		public override readonly tInt32 GetHashCode() => System.HashCode.Combine(this.Value);

		public tNat8 Value;

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static tBool operator ==(tColor a1, tColor a2) => a1.Value == a2.Value;

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static tBool operator !=(tColor a1, tColor a2) => a1.Value != a2.Value;

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static tColor operator &(tColor aColor, tNat8 aMask) =>
		new tColor { Value = (tNat8)(aColor.Value & aMask) };
	}

	public struct tShadow
	{
		public tV2 Size;
		public tV2 Offset;

		// Add to frame-relative positions before projecting into the world-fixed shadow grid.
		public tV3 Origin;
		public tShadowMode Mode;
		public tInt16[,] Deep;
	}

	public struct tSprite
	{
		public tV2 Size;
		public tColor[,] Color;
		public (tInt8 U, tInt8 V)[,] Normal;
		public tInt16[,] Deep;
		public tNat8[,] PosBits;

		// Resolved RGB uses bit 24 as a presence marker; palette indices stay intact.
		public tInt32[,] Rgb;
		public tBool IsTransparent;
		public tSpriteLayer? Transparent;
	}

	[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tValue[,] ToArray2D<tValue>(this List<tValue[]> a)
	{
		return a.SelectMany((aRow, aRowNr) => aRow.Select((aVal, aColNr) => (V: aRowNr, U: aColNr, Val: aVal)))
		.Aggregate(
			new tValue[a[0].Length, a.Count],
			(aRes, a) =>
			{
				aRes[a.U, a.V] = a.Val;
				return aRes;
			}
		);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tRenderEnv CreateEnv()
	{
		var RenderEnv = new tRenderEnv();

		return RenderEnv._LoadPatterns()._Update();
	}

	public static ref tRenderEnv _LoadPatterns(this ref tRenderEnv aRenderEnv) =>
	ref aRenderEnv._LoadPatterns(aRenderEnv.PatternFileWatcher.File);

	public static ref tRenderEnv _LoadPatterns(this ref tRenderEnv aRenderEnv, FileInfo aFile)
	{
		var File = aFile;

		var AngelParts = 0;
		var QuoterParts = 0;
		var Angel = 0;
		var Dir = -1;

		var MRow = 0;
		var M = M3x3();
		var NormalPattern = new List<tAxis[]>();
		var DeepPattern = new List<tInt16[]>();

		var IsFirstLine = true;
		var LineNr = 1;

		try
		{
			foreach (var Line in System.IO.File.ReadAllLines(File.FullName))
			{
				if (IsFirstLine)
				{
					IsFirstLine = false;

					var Parts = Line.Split('x');
					AngelParts = tInt32.Parse(Parts[0]);
					QuoterParts = tInt32.Parse(Parts[1]);
					aRenderEnv.Matrixes = new tM3x3[AngelParts, QuoterParts];
					aRenderEnv.DeepPatterns = new tInt16[AngelParts, QuoterParts][,];
					aRenderEnv.NormalPatterns = new tAxis[AngelParts, QuoterParts][,];
				}
				else if (Line.StartsWith('#') || tText.IsNullOrWhiteSpace(Line))
				{
					if (Dir < 0)
					{
						Dir += 1;
						continue;
					}

					aRenderEnv.Matrixes[Dir, Angel] = M;
					MRow = 0;

					aRenderEnv.DeepPatterns[Dir, Angel] = DeepPattern.ToArray2D();
					DeepPattern.Clear();

					aRenderEnv.NormalPatterns[Dir, Angel] = NormalPattern.ToArray2D();
					NormalPattern.Clear();

					if (Line.StartsWith('#'))
					{
						Angel = 0;
						Dir += 1;
					}
					else
					{
						Angel += 1;
					}
				}
				else if (Line.StartsWith('|'))
				{
					var Row = Line.Substring(1)
					.Split(
						' ',
						System.StringSplitOptions.RemoveEmptyEntries | System.StringSplitOptions.TrimEntries
					)
					.Select(tInt32.Parse)
					.ToArray();

					M = MRow switch
					{
						0 => M3x3(V3(Row[0], Row[1], Row[2]), M.Y, M.Z),
						1 => M3x3(M.X, V3(Row[0], Row[1], Row[2]), M.Z),
						2 => M3x3(M.X, M.Y, V3(Row[0], Row[1], Row[2])),
						_ => M,
					};

					MRow += 1;
				}
				else
				{
					var Row = Line.Split(
						' ',
						System.StringSplitOptions.RemoveEmptyEntries | System.StringSplitOptions.TrimEntries
					)
					.Select(
						_ =>
						(
							Axis: _[0] switch
							{
								'x' => tAxis.X,
								'y' => tAxis.Y,
								'z' => tAxis.Z,
								_ => tAxis._,
							},
							Deep: (tInt16)(_[1] - '0')
						)
					)
					.ToArray();

					NormalPattern.Add(Row.Select(_ => _.Axis).ToArray());
					DeepPattern.Add(Row.Select(_ => _.Deep).ToArray());
				}

				LineNr += 1;
			}
		}
		catch (System.Exception e)
		{
			System.Console.Error.WriteLine($"Error in {File.FullName}:{LineNr}: {e.Message}");
			throw;
		}

		aRenderEnv.PatternFileWatcher.HasUpdated = false;

		aRenderEnv._ScalePatterns(aRenderEnv.PatternScale);
		aRenderEnv.SpriteBuffer.Clear();
		aRenderEnv.SpriteClips.Clear();

		return ref aRenderEnv;
	}

	public static ref tRenderEnv _SetScale(this ref tRenderEnv aRenderEnv, tInt32 aPatternScale)
	{
		if (aPatternScale < 1)
		{
			throw new System.ArgumentOutOfRangeException(nameof(aPatternScale));
		}
		
		aRenderEnv.PatternScale = aPatternScale;
		return ref aRenderEnv._LoadPatterns();
	}

	private static ref tRenderEnv _ScalePatterns(this ref tRenderEnv aRenderEnv, tInt32 aScale)
	{
		var Matrixes = aRenderEnv.Matrixes.Map(_ => aScale * _).Map(_ => _);
		var NormalPatterns = aRenderEnv.NormalPatterns.Map(_ => _);
		var DeepPatterns = aRenderEnv.DeepPatterns.Map(_ => _);

		var (MaxDir, MaxAngel) = Matrixes.GetSize();

		for (var Angel = 0; Angel < MaxAngel; Angel += 1)
		{
			for (var Dir = 0; Dir < MaxDir; Dir += 1)
			{
				var OldDeepPattern = aRenderEnv.DeepPatterns[Dir, Angel];
				var OldNormalPattern = aRenderEnv.NormalPatterns[Dir, Angel];
				var OldPatternSize = OldNormalPattern.GetSize();

				var M = aRenderEnv.Matrixes[Dir, Angel];
				var NewPatternSize = GetSpriteSize(V3(aScale), M);

				var NewDeepPattern = NewPatternSize.CreateArray<tInt16>()._Map(_ => tInt16.MaxValue);
				var NewNormalPattern = NewPatternSize.CreateArray<tAxis>();

				var OffsetUV = V3((NewPatternSize - OldPatternSize) >> 1, 0);

				// Stamp a virtual enlarged voxel into its 2D pattern only. Even
				// factors use half-voxel centers; no enlarged 3D source is allocated.
				for (var Z = 0; Z < aScale; Z += 1)
				{
					for (var Y = 0; Y < aScale; Y += 1)
					{
						for (var X = 0; X < aScale; X += 1)
						{
							var Offset = (V3(X, Y, Z) * 2 - V3(aScale - 1)) * M / 2 + OffsetUV;

							for (var V = 0; V < OldPatternSize.Y; V += 1)
							{
								for (var U = 0; U < OldPatternSize.X; U += 1)
								{
									if (!(V2(U, V) + Offset.XY()).IsInRange(V2(), NewPatternSize - V2(1)))
									{
										continue;
									}
									
									var OldDeep = OldDeepPattern[U, V];
									ref var pNewDeep = ref NewDeepPattern[U + Offset.X, V + Offset.Y];

									if (OldDeep + Offset.Z <= pNewDeep)
									{
										pNewDeep = (tInt16)(OldDeep + Offset.Z);
										NewNormalPattern[U + Offset.X, V + Offset.Y] = OldNormalPattern[U, V];
									}
								}
							}
						}
					}
				}

				NormalPatterns[Dir, Angel] = NewNormalPattern;
				DeepPatterns[Dir, Angel] = NewDeepPattern;
			}
		}

		aRenderEnv.Matrixes = Matrixes;
		aRenderEnv.NormalPatterns = NormalPatterns;
		aRenderEnv.DeepPatterns = DeepPatterns;

		return ref aRenderEnv;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static ref tRenderEnv _SetLightDirection(this ref tRenderEnv a, tV3 aLightDirection)
	{
		a.LightDirection = GetMainAxis(aLightDirection) switch
		{
			(tAxis.X, tInt32 Sign) => V3(Sign * 9, aLightDirection.Y, aLightDirection.Z),
			(tAxis.Y, tInt32 Sign) => V3(aLightDirection.X, Sign * 9, aLightDirection.Z),
			(tAxis.Z, tInt32 Sign) => V3(aLightDirection.X, aLightDirection.Y, Sign * 9),
			_ => aLightDirection,
		};

		return ref a;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static ref tCamera Update(
		this ref tCamera aCamera,
		tM3x3 M,
		tAxis[,] aNormalPattern,
		tInt16[,] aDeepPattern
	)
	{
		aCamera.M = M;

		(aCamera.InvM, aCamera.Det) = aCamera.M.Inverse();

		aCamera.NormalPattern = aNormalPattern;
		aCamera.DeepPattern = aDeepPattern;

		return ref aCamera;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static ref tRenderEnv _Update(this ref tRenderEnv a)
	{
		if (a.HotReload.HasNewDLL)
		{
			a.HotReload._LoadDLL();
		}

		if (a.PatternFileWatcher.HasUpdated)
		{
			a._LoadPatterns();
		}

		var (QuarterParts, AngleParts) = a.Matrixes.GetSize();

		var MaxDir = 4 * QuarterParts;
		var MaxAngle = AngleParts;

		while (a.Dir < 0)
		{
			a.Dir += MaxDir;
		}
		
		a.Dir %= MaxDir;

		a.Angle = a.Angle.Clamp(0, MaxAngle - 1);

		var M = a.Matrixes[a.Dir % QuarterParts, a.Angle];

		for (var MDir = a.Dir; MDir >= QuarterParts; MDir -= QuarterParts)
		{
			M *= cRotRight;
		}

		a.Camera.Update(
			M,
			a.NormalPatterns[a.Dir % QuarterParts, a.Angle],
			a.DeepPatterns[a.Dir % QuarterParts, a.Angle]
		);

		// Pattern depths are measured from the nearest corner of a base voxel.
		// Scaling replicates base patterns without changing this depth origin.
		a.Camera.DepthOffset = mV3.Sum(M.Z.Abs()) / (2 * a.PatternScale);

		return ref a;
	}

	public enum tDebugRenderMode
	{
		None,
		Normal,
		Deep,
		Pos,
		PosBits,
		Pattern,
		Lightmap,
	};

	[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tColor RGB(tNat8 aR, tNat8 aG, tNat8 aB) => RGBA(aR, aG, aB, false);

	[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tColor RGBA(tNat8 aR, tNat8 aG, tNat8 aB, tBool aIsTransparent) =>
	new tColor { Value = (tNat8)((aIsTransparent ? 0b_1000_0000 : 0) | ((aR * 5 + aG) * 5 + aB + 1)) };

	[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tShadow CreateShadow(tV2 aSize, tV2 aOffset, tShadowMode aMode = tShadowMode.Hard) =>
	new tShadow
	{
		Size = aSize,
		Offset = aOffset,
		Mode = aMode,
		Deep = aSize.CreateArray<tInt16>(),
	};

	[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tSprite CreateSprite(tV2 aSize, tBool aAllocate = true) =>
	new tSprite
	{
		Size = aSize,
		Color = (aAllocate ? aSize : V2()).CreateArray<tColor>(),
		Deep = (aAllocate ? aSize : V2()).CreateArray<tInt16>(),
		Normal = (aAllocate ? aSize : V2()).CreateArray<(tInt8 U, tInt8 V)>(),
		PosBits = (aAllocate ? aSize : V2()).CreateArray<tNat8>(),
		Rgb = (aAllocate ? aSize : V2()).CreateArray<tInt32>(),
	};

	[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tV2 GetSpriteSize(tV3 aBlockSize, tM3x3 aM)
	{
		return V2(mV3.Sum(aBlockSize * aM.X.Abs()), mV3.Sum(aBlockSize * aM.Y.Abs())) + V2(2);
	}

	// Same half-open bounds as sprite composition, including integer centering.
	public static tBool IsSpriteVisible(tV2 aCanvasSize, tV2 aSpriteSize, tV3 aScreenPosition)
	{
		var Min = ((aCanvasSize - aSpriteSize) >> 1) + aScreenPosition.XY();
		return Min.X < aCanvasSize.X && Min.Y < aCanvasSize.Y && Min.X + aSpriteSize.X > 0 && Min.Y + aSpriteSize.Y > 0;
	}

	public static tV2 ScreenToProjection(tCamera aCamera, tV2 aSize, tV2 aPixel) =>
	aCamera.SampleOffset(aPixel) - (aCamera.SampleOffset(aSize) >> 1);

	public static tV2 ProjectionToScreen(tCamera aCamera, tV2 aSize, tV2 aProjection) =>
	((aProjection + (aCamera.SampleOffset(aSize) >> 1)) * aCamera.Samples + V2(aCamera.Step / 2)) / aCamera.Step;

	public readonly record struct tSpritePlacement(tV2 Clip, tV2 Size, tV2 Origin, tV2 TargetMin, tV2 TargetMax)
	{
		public tBool Visible => this.TargetMin.X < this.TargetMax.X && this.TargetMin.Y < this.TargetMax.Y;
		public tV2 Sample(tV2 aTarget, tCamera aCamera) => aCamera.SampleOffset(aTarget) - this.Origin;
	}

	public static (tV2 Min, tV2 Max) SpriteTargetBounds(tV2 aCanvas, tV2 aOrigin, tV2 aSize, tCamera aCamera) =>
	(
		mV2.Max(V2(), (aOrigin * aCamera.Samples + V2(aCamera.Step - 1)) / aCamera.Step),
		mV2.Min(aCanvas, ((aOrigin + aSize) * aCamera.Samples + V2(aCamera.Step - 1)) / aCamera.Step)
	);

	// Crop on the native sprite's pixel grid. The destination chooses which source pixels to sample.
	public static tSpritePlacement SpritePlacement(tV2 aCanvas, tV2 aFull, tV3 aScreen, tCamera aCamera)
	{
		var Native = SpriteProjection(aCamera.SampleOffset(aCanvas), aFull, aScreen);
		if (!Native.Visible) { return default; }
		var Target = SpriteTargetBounds(aCanvas, Native.Offset, Native.Size, aCamera);
		return new(Native.Clip, Native.Size, Native.Offset, Target.Min, Target.Max);
	}

	// Clip in output pixels, then retain the exact integer sampling phase in
	// source pixels. Panning/rotation must not sample a different voxel at seams.
	public static (tBool Visible, tV2 Clip, tV2 Size, tV2 Offset) SpriteProjection(
		tV2 aCanvas,
		tV2 aFull,
		tV3 aScreen,
		tInt32 aStep = 1
	)
	{
		aStep = System.Math.Max(1, aStep);
		var FullOffset = ((aCanvas * aStep - aFull) >> 1) + aScreen.XY();
		var Offset = (FullOffset + V2(aStep - 1)) / aStep;
		var Phase = Offset * aStep - FullOffset;
		var Size = (aFull - Phase + V2(aStep - 1)) / aStep;
		
		if (
			Size.X <= 0
			|| Size.Y <= 0
			|| Offset.X >= aCanvas.X
			|| Offset.Y >= aCanvas.Y
			|| Offset.X + Size.X <= 0
			|| Offset.Y + Size.Y <= 0
		)
		{
			return (false, V2(), V2(), V2());
		}
		
		var Min = V2();
		var Max = Size;

		if (Size.X > aCanvas.X || Size.Y > aCanvas.Y)
		{
			Min = mV2.Max(V2(), -Offset) / 64 * 64;
			Max = mV2.Min(Size, (aCanvas - Offset + V2(63)) / 64 * 64);
		}

		return (true, Phase + Min * aStep, Max - Min, Offset + Min);
	}

	[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tV2 GetShadowSize(tV3 aBlockSize, tV3 aLightDirection)
	{
		var (MainAxis, _) = GetMainAxis(aLightDirection);

		var L = aLightDirection.Abs();

		return MainAxis switch
		{
			tAxis.X => aBlockSize.ZY() + L.ZY() * aBlockSize.X / L.X,
			tAxis.Y => aBlockSize.XZ() + L.XZ() * aBlockSize.Y / L.Y,
			tAxis.Z => aBlockSize.XY() + L.XY() * aBlockSize.Z / L.Z,
			_ => throw new System.ArgumentOutOfRangeException(nameof(aLightDirection)),
		} + V2(2);
	}

	public static tV3 ToShadow(tV3 aPosition, tV3 aLight)
	{
		var (Axis, Sign) = GetMainAxis(aLight);

		return Axis switch
		{
			tAxis.X => V3(
				(aPosition.ZY() * V2(1, -1) + aLight.ZY() * aPosition.X / aLight.X) * V2(-Sign, 1),
				-Sign * aPosition.X
			),
			tAxis.Y => V3(
				(aPosition.XZ() * V2(-1, 1) + aLight.XZ() * aPosition.Y / aLight.Y) * V2(-1, Sign),
				-Sign * aPosition.Y
			),
			_ => V3((aPosition.XY() + aLight.XY() * aPosition.Z / aLight.Z) * V2(-1, Sign), Sign * aPosition.Z),
		};
	}

	public static tInt32 ShadowDistance(tShadow aShadow, tV3 aLight, tV3 aPosition)
	{
		if (aShadow.Mode == tShadowMode.Off || aShadow.Size == V2() || aLight.Abs().Max() == 0)
		{
			return tInt16.MaxValue;
		}
		
		var UV = ToShadow(aPosition + aShadow.Origin, aLight) + V3((aShadow.Size >> 1) + aShadow.Offset, 0);
		
		if (!UV.XY().IsInRange(V2(), aShadow.Size - V2(1)))
		{
			return tInt16.MaxValue;
		}
		
		var Depth = aShadow.Deep[UV.X, UV.Y];
		return Depth == tInt16.MaxValue ? tInt16.MaxValue : Depth - UV.Z;
	}

	// Quantize the nearby anchor to whole light periods: its projection is an
	// integer translation of the world grid, while depths still fit in Int16.
	public static (tV2 Size, tV2 Offset, tV3 Origin) GetShadowLayout(tV3 aMin, tV3 aMax, tV3 aLight, tV3 aViewOrigin)
	{
		var Period = aLight.Abs().Max();
		
		if (Period == 0)
		{
			return (V2(), V2(), V3());
		}
		
		var Anchor = ((aMin + aMax) / 2 / Period) * Period;
		var MinUV = V2(tInt32.MaxValue);
		var MaxUV = V2(tInt32.MinValue);

		foreach (var X in new[] { aMin.X, aMax.X })
		{
			foreach (var Y in new[] { aMin.Y, aMax.Y })
			{
				foreach (var Z in new[] { aMin.Z, aMax.Z })
				{
					var UV = ToShadow(V3(X, Y, Z) - Anchor, aLight).XY();
					MinUV = mV2.Min(MinUV, UV);
					MaxUV = mV2.Max(MaxUV, UV);
				}
			}
		}

		var Size = mV2.Min(V2(4096), MaxUV - MinUV + V2(5));
		return (Size, -MinUV + V2(2) - Size / 2, aViewOrigin - Anchor);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tShadow _Clear(this tShadow aGrid)
	{
		var MaxX = aGrid.Size.X;
		var MaxY = aGrid.Size.Y;

		for (var X = 0; X < MaxX; X += 1)
		{
			for (var Y = 0; Y < MaxY; Y += 1)
			{
				aGrid.Deep[X, Y] = tInt16.MaxValue;
			}
		}

		return aGrid;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tSprite _Clear(this tSprite aGrid)
	{
		aGrid.Transparent?.Sprite._Clear();
		var MaxX = aGrid.Size.X;
		var MaxY = aGrid.Size.Y;

		for (var X = 0; X < MaxX; X += 1)
		{
			for (var Y = 0; Y < MaxY; Y += 1)
			{
				aGrid.Color[X, Y] = default;
				
				if (aGrid.Rgb != null && aGrid.Rgb.Length != 0)
				{
					aGrid.Rgb[X, Y] = 0;
				}
				
				aGrid.Deep[X, Y] = tInt16.MaxValue;
			}
		}

		return aGrid;
	}

	[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static (tAxis Axis, tInt32 Sign) GetMainAxis(tV3 aDirection)
	{
		if (mMath.Abs(aDirection.Z) >= mMath.Abs(aDirection.X) && mMath.Abs(aDirection.Z) >= mMath.Abs(aDirection.Y))
		{
			return (tAxis.Z, mMath.Sign(aDirection.Z));
		}
		else if (mMath.Abs(aDirection.Y) >= mMath.Abs(aDirection.X))
		{
			return (tAxis.Y, mMath.Sign(aDirection.Y));
		}
		else
		{
			return (tAxis.X, mMath.Sign(aDirection.X));
		}
	}

	[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tV3 ToRGB(tColor aColor)
	{
		aColor.Value &= 127;
		
		if (aColor.Value == cCustomColor1)
		{
			aColor.Value = 125;
		}
		
		if (aColor.Value == cCustomColor2)
		{
			aColor.Value = 1;
		}

		if (aColor.IsEmpty())
		{
			return default;
		}

		aColor.Value -= 1;

		return V3((aColor.Value / 5 / 5) % 5, (aColor.Value / 5) % 5, aColor.Value % 5) * 63;
	}

	[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tV3 GetNormal3D((tInt8 U, tInt8 V) a) =>
	V3(a.U, -a.V, -FastSqrt(mMath.Abs(127 * 127 - a.U * a.U - a.V * a.V)));

	[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tV3 GetNormal3D((tInt8 U, tInt8 V) a, tCamera aCamera)
	{
		var Normal = GetNormal3D(a);
		
		// XY encodes the normal; its Z hemisphere follows the viewing ray.
		if ((tInt64)aCamera.InvM.Z.Z * aCamera.Det < 0)
		{
			Normal *= V3(1, 1, -1);
		}
		
		return Normal;
	}

	[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static (tV3 Origin, tV3 Dir) GetRayFromScreen(this tCamera aCamera, tV2 aMousePos) =>
	(Origin: V3(aMousePos, 0) * aCamera.InvM / aCamera.Det, Dir: V3(0, 0, 1) * aCamera.InvM);

	[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tBool TryGet3DOnZ(this tCamera aCamera, tV2 aMousePos, tInt32 aZ, out tV3 a3D)
	{
		var (Origin, Dir) = aCamera.GetRayFromScreen(aMousePos);

		if (Dir.Z == 0)
		{
			a3D = default;
			return false;
		}
		else
		{
			a3D = Origin + Dir * (aZ - Origin.Z) / Dir.Z;
			return true;
		}
	}

	[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tBool TryGet3DOnX(this tCamera aCamera, tV2 aMousePos, tInt32 aX, out tV3 a3D)
	{
		var (Origin, Dir) = aCamera.GetRayFromScreen(aMousePos);

		if (Dir.X == 0)
		{
			a3D = default;
			return false;
		}
		else
		{
			a3D = Origin + Dir * (aX - Origin.X) / Dir.X;
			return true;
		}
	}

	[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tBool TryGet3DOnY(this tCamera aCamera, tV2 aMousePos, tInt32 aY, out tV3 a3D)
	{
		var (Origin, Dir) = aCamera.GetRayFromScreen(aMousePos);

		if (Dir.Y == 0)
		{
			a3D = default;
			return false;
		}
		else
		{
			a3D = Origin + Dir * (aY - Origin.Y) / Dir.Y;
			return true;
		}
	}

	[Pure]
	public static tBool TryGet3DPos(
		this tCamera aCamera,
		tAxis aAxis,
		tV2 aMousePos,
		tV3 aStartPos3D,
		out tV3 aEndPos3D
	)
	{
		var Mouse2D = aMousePos;
		var Start3D = aStartPos3D;
		aEndPos3D = Start3D;

		switch (aAxis)
		{
			case tAxis.X:
			{
				if (aCamera.TryGet3DOnX(Mouse2D, Start3D.X, out var Hit))
				{
					aEndPos3D = Hit;
					return true;
				}

				break;
			}
			case tAxis.Y:
			{
				if (aCamera.TryGet3DOnY(Mouse2D, Start3D.Y, out var Hit))
				{
					aEndPos3D = Hit;
					return true;
				}

				break;
			}
			case tAxis.Z:
			{
				if (aCamera.TryGet3DOnZ(Mouse2D, Start3D.Z, out var Hit))
				{
					aEndPos3D = Hit;
					return true;
				}

				break;
			}
		}

		return false;
	}
}