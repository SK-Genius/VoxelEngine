using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using static mV2;
using static mV3;
using static mVoxelRenderer;

public static partial class mVoxelRenderer_HotReload
{
	private const tInt32 cTileSize = 64;

	private readonly record struct tPrepared(
		tSprite Sprite,
		tShadow Shadow,
		tV3 Screen,
		tV3 World,
		tV3 ShadowScreen,
		tSpritePlacement Placement,
		tCustomColors Colors
	);

	private static void ForTiles(tV2 aSize, Action<tInt32, tV2, tV2> aDraw)
	{
		var Columns = (aSize.X + cTileSize - 1) / cTileSize;
		var Count = Columns * ((aSize.Y + cTileSize - 1) / cTileSize);

		void Draw(tInt32 aIndex)
		{
			var Min = V2(aIndex % Columns, aIndex / Columns) * cTileSize;
			aDraw(aIndex, Min, mV2.Min(Min + V2(cTileSize), aSize));
		}

		if (Count < 4)
		{
			for (var I = 0; I < Count; I += 1)
			{
				Draw(I);
			}
		}
		else
		{
			Parallel.For(0, Count, Draw);
		}
	}

	private static tInt32 ShadowLayer(tV3 aWorld, tV3 aLight) =>
	GetMainAxis(aLight).Axis switch
	{
		tAxis.X => aLight.X == 0 ? 0 : aWorld.X % aLight.X,
		tAxis.Y => aLight.Y == 0 ? 0 : aWorld.Y % aLight.Y,
		_ => aLight.Z == 0 ? 0 : aWorld.Z % aLight.Z,
	};

	private static tShadow BuildShadow(tV3 aLight, tBlock aBlock, tV3 aWorld) =>
	CreateShadow(
		aBlock.View?.ShadowSize(aBlock.GetSize(), aLight) ?? GetShadowSize(
			aBlock.GetSize()
			+ V3(1 - aBlock.GetSize().X % 2, 1 - aBlock.GetSize().Y % 2, 1 - aBlock.GetSize().Z % 2),
			aLight
		),
		GetShadowUV(aWorld % aLight.Abs().Max(), aLight).XY()
	)
	._Clear()
	._DrawBlock(aBlock, V3(), aWorld, aLight);

	// Cache preparation for direct sprite sampling, independent of any viewport.
	private static ref tRenderEnv _PrepareSprites(this ref tRenderEnv aEnv, IReadOnlyList<tBlock> aBlocks)
	{
		var Camera = aEnv.Camera;
		Camera.PixelStep = 1;
		Camera.PixelSamples = 1;
		var Cache = aEnv.SpriteBuffer;
		var Jobs = aBlocks.Distinct().Where(a => !Cache.ContainsKey((Camera.M, a))).ToArray();
		var Sprites = new tSprite[Jobs.Length];
		
		void Build(tInt32 I)
		{
			var Size = BlockSpriteSize(Jobs[I], Camera);
			Sprites[I] = BuildSprite(Camera, Jobs[I], Size, V2(), Size);
		}

		if (aEnv.ParallelSoftware && Jobs.Length > 1)
		{
			Parallel.For(0, Jobs.Length, Build);
		}
		else
		{
			for (var I = 0; I < Jobs.Length; I += 1)
			{
				Build(I);
			}
		}

		for (var I = 0; I < Jobs.Length; I += 1)
		{
			Cache.Add((Camera.M, Jobs[I]), Sprites[I]);
		}
		
		return ref aEnv;
	}

