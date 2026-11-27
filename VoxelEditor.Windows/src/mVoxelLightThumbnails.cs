using System;
using System.Collections.Generic;
using System.Linq;
using SDL3;
using static mV2;
using static mV3;
using static mVoxelRenderer;

internal static partial class mVoxelThumbnails
{
	internal sealed partial class tCache
	{
		private unsafe tImage CreateLitScene(
			IntPtr aRenderer,
			mVoxelEnvironment.tEnvironment aData,
			Dictionary<tInt32, mVoxelSceneEditor.tLinked> aLinked,
			tRenderEnv aEnv,
			tV3 aMin,
			tV3 aMax
		)
		{
			aEnv._SetScale(1)._Update();
			var Center = (aMin + aMax) / 2;
			var Extent = GetSpriteSize(aMax - aMin + V3(1), aEnv.Camera.M);
			var VoxelZoom = Options.ZoomMode == mVoxelZoom.tZoomMode.Voxel;
			
			if (VoxelZoom)
			{
				var Scale = new[] { 1, 2, 3, 4, 6, 9, 12, 18, 27, 36 }.Last(a => a == 1 || (tInt64)(Extent.Max() - 2) * a + 2 <= cSize - 16);
				aEnv._SetScale(Scale)._Update();
				Extent = GetSpriteSize(aMax - aMin + V3(1), aEnv.Camera.M);
			}
			
			var Step = VoxelZoom ? 1 : Math.Max(1, (Extent.Max() + cSize - 17) / (cSize - 16));
			while (VoxelZoom && (Extent.Max() + Step - 1) / Step > cSize - 16) { Step *= 3; }
			aEnv.Camera.PixelStep = Step;
			aEnv.DepthOutlineThreshold = Options.DepthOutlines ? mDepthOutlines.Threshold(aEnv.Camera) : 0;
			aEnv.DepthOutlineRadius256 = mDepthOutlines.Radius256(aEnv.PatternScale, Step);
			var Size = (Extent + V2(Step - 1)) / Step + V2(16);
			
			var Scene = new mVoxelSceneEditor.tSceneState
			{
				Data = aData,
				ViewEnvironment = aEnv,
				Center = Center,
				NeedsFit = false,
				LastScan = tInt64.MaxValue,
				ShadowMode = Options.ShadowMode,
			};
			
			foreach (var (Index, Linked) in aLinked)
			{
				if (Index >= 0)
				{
					Scene.Linked.Add(aData.Assets[Index], Linked);
				}
			}
			
			var Lighting = mVoxelSceneEditor.CreateLighting(Scene, Size);
			aEnv.PointLighting = Lighting;
			var Texture = this.NewTexture(aRenderer);

			try
			{
				if (this.Native is { } Native)
				{
					this.FlushUI(aRenderer);
					
					var Layout = Options.ShadowMode == tShadowMode.Off
					? (Size: V2(), Offset: V2(), Origin: V3())
					: GetShadowLayout(aMin, aMax, aEnv.LightDirection, Center);
					
					if ((tInt64)Layout.Size.X * Layout.Size.Y > 16 * 1024 * 1024) { throw new NotSupportedException("Shadow preview exceeds the render budget; disable shadows for this area."); }
					
					Native.Begin(
						aEnv.Camera,
						aEnv.LightDirection,
						Size,
						Layout.Size,
						Layout.Offset,
						Layout.Origin,
						Options.ShadowMode
					);

					for (var I = 0; I < aData.Instances.Count; I++)
					{
						var Item = aData.Instances[I];
						var Asset = aLinked[Item.AssetIndex];
						
						Native.Queue(
							Native.GetAsset(Asset.Voxels, Asset.Modified),
							mVoxelEnvironment.Orientation(Item),
							V3(Item.Position[0], Item.Position[1], Item.Position[2]) - Center,
							I,
							mVoxelEnvironment.Colors(Item, Asset.Voxels),
							aCastShadow: Item.Light == null,
							aView: ObjectView(aEnv, Item.Yaw)
						);
					}

					Native.Render(
						0,
						tDebugRenderMode.None,
						false,
						Center,
						0,
						false,
						aBackground: cBackground,
						aLighting: Lighting,
						aDepthOutlineThreshold: aEnv.DepthOutlineThreshold,
						aDepthOutlineRadius256: aEnv.DepthOutlineRadius256
					);
					
					var Handle = this.TextureHandle(Texture);
					Native.CopyPreview(Handle, V2(cSize), cBackground, !VoxelZoom);
					
					return new()
					{
						Texture = Texture,
						Empty = aData.Instances.Count == 0,
						ValidationReadback = () => Native.ReadTextureForValidation(Handle, V2(cSize)),
					};
				}

				using var State = new mVoxelEditorWin.tWindowState
				{
					Scene = Scene,
					Editor = mVoxelEditor.Create(Size, 1),
					Pixels = Enumerable.Repeat(cBackground, Size.X * Size.Y).ToArray(),
				};
				
				State.Editor.RenderEnv = aEnv;
				
				if (Options.ShadowMode != tShadowMode.Off)
				{
					var Layout = GetShadowLayout(aMin, aMax, aEnv.LightDirection, Center);
					if ((tInt64)Layout.Size.X * Layout.Size.Y > 16 * 1024 * 1024) { throw new NotSupportedException("Shadow preview exceeds the render budget; disable shadows for this area."); }
				}
				
				State.Editor.ShowSmoothing = true;
				State.Editor.Canvas = CreateSprite(Size);
				State.Editor.MousePos = V2(-1);
				mVoxelSceneEditor.PrepareSoftware(State);
				mVoxelSceneEditor.Render(State, Size);
				
				fixed (tInt32* P = State.Pixels)
				{
					State.Editor.RenderEnv._RenderToBuffer(
						State.Editor.Canvas,
						State.Editor.Shadow,
						(IntPtr)P,
						Size,
						tDebugRenderMode.None
					);
				}
				
				var Lo = Size;
				var Hi = V2(-1);
				
				for (var X = 0; X < Size.X; X++)
				{
					for (var Y = 0; Y < Size.Y; Y++)
					{
						if (!State.Editor.Canvas.Color[X, Y].IsEmpty())
						{
							Lo = mV2.Min(Lo, V2(X, Y));
							Hi = mV2.Max(Hi, V2(X, Y));
						}
					}
				}
				
				var Pixels = Enumerable.Repeat(cBackground, cSize * cSize).ToArray();

				if (Hi.X >= Lo.X)
				{
					var Span = Hi - Lo + V2(1);
					var Scale = VoxelZoom ? 1 : MathF.Min((cSize - 16f) / Span.X, (cSize - 16f) / Span.Y);
					var Draw = mV2.Max(V2(1), V2((tInt32)(Span.X * Scale), (tInt32)(Span.Y * Scale)));
					var Offset = (V2(cSize) - Draw) / 2;

					for (var Y = 0; Y < Draw.Y; Y++)
					{
						for (var X = 0; X < Draw.X; X++)
						{
							Pixels[(Y + Offset.Y) * cSize + X + Offset.X] = State.Pixels[
								(Hi.Y - Y * Span.Y / Draw.Y) * Size.X + Lo.X + X * Span.X / Draw.X
							];
						}
					}
				}

				this.SetPixels(Texture, Pixels);
				
				return new()
				{
					Texture = Texture,
					Pixels = Pixels,
					Empty = Hi.X < Lo.X,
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