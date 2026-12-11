using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using SDL3;
using static mV2;
using static mV3;
using static mVoxelRenderer;

internal static partial class mVoxelThumbnails
{
	internal sealed partial class tCache
	{
		private static (tText Stamp, Dictionary<tText, mVoxelAssets.tAsset> Index) SceneFiles(
			tText aPath,
			tText[] aIds
		)
		{
			var Index = mVoxelAssets.Index(Path.GetDirectoryName(aPath)!);
			var Seen = new HashSet<tText>(StringComparer.OrdinalIgnoreCase);
			var Stamps = new List<tText>();
			foreach (var Id in aIds) { Visit(Id); }
			var Stamp = tText.Join("\n", Stamps.Order(StringComparer.OrdinalIgnoreCase));
			
			void Visit(tText Id)
			{
				if (!Seen.Add(Id)) { return; }
				if (!Index.TryGetValue(Id, out var Asset)) { Stamps.Add(Id + ":missing"); return; }
				var File = new FileInfo(Asset.Path);
				Stamps.Add(Asset.Path + ":" + File.LastWriteTimeUtc.Ticks + ":" + File.Length);
				if (Asset.IsGroup) { foreach (var Child in mVoxelEnvironment.Load(Asset.Path).Assets) { Visit(Child); } }
			}

			return (Stamp, Index);
		}