	private static ref tRenderEnv _DrawScene(
		this ref tRenderEnv aEnv,
		tSprite aCanvas,
		tShadow aShadow,
		IReadOnlyList<(tV3 Pos, tBlock Block)> aItems,
		IReadOnlyList<(tV3 Pos, tBlock Block)>? aShadowItems
	)
	{
		var Camera = aEnv.Camera;
		var SpriteCamera = Camera;
		SpriteCamera.PixelStep = 1;
		SpriteCamera.PixelSamples = 1;
		var Light = aEnv.LightDirection;
		var Sprites = aEnv.SpriteBuffer;
		var Clips = aEnv.SpriteClips;
		var Shadows = aEnv.ShadowBuffer;
		
		var HasShadow =
		aShadow.Mode != tShadowMode.Off && aShadow.Size.X > 0 && aShadow.Size.Y > 0 && Light.Abs().Max() != 0;
		
		var Casters = aShadowItems ?? aItems;
		var CanvasSize = aCanvas.Size;

		var Projections = aItems
		.Select(
			a =>
			{
				var Screen = a.Pos * Camera.M;
				var FullSize = BlockSpriteSize(a.Block, Camera);
				return (Screen, FullSize, Placement: SpritePlacement(CanvasSize, FullSize, Screen, Camera));
			}
		)
		.ToArray();

		var RequiredClips = aItems
		.Select((a, i) => (Block: a.Block, Projection: Projections[i]))
		.Where(
			a =>
			a.Projection.Placement.Visible
			&& (a.Projection.Placement.Clip != V2() || a.Projection.Placement.Size != a.Projection.FullSize)
		)
		.Select(a => (Camera.M, a.Block, a.Projection.Placement.Clip, a.Projection.Placement.Size))
		.ToHashSet();

		foreach (var Key in Clips.Keys.Where(a => !RequiredClips.Contains(a)).ToArray())
		{
			Clips.Remove(Key);
		}

		if (!aEnv.ParallelSoftware)
		{
			aCanvas._Clear();
			aShadow._Clear();
			var SpriteShadow = aShadowItems == null ? aShadow : CreateShadow(V2(), V2(), tShadowMode.Off);
			
			foreach (var Item in aItems)
			{
				_DrawTo(ref aEnv, aCanvas, SpriteShadow, Item.Block, Item.Pos);
			}

			if (aShadowItems != null && HasShadow)
			{
				foreach (var Item in Casters)
				{
					if ((Item.Block.Materials & 1) == 0)
					{
						continue;
					}
					
					var World = Item.Pos + aShadow.Origin;
					var Source = Shadows.GetOrCreateShadow(Light, Item.Block, World);
					aShadow._DrawShadow(Source, GetShadowUV(World, Light));
				}
			}

			return ref aEnv;
		}

		// Gather unique misses on the calling thread. Workers only write their
		// own result slot; cache dictionaries are published after the join.
		var SpriteJobs = aItems
		.Select((a, i) => (Block: a.Block, Projection: Projections[i]))
		.Where(a => a.Projection.Placement.Visible)
		.DistinctBy(a => (a.Block, a.Projection.Placement.Clip, a.Projection.Placement.Size))
		.Where(
			a =>
			a.Projection.Placement.Clip == V2() && a.Projection.Placement.Size == a.Projection.FullSize
			? !Sprites.ContainsKey((Camera.M, a.Block))
			: !Clips.ContainsKey(
				(Camera.M, a.Block, a.Projection.Placement.Clip, a.Projection.Placement.Size)
			)
		)
		.ToArray();

		var ShadowJobs = HasShadow
		? Casters
		.Where(a => (a.Block.Materials & 1) != 0)
		.Select(
			a =>
			(Key: (Light, ShadowLayer(a.Pos + aShadow.Origin, Light), a.Block), World: a.Pos + aShadow.Origin)
		)
		.GroupBy(a => a.Key)
		.Select(a => a.First())
		.Where(a => !Shadows.ContainsKey(a.Key))
		.ToArray()
		: [];

		var NewSprites = new tSprite[SpriteJobs.Length];
		var NewShadows = new tShadow[ShadowJobs.Length];

		void Build(tInt32 aIndex)
		{
			if (aIndex < SpriteJobs.Length)
			{
				var Job = SpriteJobs[aIndex];
				
				NewSprites[aIndex] = BuildSprite(
					SpriteCamera,
					Job.Block,
					Job.Projection.FullSize,
					Job.Projection.Placement.Clip,
					Job.Projection.Placement.Size
				);
			}
			else
			{
				var I = aIndex - SpriteJobs.Length;
				var Job = ShadowJobs[I];
				NewShadows[I] = BuildShadow(Light, Job.Key.Block, Job.World);
			}
		}

		var Jobs = SpriteJobs.Length + ShadowJobs.Length;

		if (Jobs < 2)
		{
			for (var I = 0; I < Jobs; I += 1)
			{
				Build(I);
			}
		}
		else
		{
			Parallel.For(0, Jobs, Build);
		}

		for (var I = 0; I < NewSprites.Length; I += 1)
		{
			var Job = SpriteJobs[I];

			if (
				Job.Projection.Placement.Clip == V2()
				&& Job.Projection.Placement.Size == Job.Projection.FullSize
			)
			{
				Sprites.Add((Camera.M, Job.Block), NewSprites[I]);
			}
			else
			{
				Clips.Add(
					(Camera.M, Job.Block, Job.Projection.Placement.Clip, Job.Projection.Placement.Size),
					NewSprites[I]
				);
			}
		}

		for (var I = 0; I < NewShadows.Length; I += 1)
		{
			Shadows.Add(ShadowJobs[I].Key, NewShadows[I]);
		}

		var Prepared = new tPrepared[aItems.Count + (HasShadow && aShadowItems != null ? Casters.Count : 0)];

		for (var I = 0; I < aItems.Count; I += 1)
		{
			var Item = aItems[I];

			Prepared[I] = new(
				Projections[I].Placement.Visible
				? GetFrameSprite(
					aEnv,
					Item.Block,
					Projections[I].FullSize,
					Projections[I].Placement.Clip,
					Projections[I].Placement.Size
				)
				: default,
				HasShadow && aShadowItems == null && (Item.Block.Materials & 1) != 0
				? Shadows[(Light, ShadowLayer(Item.Pos + aShadow.Origin, Light), Item.Block)]
				: default,
				Projections[I].Screen,
				Item.Pos,
				HasShadow ? GetShadowUV(Item.Pos + aShadow.Origin, Light) : V3(),
				Projections[I].Placement,
				Item.Block.CustomColors
			);
		}

		for (var I = aItems.Count; I < Prepared.Length; I += 1)
		{
			var Item = Casters[I - aItems.Count];

			Prepared[I] = new(
				default,
				(Item.Block.Materials & 1) != 0
				? Shadows[(Light, ShadowLayer(Item.Pos + aShadow.Origin, Light), Item.Block)]
				: default,
				V3(),
				Item.Pos,
				GetShadowUV(Item.Pos + aShadow.Origin, Light),
				default,
				Item.Block.CustomColors
			);
		}

		// Bins retain scene order. A worker owns every plane of its destination
		// tile, so ties remain deterministic without locks or atomic pixel writes.
		var SpriteBins = Bins(aCanvas.Size, false);

		ForTiles(
			aCanvas.Size,
			(aTile, aMin, aMax) =>
			{
				for (var X = aMin.X; X < aMax.X; X += 1)
				{
					for (var Y = aMin.Y; Y < aMax.Y; Y += 1)
					{
						aCanvas.Color[X, Y] = default;
						aCanvas.Rgb[X, Y] = 0;
						aCanvas.Deep[X, Y] = tInt16.MaxValue;
					}
				}
				
				if (SpriteBins[aTile] is not { } Items)
				{
					return;
				}

				for (var Pass = 0; Pass < 2; Pass += 1)
				{
					foreach (var I in Items)
					{
						var Item = Prepared[I];
						var Source = SpriteLayer(Item.Sprite, Pass == 1);
						
						if (Source.Size == V2())
						{
							continue;
						}
						
						var Placement = Item.Placement;
						var Min = mV2.Max(aMin, Placement.TargetMin);
						var Max = mV2.Min(aMax, Placement.TargetMax);

						for (var X = Min.X; X < Max.X; X += 1)
						{
							var U = X * Camera.Step / Camera.Samples - Placement.Origin.X;

							for (var Y = Min.Y; Y < Max.Y; Y += 1)
							{
								var V = Y * Camera.Step / Camera.Samples - Placement.Origin.Y;
								var Color = Source.Color[U, V];
								
								if (Color.IsEmpty() || Pass == 1 && ((X + Y) & 1) != 0)
								{
									continue;
								}
								
								var Depth = Source.Deep[U, V] + Item.Screen.Z;
								
								if (Depth > aCanvas.Deep[X, Y])
								{
									continue;
								}
								
								aCanvas.Deep[X, Y] = (tInt16)Depth;
								
								aCanvas.Color[X, Y] =
								Source.ColorMix != null
								? mSpriteSmoothing.NearestColor(
									mSpriteSmoothing.PixelRgb(Source, U, V, Item.Colors),
									Color.IsTransparent()
								)
								: ResolveColor(Color, Item.Colors);
								
								aCanvas.Rgb[X, Y] =
								Source.ColorMix != null
								? mSpriteSmoothing.Encode(mSpriteSmoothing.PixelRgb(Source, U, V, Item.Colors))
								: Source.Rgb[U, V];
								
								aCanvas.Normal[X, Y] = Source.Normal[U, V];
								var Bits = Source.PosBits[U, V];
								var World = Item.World;
								
								aCanvas.PosBits[X, Y] = (tNat8)(
									((((Bits >> 4) + World.X) & 3) << 4)
									| ((((Bits >> 2) + World.Y) & 3) << 2)
									| ((Bits + World.Z) & 3)
								);
							}
						}
					}
				}
			}
		);

		if (HasShadow)
		{
			var ShadowBins = Bins(aShadow.Size, true);

			ForTiles(
				aShadow.Size,
				(aTile, aMin, aMax) =>
				{
					for (var X = aMin.X; X < aMax.X; X += 1)
					{
						for (var Y = aMin.Y; Y < aMax.Y; Y += 1)
						{
							aShadow.Deep[X, Y] = tInt16.MaxValue;
						}
					}
					
					if (ShadowBins[aTile] is not { } Items)
					{
						return;
					}

					foreach (var I in Items)
					{
						var Item = Prepared[I];
						var Source = Item.Shadow;
						var Offset = Item.ShadowScreen.XY() + (aShadow.Size >> 1) + aShadow.Offset - (Source.Size >> 1);
						var Min = mV2.Max(aMin, Offset);
						var Max = mV2.Min(aMax, Offset + Source.Size);

						for (var X = Min.X; X < Max.X; X += 1)
						{
							for (var Y = Min.Y; Y < Max.Y; Y += 1)
							{
								var Depth = Source.Deep[X - Offset.X, Y - Offset.Y];
								
								if (Depth != tInt16.MaxValue)
								{
									aShadow.Deep[X, Y] = Math.Min(aShadow.Deep[X, Y], (tInt16)(Depth + Item.ShadowScreen.Z));
								}
							}
						}
					}
				}
			);
		}
		else
		{
			aShadow._Clear();
		}

		return ref aEnv;

		List<tInt32>?[] Bins(tV2 aSize, tBool aShadows)
		{
			var Columns = (aSize.X + cTileSize - 1) / cTileSize;
			var Rows = (aSize.Y + cTileSize - 1) / cTileSize;
			var Result = new List<tInt32>?[Columns * Rows];

			for (var I = 0; I < Prepared.Length; I += 1)
			{
				var Item = Prepared[I];
				var Size = aShadows ? Item.Shadow.Size : Item.Placement.TargetMax - Item.Placement.TargetMin;
				
				var Offset = aShadows
				? Item.ShadowScreen.XY() + (aSize >> 1) + aShadow.Offset - (Size >> 1)
				: Item.Placement.TargetMin;
				
				var Min = mV2.Max(V2(), Offset);
				var Max = mV2.Min(aSize, Offset + Size);
				
				if (Min.X >= Max.X || Min.Y >= Max.Y)
				{
					continue;
				}
				
				for (var Y = Min.Y / cTileSize; Y <= (Max.Y - 1) / cTileSize; Y += 1)
				{
					for (var X = Min.X / cTileSize; X <= (Max.X - 1) / cTileSize; X += 1)
					{
						(Result[Y * Columns + X] ??= new()).Add(I);
					}
				}
			}

			return Result;
		}
	}
}