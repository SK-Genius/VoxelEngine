using System.Collections.Generic;
using System.Linq;
using static mM3x3;
using static mMath;
using static mStd;
using static mV2;
using static mV3;
using static mVoxelRenderer;

public static partial class mVoxelRenderer_HotReload
{
	private static tV2 BlockSpriteSize(tBlock aBlock, tCamera aCamera)
	{
		var Size = aBlock.GetSize();
		// Even source cubes are anchored at floor(size / 2). Reserve the full
		// negative half-voxel as well, matching the GPU's odd padded bounds.
		Size += V3(1 - Size.X % 2, 1 - Size.Y % 2, 1 - Size.Z % 2);
		if (aBlock.Smoothing && SmoothingExpands(aBlock.SmoothMode)) { Size += V3(2); }
		return GetSpriteSize(Size, (aBlock.View?.Local ?? aCamera).M);
	}
	
	private static tSprite BuildSprite(tCamera aCamera, tBlock aBlock, tV2 aFullSize, tV2 aClip, tV2 aSize)
	{
		
		if (aBlock.View is { } View)
		{
			aBlock.View = null;
			var Sprite = BuildSprite(View.Local, aBlock, aFullSize, aClip, aSize);
			View.Resolve(Sprite, aFullSize, aClip);
			return Sprite;
		}
		
		if (!aBlock.Smoothing)
		{
			return CreateSprite(aSize)._Clear()._DrawBlock(aBlock, V3(), aCamera, aFullSize, aClip);
		}
		
		var SourceSize = aBlock.GetSize();
		var Scale = SmoothingScale(aBlock.SmoothMode);
		var Scaled = aBlock.Colors.ScaleSmooth(aBlock.SmoothMode);

		var Temporary = new tBlock
		{
			Colors = Scaled,
			Materials = aBlock.Materials,
			CustomColors = aBlock.CustomColors,
		};
		
		var Offset = V3(SourceSize.X % 2 - 1, SourceSize.Y % 2 - 1, SourceSize.Z % 2 - 1);
		// One reduced-pixel border supplies the normal blur across sprite clips.
		var Size = aSize + V2(2);
		var Clip = aClip - V2(aCamera.Step);
		var High = CreateSprite(Size * Scale)._Clear()._DrawBlock(Temporary, Offset, aCamera, aFullSize * Scale, Clip * Scale);
		var Reduced = mSpriteSmoothing.Reduce(High, aCamera, Size, aFullSize, Clip, SourceSize, aBlock.Colors, Scale);
		return mSpriteSmoothing.Crop(Reduced, V2(1), aSize);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static tSprite GetOrCreateSprite(
		this Dictionary<(tM3x3, tBlock), tSprite> aSpriteBuffer,
		tCamera aCamera,
		tBlock aBlock
	)
	{
		if (!aSpriteBuffer.TryGetValue((aCamera.M, aBlock), out var Sprite))
		{
			var SpriteSize = BlockSpriteSize(aBlock, aCamera);

			Sprite = BuildSprite(aCamera, aBlock, SpriteSize, V2(), SpriteSize);

			aSpriteBuffer[(aCamera.M, aBlock)] = Sprite;
		}

		return Sprite;
	}

	private static tSprite GetFrameSprite(tRenderEnv aEnv, tBlock aBlock, tV2 aFullSize, tV2 aClip, tV2 aSize)
	{
		var Camera = aEnv.Camera;
		Camera.PixelStep = 1;
		Camera.PixelSamples = 1;
		
		if (aClip == V2() && aSize == aFullSize)
		{
			return GetOrCreateSprite(aEnv.SpriteBuffer, Camera, aBlock);
		}
		
		var Key = (aEnv.Camera.M, aBlock, aClip, aSize);

		if (!aEnv.SpriteClips.TryGetValue(Key, out var Sprite))
		{
			Sprite = BuildSprite(Camera, aBlock, aFullSize, aClip, aSize);
			aEnv.SpriteClips.Add(Key, Sprite);
		}

		return Sprite;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static tShadow GetOrCreateShadow(
		this Dictionary<(tV3 LightDirection, tInt32 LayerOffset, tBlock Block), tShadow> aShadowBuffer,
		tV3 aLightDirection,
		tBlock aBlock,
		tV3 aWorldOffset
	)
	{
		var LayerOffset = ShadowLayer(aWorldOffset, aLightDirection);

		if (!aShadowBuffer.TryGetValue((aLightDirection, LayerOffset, aBlock), out var Shadow))
		{
			Shadow = BuildShadow(aLightDirection, aBlock, aWorldOffset);

			aShadowBuffer[(aLightDirection, LayerOffset, aBlock)] = Shadow;
		}

		return Shadow;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static tV3 To3D(this tCamera aCamera, tSprite aSprite, tV2 aV2)
	{
		if (!aV2.IsInRange(V2(), aSprite.Size))
		{
			return V3();
		}

		var Pos =
		V3(ScreenToProjection(aCamera, aSprite.Size, aV2), aSprite.Deep[aV2.X, aV2.Y] - aCamera.DepthOffset)
		* aCamera.InvM
		/ aCamera.Det;

		var PosBits = aSprite.PosBits[aV2.X, aV2.Y];

		return V3(
			CorrectAxis(Pos.X, (PosBits >> 4) & 0b11),
			CorrectAxis(Pos.Y, (PosBits >> 2) & 0b11),
			CorrectAxis(Pos.Z, (PosBits >> 0) & 0b11)
		);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static tInt32 CorrectAxis(tInt32 aAxis, tInt32 aBits)
	{
		if ((aAxis & 0b11) == aBits)
		{
			return aAxis;
		}

		var Axis1 = aAxis + 1;

		if ((Axis1 & 0b11) == aBits)
		{
			return Axis1;
		}
		else
		{
			// Floor division can leave the estimate two voxels below its encoded position.
			return ((aAxis - 1) & 0b11) == aBits ? aAxis - 1 : aAxis + 2;
		}
	}

	private static tShadow _DrawBlock(
		this tShadow aShadow,
		tBlock aBlock,
		tV3 aOffset,
		tV3 aWorldOffset,
		tV3 aLightDirection
	)
	{
		var UVOffset = GetShadowUV(aWorldOffset, aLightDirection) - V3(aShadow.Size >> 1, 0);

		var BlockSize = aBlock.Colors.GetSize();
		var BlockSizeHalf = BlockSize >> 1;

		var Base = aWorldOffset + aOffset - BlockSizeHalf;

		for (var Z = 0; Z < BlockSize.Z; Z += 1)
		{
			var Z_ = Base.Z + Z;

			for (var Y = 0; Y < BlockSize.Y; Y += 1)
			{
				var Y_ = Base.Y + Y;

				for (var X = 0; X < BlockSize.X; X += 1)
				{
					var X_ = Base.X + X;

					var Color = aBlock.Colors[X, Y, Z];

					if (Color == default || Color.IsTransparent())
					{
						continue;
					}

					var UV = GetShadowUV(aWorldOffset + (aBlock.View?.ToWorld(V3(X_, Y_, Z_) - aWorldOffset) ?? V3(X_, Y_, Z_) - aWorldOffset), aLightDirection) - UVOffset;

					ref var pDeep = ref aShadow.Deep[UV.X, UV.Y];
					pDeep = Min(pDeep, (tInt16)UV.Z);
				}
			}
		}

		return aShadow;
	}

	private static readonly tV3[] cMapAxisToNormal = new tV3[]
	{
		V3(0, 0, 0),
		V3(127, 0, 0),
		V3(0, 127, 0),
		V3(90, 90, 0),
		V3(0, 0, 127),
		V3(90, 0, 90),
		V3(0, 90, 90),
		V3(73, 73, 73),
	};

	private static tSprite _DrawBlock(
		this tSprite aGrid,
		tBlock aBlock,
		tV3 aOffset,
		tCamera aCamera,
		tV2 aFullSize = default,
		tV2 aClip = default
	)
	{
		var BlockSize = aBlock.Colors.GetSize();
		var BlockSizeHalf = BlockSize >> 1;

		var NormalPattern = aCamera.NormalPattern;
		aGrid.IsTransparent = (aBlock.Materials & 3) == 2;

		if ((aBlock.Materials & 3) == 3 && aGrid.Transparent == null)
		{
			var Layer = CreateSprite(aGrid.Size)._Clear();
			Layer.IsTransparent = true;
			aGrid.Transparent = new(Layer);
		}

		var DeepPattern = aCamera.DeepPattern;

		var Max = NormalPattern.GetSize();
		var Origin = (((aFullSize == V2() ? aGrid.Size : aFullSize) - Max) >> 1) - aClip;

		var Rot = M3x3(tV3.cY, -tV3.cX, tV3.cZ);

		var MapAxisToNormal = (aCamera.M.X.X, aCamera.M.X.Y) switch
		{
			(<= 0, > 0) => cMapAxisToNormal.Select(_ => _ * Rot).ToArray(),
			(< 0, <= 0) => cMapAxisToNormal.Select(_ => _ * Rot * Rot).ToArray(),
			(>= 0, < 0) => cMapAxisToNormal.Select(_ => _ * Rot * Rot * Rot).ToArray(),
			(> 0, >= 0) => cMapAxisToNormal,
			_ => throw new System.InvalidOperationException("The camera projection has no horizontal axis."),
		};

		for (var Z = 0; Z < BlockSize.Z; Z += 1)
		{
			for (var Y = 0; Y < BlockSize.Y; Y += 1)
			{
				for (var X = 0; X < BlockSize.X; X += 1)
				{
					var Color = aBlock.Colors[X, Y, Z];

					if (Color.IsEmpty())
					{
						continue;
					}

					var Target = Color.IsTransparent() && !aGrid.IsTransparent ? aGrid.Transparent!.Sprite : aGrid;

					var P = V3(X, Y, Z) - BlockSizeHalf;

					var DesUVBase = (P + aOffset) * aCamera.M + V3(Origin, 0);

					var Step = aCamera.Step;
					var MinUV = mV2.Max(V2(), (DesUVBase.XY() + V2(Step - 1)) / Step);
					var MaxUV = mV2.Min(aGrid.Size, (DesUVBase.XY() + Max + V2(Step - 1)) / Step);

					for (var DY = MinUV.Y; DY < MaxUV.Y; DY += 1)
					{
						for (var DX = MinUV.X; DX < MaxUV.X; DX += 1)
						{
							var U = DX * Step - DesUVBase.X;
							var V = DY * Step - DesUVBase.Y;
							var Des = V3(DX, DY, DesUVBase.Z);

							var Axis = NormalPattern[U, V];

							if (Axis != tAxis._ && Des.X >= 0 && Des.Y >= 0)
							{
								var Deep = Des.Z + DeepPattern[U, V];
								ref var pDeep = ref Target.Deep[Des.X, Des.Y];

								if (Deep <= pDeep)
								{
									pDeep = (tInt16)Deep;

									Target.Color[Des.X, Des.Y] = Color;

									var Normal = MapAxisToNormal[(tInt32)Axis];
									Target.Normal[Des.X, Des.Y] = ((tInt8)Normal.X, (tInt8)Normal.Y);

									Target.PosBits[Des.X, Des.Y] = (tNat8)(
										((P.X & 0b11) << 4) | ((P.Y & 0b11) << 2) | ((P.Z & 0b11) << 0)
									);
								}
							}
						}
					}
				}
			}
		}

		return aGrid;
	}

	private static tSprite _DrawSprite(
		this tSprite aDes,
		tSprite aSrc,
		tSpritePlacement aPlacement,
		tCamera aCamera,
		tInt32 aDepth,
		tNat8[] aBitsMap,
		tCustomColors aColors,
		tBool aTransparent
	)
	{
		for (var DesY = aPlacement.TargetMin.Y; DesY < aPlacement.TargetMax.Y; DesY += 1)
		{
			var SrcY = DesY * aCamera.Step / aCamera.Samples - aPlacement.Origin.Y;
			
			for (var DesX = aPlacement.TargetMin.X; DesX < aPlacement.TargetMax.X; DesX += 1)
			{
				var SrcX = DesX * aCamera.Step / aCamera.Samples - aPlacement.Origin.X;
				var Color = aSrc.Color[SrcX, SrcY];
				
				if (Color.IsEmpty() || aTransparent && ((DesX + DesY) & 1) != 0)
				{
					continue;
				}
				
				var SrcDeep = aSrc.Deep[SrcX, SrcY] + aDepth;
				ref var pDesDeep = ref aDes.Deep[DesX, DesY];

				if (
					SrcDeep <= pDesDeep
					&& (SrcDeep != pDesDeep || aTransparent || !aDes.Color[DesX, DesY].IsTransparent())
				)
				{
					pDesDeep = (tInt16)SrcDeep;
					
					aDes.Color[DesX, DesY] =
					aSrc.ColorMix != null
					? mSpriteSmoothing.NearestColor(
						mSpriteSmoothing.PixelRgb(aSrc, SrcX, SrcY, aColors),
						Color.IsTransparent()
					)
					: ResolveColor(Color, aColors);
					
					aDes.Rgb[DesX, DesY] =
					aSrc.ColorMix != null
					? mSpriteSmoothing.Encode(mSpriteSmoothing.PixelRgb(aSrc, SrcX, SrcY, aColors))
					: aSrc.Rgb[SrcX, SrcY];
					
					aDes.Normal[DesX, DesY] = aSrc.Normal[SrcX, SrcY];
					aDes.PosBits[DesX, DesY] = aBitsMap[aSrc.PosBits[SrcX, SrcY]];
				}
			}
		}

		return aDes;
	}

	private static tShadow _DrawShadow(this tShadow aDes, tShadow aSrc, tV3 aOffset2D)
	{
		var SrcMin = V2();

		var DesMin = aOffset2D.XY() + (aDes.Size >> 1) + aDes.Offset - (aSrc.Size >> 1);
		var DesMax = DesMin + aSrc.Size;

		if (DesMin.X > aDes.Size.X || DesMin.Y > aDes.Size.Y || DesMax.X < 0 || DesMax.Y < 0)
		{
			return aDes;
		}

		var SrcSize = aSrc.Size;

		if (DesMin.X < 0)
		{
			var Delta = -DesMin.X;
			DesMin.X = 0;
			SrcMin.X += Delta;
			SrcSize.X -= Delta;
		}

		if (DesMin.Y < 0)
		{
			var Delta = -DesMin.Y;
			DesMin.Y = 0;
			SrcMin.Y += Delta;
			SrcSize.Y -= Delta;
		}

		if (DesMax.X > aDes.Size.X)
		{
			var Delta = DesMax.X - aDes.Size.X;
			SrcSize.X -= Delta;
			DesMax.X = aDes.Size.X;
		}

		if (DesMax.Y > aDes.Size.Y)
		{
			var Delta = DesMax.Y - aDes.Size.Y;
			SrcSize.Y -= Delta;
			DesMax.Y = aDes.Size.Y;
		}

		for (var YOffset = 0; YOffset < SrcSize.Y; YOffset += 1)
		{
			for (var XOffset = 0; XOffset < SrcSize.X; XOffset += 1)
			{
				var SrcDeep = aSrc.Deep[SrcMin.X + XOffset, SrcMin.Y + YOffset];

				if (SrcDeep != tInt16.MaxValue)
				{
					ref var pDesDeep = ref aDes.Deep[DesMin.X + XOffset, DesMin.Y + YOffset];

					pDesDeep = Min(pDesDeep, (tInt16)(SrcDeep + aOffset2D.Z));
				}
			}
		}

		return aDes;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static tInt16 GetShadowDistance(this tShadow aShadow, tV3 aLightDirection, tV3 aWorldPos)
	{
		if (aShadow.Mode == tShadowMode.Off)
		{
			return tInt16.MaxValue;
		}
		
		var UV = GetShadowUV(aWorldPos + aShadow.Origin, aLightDirection) + V3((aShadow.Size >> 1) + aShadow.Offset, 0);

		if (UV.XY().IsInRange(V2(), aShadow.Size - V2(1)))
		{
			var D = aShadow.Deep[UV.X, UV.Y];

			return D == tInt16.MaxValue ? tInt16.MaxValue : (tInt16)(D - UV.Z);
		}
		else
		{
			return tInt16.MaxValue;
		}
	}

	public struct tShaderInput
	{
		public tInt32 U;
		public tInt32 V;
		public tV3 WorldPos;
		public tV3 Normal;
		public tInt32 H;
		public tSprite Sprite;
	}

	private static (tDebugRenderMode, tFunc<tShaderInput, tNat32>)[] cStdShader = new (
		tDebugRenderMode,
		tFunc<tShaderInput, tNat32>
	)[]
	{
		(
			tDebugRenderMode.None,
			(tShaderInput a) =>
			{
				var C = mSpriteSmoothing.PixelRgb(a.Sprite, a.U, a.V) * a.H >> 8;

				return (tNat32)(
					(0xFF << 24)
					| (((C.X).Clamp(0, 255) & 0xFF) << 16)
					| (((C.Y).Clamp(0, 255) & 0xFF) << 8)
					| (((C.Z).Clamp(0, 255) & 0xFF) << 0)
				);
			}
		),
		(
			tDebugRenderMode.Pattern,
			(tShaderInput a) =>
			{
				var d = ((a.Sprite.Deep[a.U, a.V] & 0b0000_0111) << 5) | 0b0001_1111;

				var c = a.Sprite.Normal[a.U, a.V] switch
				{
					(0, 0) => d << 16,
					(_, 0) => d << 8,
					_ => d,
				};

				return (tNat32)(unchecked((tInt32)0xFF000000) | c);
			}
		),
		(
			tDebugRenderMode.Deep,
			(tShaderInput a) =>
			{
				return (tNat32)(unchecked((tInt32)0xFF000000) | (a.Sprite.Deep[a.U, a.V] << 4));
			}
		),
		(
			tDebugRenderMode.Normal,
			(tShaderInput a) =>
			{
				var Normal = a.Normal;

				return (tNat32)(
					unchecked((tInt32)0xFF000000)
					| (((128 + Normal.X) & 0xFF) << 16)
					| (((128 + Normal.Y) & 0xFF) << 8)
					| (((128 + Normal.Z) & 0xFF) << 0)
				);
			}
		),
		(
			tDebugRenderMode.PosBits,
			(tShaderInput a) =>
			{
				var PosBits = a.Sprite.PosBits[a.U, a.V];

				return (tNat32)(
					unchecked((tInt32)0xFF000000)
					| ((PosBits & 0b110000) << 17)
					| ((PosBits & 0b001100) << 11)
					| ((PosBits & 0b000011) << 5)
				);
			}
		),
		(
			tDebugRenderMode.Pos,
			(tShaderInput a) =>
			{
				var Pos = a.WorldPos;

				return (tNat32)(
					unchecked((tInt32)0xFF000000)
					| ((Pos.X & 0b0111) << 20)
					| ((Pos.Y & 0b0111) << 12)
					| ((Pos.Z & 0b0111) << 4)
				);
			}
		),
	};

	private static unsafe ref tRenderEnv _RenderToBuffer(
		this ref tRenderEnv aEnv,
		tSprite aSprite,
		tShadow aShadow,
		System.IntPtr aBuffer,
		tV2 aBufferSize,
		tDebugRenderMode aDebugRenderMode
	)
	{
		var Camera = aEnv.Camera;
		var Light = aEnv.LightDirection;
		var Max = Min(aSprite.Color.GetSize(), aBufferSize);
		var DepthOutlineThreshold = aEnv.DepthOutlineThreshold;
		var DepthOutlineRadius = aEnv.DepthOutlineRadius256;
		var DepthOutlineCursor = aEnv.DepthOutlineCursor;

		var PointLighting = aDebugRenderMode is tDebugRenderMode.None or tDebugRenderMode.Lightmap
		? aEnv.PointLighting
		: null;
		
		PointLighting?.PrepareMap(aSprite.Size);

		var Shader = cStdShader
		.First(
			_ =>
			_.Item1 == (aDebugRenderMode == tDebugRenderMode.Lightmap ? tDebugRenderMode.None : aDebugRenderMode)
		)
		.Item2;

		void Shade(tInt32 _, tV2 aMin, tV2 aMax)
		{
			var Soft =
			aShadow.Mode == tShadowMode.Soft
			&& aDebugRenderMode is tDebugRenderMode.None or tDebugRenderMode.Lightmap;
			
			var Coverage = Soft ? new Dictionary<(tInt32 X, tInt32 Y, tInt32 Z, tInt32 Normal), tInt32>() : null;

			var ShaderInput = new tShaderInput { Sprite = aSprite };

			for (var V = aMin.Y; V < aMax.Y; V += 1)
			{
				ShaderInput.V = V;
				var XPtr = (tNat32*)aBuffer + V * aBufferSize.X + aMin.X;

				for (var U = aMin.X; U < aMax.X; U += 1)
				{
					ShaderInput.U = U;
					var ColorIndex = aSprite.Color[U, V];

					if (ColorIndex == default)
					{
						XPtr += 1;
						continue;
					}

					var Normal = GetNormal3D(aSprite.Normal[U, V], Camera);
					ShaderInput.Normal = Normal;

					var WorldPos = To3D(Camera, aSprite, V2(U, V));
					ShaderInput.WorldPos = WorldPos;

					var ShadowDistance = Soft
					? tInt16.MaxValue
					: aShadow.GetShadowDistance(Light, WorldPos + Normal.Sign());

					var H = 0;

					if (ShadowDistance < 0)
					{
						H = 50;
					}
					else
					{
						var S = (Normal * Light * V3(1, 1, -1)).Sum();

						if (S <= 0)
						{
							H = 50;
						}
						else
						{
							H = 50 + (tInt32)(S / 9);
						}
					}

					if (Soft && H > 50)
					{
						var Encoded = aSprite.Normal[U, V];
						var Key = (WorldPos.X, WorldPos.Y, WorldPos.Z, (tNat8)Encoded.U | ((tNat8)Encoded.V << 8));

						if (!Coverage!.TryGetValue(Key, out var Count))
						{
							Count = SurfaceShadowOcclusion(aShadow, Light, WorldPos + Normal.Sign(), Normal);
							Coverage.Add(Key, Count);
						}

						H = 50 + (H - 50) * (9 - Count) / 9;
					}

					ShaderInput.H = H;

					*XPtr = Shader(ShaderInput);
					
					if (aDebugRenderMode == tDebugRenderMode.Lightmap)
					{
						*XPtr = mPointLighting.Color(V3(255), new System.Numerics.Vector3(H / 256f));
					}

					if (PointLighting != null)
					{
						var Position = WorldPos + PointLighting.Center;
						
						var Illumination =
						new System.Numerics.Vector3(H / 256f)
						+ PointLighting.Irradiance(Camera, aSprite, Position, Normal);
						
						PointLighting.Map[V * aSprite.Size.X + U] = Illumination;

						*XPtr =
						aDebugRenderMode == tDebugRenderMode.Lightmap || PointLighting.ShowMap
						? mPointLighting.Color(V3(255), Illumination)
						: PointLighting.Emitter(Position, out var Emission)
						? mPointLighting.Color(Emission, System.Numerics.Vector3.One)
						: mPointLighting.Color(mSpriteSmoothing.PixelRgb(aSprite, U, V), Illumination);
					}

					if (
						DepthOutlineThreshold > 0 && aDebugRenderMode == tDebugRenderMode.None && PointLighting?.ShowMap != true
					)
					{
						var OutlineCoverage = mDepthOutlines.Coverage256(aSprite, U, V, DepthOutlineThreshold, DepthOutlineRadius, DepthOutlineCursor);
						*XPtr = mDepthOutlines.Darken(*XPtr, OutlineCoverage);
					}
					
					XPtr += 1;
				}
			}
		}

		if (aEnv.ParallelSoftware)
		{
			ForTiles(Max, Shade);
		}
		else
		{
			Shade(0, V2(), Max);
		}

		if (aDebugRenderMode == tDebugRenderMode.Deep)
		{
			var YPtr = (tNat32*)aBuffer;

			for (var Y = 0; Y < Min(aShadow.Size.Y, aBufferSize.Y); Y += 1)
			{
				var XPtr = YPtr;

				for (var X = 0; X < Min(aShadow.Size.X, aBufferSize.X); X += 1)
				{
					var SampleDepth = aShadow.Deep[X, Y];
					
					if (SampleDepth == tInt16.MaxValue)
					{
						*XPtr = 0xFF_FF_00_FF;
					}
					else
					{
						var Deep = (SampleDepth << 4) & 0xFF;

						*XPtr = (tNat32)(unchecked((tInt32)0xFF000000) | (Deep << 16) | (Deep << 8) | (Deep << 0));
					}

					XPtr += 1;
				}

				YPtr += aBufferSize.X;
			}
		}

		return ref aEnv;
	}

	private static unsafe ref tRenderEnv _DrawTo(
		this ref tRenderEnv aRenderEnv,
		tSprite aCanvas,
		tShadow aShadow,
		tBlock aBlock,
		tV3 aWorldOffset
	)
	{
		var Screen = aWorldOffset * aRenderEnv.Camera.M;
		var FullSize = BlockSpriteSize(aBlock, aRenderEnv.Camera);
		var Camera = aRenderEnv.Camera;
		var Projection = SpritePlacement(aCanvas.Size, FullSize, Screen, Camera);

		if (Projection.Visible)
		{
			var BitsMap = new tNat8[64];

			for (var Z = 0; Z < 4; Z += 1)
			{
				for (var Y = 0; Y < 4; Y += 1)
				{
					for (var X = 0; X < 4; X += 1)
					{
						BitsMap[((X & 0b11) << 4) | ((Y & 0b11) << 2) | ((Z & 0b11) << 0)] = (tNat8)(
							(((X + aWorldOffset.X) & 0b11) << 4)
							| (((Y + aWorldOffset.Y) & 0b11) << 2)
							| (((Z + aWorldOffset.Z) & 0b11) << 0)
						);
					}
				}
			}

			var BlockSprite = GetFrameSprite(aRenderEnv, aBlock, FullSize, Projection.Clip, Projection.Size);
			var Opaque = SpriteLayer(BlockSprite, false);
			var Transparent = SpriteLayer(BlockSprite, true);
			
			if (Opaque.Size != V2())
			{
				aCanvas._DrawSprite(Opaque, Projection, Camera, Screen.Z, BitsMap, aBlock.CustomColors, false);
			}
			
			if (Transparent.Size != V2())
			{
				aCanvas._DrawSprite(Transparent, Projection, Camera, Screen.Z, BitsMap, aBlock.CustomColors, true);
			}
		}

		if ((aBlock.Materials & 1) != 0 && aShadow.Mode != tShadowMode.Off && aShadow.Size != V2())
		{
			var ShadowWorld = aWorldOffset + aShadow.Origin;

			var BlockShadow = aRenderEnv.ShadowBuffer.GetOrCreateShadow(aRenderEnv.LightDirection, aBlock, ShadowWorld);

			aShadow._DrawShadow(BlockShadow, GetShadowUV(ShadowWorld, aRenderEnv.LightDirection));
		}

		return ref aRenderEnv;
	}

	[Pure, MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static tV3 GetShadowUV(tV3 aWorldOffset, tV3 aLightDirection)
	{
		var (MainAxis, AxisSign) = GetMainAxis(aLightDirection);

		var X_ = aWorldOffset.X;
		var Y_ = aWorldOffset.Y;
		var Z_ = aWorldOffset.Z;

		var Deep = default(tInt32);
		var UV = default(tV2);

		switch (MainAxis)
		{
			case tAxis.X:
			{
				UV = V2(Z_, -Y_) + aLightDirection.ZY() * X_ / aLightDirection.X;
				UV *= V2(-AxisSign, 1);
				Deep = -X_;
				break;
			}
			case tAxis.Y:
			{
				UV = V2(-X_, Z_) + aLightDirection.XZ() * Y_ / aLightDirection.Y;
				UV *= V2(-1, AxisSign);
				Deep = -Y_;
				break;
			}
			case tAxis.Z:
			{
				UV = V2(X_, Y_) + aLightDirection.XY() * Z_ / aLightDirection.Z;
				UV *= V2(-1, AxisSign);
				Deep = Z_;
				break;
			}
		}

		return V3(UV, AxisSign * Deep);
	}

	public static tRendererDLL Create() =>
	new tRendererDLL
	{
		To3D = To3D,
		_RenderToBuffer = _RenderToBuffer,
		_DrawTo = _DrawTo,
		_DrawScene = _DrawScene,
		_PrepareSprites = _PrepareSprites,
		BuildSprite = BuildSprite,
	};
}