		private static tText SceneStamp(tText aPath, tText[] aIds)
		{
			try
			{
				return SceneFiles(aPath, aIds).Stamp;
			}
			catch (Exception Error)
			when (Error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
			{
				return "error:" + Error.Message;
			}
		}

		private unsafe tImage CreateScene(IntPtr aRenderer, tText aPath, out tText[] aIds, out tText aStamp)
		{
			var Native = this.Native;
			aIds = [];
			aStamp = "";
			var Scene = mVoxelEnvironment.Load(aPath);
			aIds = Scene.Assets.ToArray();
			var Files = SceneFiles(aPath, aIds);
			var Library = new mVoxelGroups.tLibrary(Files.Index);
			var Env = this.PreviewEnvironment();
			
			if (Scene.Lighting is { } Lighting)
			{
				Env.LightColors = Lighting.Colors;
				Env._SetLightDirection(Lighting.Direction);
			}
			
			if (Env.PatternScale != 1) { Env._SetScale(1); }
			Env._Update();
			Scene = mVoxelSceneEditor.FlattenForView(Scene, Library, Env, Native);
			aIds = Library.Nodes.Keys.ToArray();
			aStamp = Files.Stamp;
			var Linked = new Dictionary<tInt32, mVoxelSceneEditor.tLinked>();

			foreach (var I in Scene.Instances.Select(a => a.AssetIndex).Distinct())
			{
				if (I == -1)
				{
					var Marker = mVoxelSceneEditor.LightMarker;
					Linked.Add(I, new() { Asset = Marker.Asset, Voxels = Marker.Voxels });
					continue;
				}
				
				if (!Files.Index.TryGetValue(Scene.Assets[I], out var Asset))
				{
					throw new InvalidDataException("Missing asset: " + Scene.Assets[I]);
				}
				
				Linked.Add(
					I,
					new()
					{
						Asset = Asset,
						Modified = File.GetLastWriteTimeUtc(Asset.Path).Ticks,
						Voxels = Library.Nodes[Asset.Id].Voxels!,
					}
				);
			}

			var Min = V3(tInt32.MaxValue);
			var Max = V3(tInt32.MinValue);
			var NativeAssets = new Dictionary<tInt32, mGpuResidentRenderer.tAsset>();

			if (Native != null)
			{
				this.FlushUI(aRenderer);
				// Start a new cache generation before loading another scene's sources.
				// The preceding thumbnail no longer pins its entire voxel working set.
				Native.BeginAssetLoad();
				
				foreach (var Item in Linked)
				{
					NativeAssets.Add(Item.Key, Native.GetAsset(Item.Value.Voxels, Item.Value.Modified));
				}
			}
			else
			{
				Parallel.ForEach(
					Scene.Instances.GroupBy(a => a.AssetIndex),
					aGroup =>
					{
						foreach (var Rotation in aGroup.Select(mVoxelEnvironment.Orientation).Distinct())
						{
							mVoxelSceneEditor.RenderBlock(Linked[aGroup.Key], Rotation);
						}
					}
				);
			}

			foreach (var Item in Scene.Instances)
			{
				var Bounds =
				Native != null
				? NativeAssets[Item.AssetIndex].Bounds(mVoxelEnvironment.Orientation(Item))
				: mVoxelSceneEditor.AssetBounds(Linked[Item.AssetIndex], mVoxelEnvironment.Orientation(Item));
				
				if (ObjectView(Env, Item.Yaw) is { } View)
				{
					var Span = Bounds.Max - Bounds.Min;
					var Pivot = Bounds.Min + (Span + V3(1 - Span.X % 2, 1 - Span.Y % 2, 1 - Span.Z % 2)) / 2;
					Bounds = View.Bounds(Bounds.Min, Bounds.Max, Pivot);
				}
				
				var Position = V3(Item.Position[0], Item.Position[1], Item.Position[2]);
				Min = mV3.Min(Min, Position + Bounds.Min);
				Max = mV3.Max(Max, Position + Bounds.Max);
			}

			var Center = Scene.Instances.Count == 0 ? V3() : (Min + Max) / 2;
			
			if (Scene.Instances.Count == 0) { Min = Max = V3(); }
			
			var VirtualSize = Scene.Instances.Count == 0 ? V2(1) : GetSpriteSize(Max - Min + V3(1), Env.Camera.M);

			if (
				this.ConfiguredFrame || Options.PointLights && Scene.Instances.Any(a => a.Light != null)
				|| PixelFilter != mPixelUpscale.tFilter.Block && VirtualSize.Max() <= cSize - 16
			)
			{
				return CreateLitScene(aRenderer, Scene, Linked, Env, Min, Max);
			}
			
			var Texture = this.NewTexture(aRenderer);

			try
			{
				if (Native != null)
				{
					Native.Begin(Env.Camera, Env.LightDirection, VirtualSize, V2(), V2(), aLightColors: Env.LightColors);
					
					foreach (var Item in Scene.Instances)
					{
						Native.Queue(
							NativeAssets[Item.AssetIndex],
							mVoxelEnvironment.Orientation(Item),
							V3(Item.Position[0], Item.Position[1], Item.Position[2]) - Center,
							0,
							mVoxelEnvironment.Colors(Item, Linked[Item.AssetIndex].Voxels),
							aSmoothing: Env.SmoothingEnabled,
							aView: ObjectView(Env, Item.Yaw)
						);
					}
					
					var Handle = this.TextureHandle(Texture);
					Native.RenderThumbnail(Handle, V2(cSize), cBackground);
					
					return new()
					{
						Texture = Texture,
						Empty = NativeAssets.Values.All(a => a.Empty),
						ValidationReadback = () => Native.ReadTextureForValidation(Handle, V2(cSize)),
					};
				}

				// Sample the cached sprites directly into the thumbnail. Even scenes
				// with far-apart instances need only a 128x128 output, no giant canvas.
				var Prepared = new List<(tSprite Sprite, tV3 Screen, tCustomColors Colors)>();

				try
				{
					var Items = Scene
					.Instances.Select(
						a =>
						{
							var Render = mVoxelSceneEditor.RenderBlock(
								Linked[a.AssetIndex],
								mVoxelEnvironment.Orientation(a)
							);
							
							var Block = Render.Block;
							Block.CustomColors = mVoxelEnvironment.Colors(a, Linked[a.AssetIndex].Voxels);
							Block.Smoothing &= Env.SmoothingEnabled;
							Block.View = ObjectView(Env, a.Yaw);
							
							return (
								Pos: V3(a.Position[0], a.Position[1], a.Position[2]) + Render.Center - Center,
								Block
							);
						}
					)
					.ToArray();

					Env._PrepareSprites(Items.Select(a => a.Block).ToArray());

					foreach (var Item in Items)
					{
						Prepared.Add(
							(
								Env.SpriteBuffer[(Env.Camera.M, Item.Block)],
								Item.Pos * Env.Camera.M,
								Item.Block.CustomColors
							)
						);
					}
				}
				finally
				{
					Env.SpriteBuffer.Clear();
					Env.ShadowBuffer.Clear();
				}

				var Pixels = Enumerable.Repeat(cBackground, cSize * cSize).ToArray();
				var Scale = MathF.Min((cSize - 16f) / VirtualSize.X, (cSize - 16f) / VirtualSize.Y);
				var Draw = mV2.Max(V2(1), V2((tInt32)(VirtualSize.X * Scale), (tInt32)(VirtualSize.Y * Scale)));
				var Offset = (V2(cSize) - Draw) / 2;

				Parallel.For(
					0,
					Draw.Y,
					Y =>
					{
						for (var X = 0; X < Draw.X; X += 1)
						{
							var P = V2(
								(tInt32)((tInt64)X * VirtualSize.X / Draw.X),
								VirtualSize.Y - 1 - (tInt32)((tInt64)Y * VirtualSize.Y / Draw.Y)
							);
							
							var Depth = tInt32.MaxValue;
							var Color = cBackground;
							var Transparent = false;

							foreach (var Item in Prepared)
							{
								var UV = P - ((VirtualSize - Item.Sprite.Size) >> 1) - Item.Screen.XY();
								
								if (!UV.IsInRange(V2(), Item.Sprite.Size - V2(1)))
								{
									continue;
								}
								
								var Surface = SampleLayer(Item.Sprite, UV, V2(X + Offset.X, Y + Offset.Y));
								
								if (Surface.Size == V2() || Surface.Color[UV.X, UV.Y].IsEmpty())
								{
									continue;
								}
								
								var C = Surface.Color[UV.X, UV.Y];
								var D = Surface.Deep[UV.X, UV.Y] + Item.Screen.Z;
								
								if (D > Depth || D == Depth && Transparent && !C.IsTransparent())
								{
									continue;
								}
								
								Depth = D;
								Transparent = C.IsTransparent();
								var Normal = GetNormal3D(Surface.Normal[UV.X, UV.Y], Env.Camera);
								var Direct = Math.Max(0, mV3.Sum(Normal * Env.LightDirection * V3(1, 1, -1))) / 9;
								var RGB = mSpriteSmoothing.PixelRgb(Surface, UV.X, UV.Y, Item.Colors) * Env.LightColors.ScaledIrradiance(Direct) / tLightColors.cIrradianceScale;
								
								Color =
								unchecked((tInt32)0xff000000)
								| (Math.Min(255, RGB.X) << 16)
								| (Math.Min(255, RGB.Y) << 8)
								| Math.Min(255, RGB.Z);
							}

							Pixels[(Y + Offset.Y) * cSize + X + Offset.X] = Color;
						}
					}
				);

				this.SetPixels(Texture, Pixels);
				
				return new()
				{
					Texture = Texture,
					Pixels = Pixels,
					Empty = Prepared.All(
						a =>
						a.Sprite.Color.Cast<tColor>().All(c => c.IsEmpty())
						&& (
							a.Sprite.Transparent == null
							|| a.Sprite.Transparent.Sprite.Color.Cast<tColor>().All(c => c.IsEmpty())
						)
					),
				};
			}
			catch (NotSupportedException Error)
			when (Native != null && Error.Message.Contains("budget", StringComparison.OrdinalIgnoreCase))
			{
				// Retry a large working set on a coarse render lattice, entirely
				// on the GPU, with a bounded image and small sprite atlas entries.
				var Camera = Env.Camera;
				var Step = Math.Max(1, (VirtualSize.Max() + cSize - 17) / (cSize - 16));
				Camera.PixelStep = Step;
				Env.Camera = Camera;
				var Frame = (VirtualSize + V2(Step - 1)) / Step + V2(16);
				Native.Begin(Camera, Env.LightDirection, Frame, V2(), V2(), aLightColors: Env.LightColors);
				
				foreach (var Item in Scene.Instances)
				{
					Native.Queue(
						NativeAssets[Item.AssetIndex],
						mVoxelEnvironment.Orientation(Item),
						V3(Item.Position[0], Item.Position[1], Item.Position[2]) - Center,
						0,
						mVoxelEnvironment.Colors(Item, Linked[Item.AssetIndex].Voxels),
						aSmoothing: Env.SmoothingEnabled,
						aView: ObjectView(Env, Item.Yaw)
					);
				}
				
				Native.Render(0, tDebugRenderMode.None, false, Center, 0, false, aBackground: cBackground);
				var Handle = this.TextureHandle(Texture);
				Native.CopyPreview(Handle, V2(cSize), cBackground, aFilter: PixelFilter);
				
				return new()
				{
					Texture = Texture,
					Empty = NativeAssets.Values.All(a => a.Empty),
					ValidationReadback = () => Native.ReadTextureForValidation(Handle, V2(cSize)),
				};
			}
			catch
			{
				if (Texture != IntPtr.Zero)
				{
					SDL.DestroyTexture(Texture);
				}
				
				throw;
			}
		}
	}
}