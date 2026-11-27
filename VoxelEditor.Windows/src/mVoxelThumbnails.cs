using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mV3;
using static mVoxelRenderer;

internal static partial class mVoxelThumbnails
{
	internal const tInt32 cSize = 128;

	internal const tInt32 cBackground = unchecked((tInt32)0xff11151a);

	internal sealed class tImage : IDisposable
	{
		public IntPtr Texture;
		public tInt32[] Pixels = [];
		internal Func<tInt32[]>? ValidationReadback;

		internal tInt32[] ReadPixelsForValidation() =>
		this.Pixels.Length > 0 ? this.Pixels : this.ValidationReadback?.Invoke() ?? [];

		public tBool Empty;
		public tBool Loading;
		internal tBool Checking;
		internal tBool Dirty;
		internal tInt32 Generation;
		internal tText PathName = "";
		internal tNat32 GpuTexture;
		public tText? Error;
		public tInt64 Modified;
		public tInt64 Length;
		internal tText[]? SceneIds;
		internal tText? DependencyStamp;
		internal tInt64 DependencyChecked;

		public void Dispose()
		{
			if (Texture != IntPtr.Zero)
			{
				SDL.DestroyTexture(Texture);
				Texture = IntPtr.Zero;
			}
		}
	}

	internal sealed partial class tCache : IDisposable
	{
		private readonly Dictionary<tText, tImage> Files = new(StringComparer.OrdinalIgnoreCase);
		private tColor[,,]? CurrentVoxels;
		private tInt64 CurrentRevision;
		private tImage? Current;
		private tRenderEnv? Environment;
		private tBool IsWorker;
		private tNat32 WorkerTarget;
		private tWorker? Worker;
		internal Action<tText>? BeforeLoadForValidation;
		private mGpuResidentRenderer.tRenderer? Native;
		internal tInt64 BufferCopyBytes => (this.Native?.BufferCopyBytes ?? 0) + (this.Worker?.Gpu?.BufferCopyBytes ?? 0);
		internal mGpuResidentRenderer.tStatistics? WorkerStatistics => this.Worker?.Gpu?.Statistics;
		internal tInt64 FileBuilds => this.Worker?.Builds ?? 0;
		internal tText[] CachedPaths => this.Files.Keys.ToArray();
		internal mGpuResidentRenderer.tStatistics? Statistics => this.Native?.Statistics;

		internal void UseGpu(tBool aEnabled)
		{
			if (aEnabled == (this.Native != null))
			{
				return;
			}
			
			this.Current?.Dispose();
			this.Current = null;
			this.CurrentVoxels = null;
			this.Environment = null;
			this.Native?.Dispose();
			this.Native = aEnabled ? new(true) : null;
		}

		internal tImage GetCurrent(IntPtr aRenderer, tColor[,,] aVoxels, tInt64 aRevision)
		{
			if (!ReferenceEquals(CurrentVoxels, aVoxels) || CurrentRevision != aRevision || Current == null)
			{
				var Image = Create(aRenderer, aVoxels, aRevision);
				Current?.Dispose();
				Current = Image;
				CurrentVoxels = aVoxels;
				CurrentRevision = aRevision;
			}

			return Current;
		}

		// Covered docks may reuse an existing image without loading or refreshing it.
		internal tImage PeekFile(tText aPath) => this.Files.GetValueOrDefault(Path.GetFullPath(aPath)) ?? new();

		internal tImage GetFile(IntPtr aRenderer, tText aPath)
		{
			var PathName = Path.GetFullPath(aPath);

			if (!this.Files.TryGetValue(PathName, out var Image))
			{
				Image = new() { PathName = PathName, Loading = true };
				this.Files.Add(PathName, Image);
				this.QueueLoad(aRenderer, Image);
			}
			else if (Image.Dirty)
			{
				this.QueueLoad(aRenderer, Image);
			}
			else if (
				!Image.Loading
				&& !Image.Checking
				&& Stopwatch.GetElapsedTime(Image.DependencyChecked).TotalSeconds >= 1
			)
			{
				this.QueueCheck(Image);
			}

			return Image;
		}

		internal void Invalidate(tText aPath)
		{
			var PathName = Path.GetFullPath(aPath);
			
			if (this.Files.TryGetValue(PathName, out var Image))
			{
				Image.Dirty = true;
			}

			if (mVoxelAssets.TryParse(aPath, out var Asset))
			{
				foreach (var Entry in this.Files.Values)
				{
					if (
						tText.Equals(
							Path.GetDirectoryName(Entry.PathName),
							Path.GetDirectoryName(PathName),
							StringComparison.OrdinalIgnoreCase
						)
						&& Entry.SceneIds?.Contains(Asset.Id, StringComparer.OrdinalIgnoreCase) == true
					)
					{
						Entry.Dirty = true;
					}
				}
			}
		}

		private IntPtr NewTexture(IntPtr aRenderer)
		{
			if (this.IsWorker)
			{
				return IntPtr.Zero;
			}
			
			var Texture = SDL.CreateTexture(
				aRenderer,
				SDL.PixelFormat.ARGB8888,
				SDL.TextureAccess.Static,
				cSize,
				cSize
			);
			
			if (Texture == IntPtr.Zero)
			{
				throw new InvalidOperationException(SDL.GetError());
			}
			
			SDL.SetTextureScaleMode(Texture, SDL.ScaleMode.Nearest);
			return Texture;
		}

		private tNat32 TextureHandle(IntPtr aTexture) =>
		this.IsWorker
		? this.WorkerTarget
		: (tNat32)
		SDL.GetNumberProperty(SDL.GetTextureProperties(aTexture), SDL.Props.TextureOpenGLTextureNumber, 0);

		private void FlushUI(IntPtr aRenderer)
		{
			if (!this.IsWorker)
			{
				SDL.FlushRenderer(aRenderer);
			}
		}

		private unsafe void SetPixels(IntPtr aTexture, tInt32[] aPixels)
		{
			if (this.IsWorker)
			{
				return;
			}
			
			fixed (tInt32* P = aPixels)
			{
				if (!SDL.UpdateTexture(aTexture, IntPtr.Zero, (IntPtr)P, cSize * sizeof(tInt32)))
				{
					throw new InvalidOperationException(SDL.GetError());
				}
			}
		}

		private unsafe tImage Create(IntPtr aRenderer, tColor[,,] aVoxels, tInt64 aRevision = 0)
		{
			if (this.ConfiguredFrame) { return this.CreateConfigured(aRenderer, aVoxels, aRevision); }
			
			if (this.Native != null)
			{
				return this.CreateNative(aRenderer, aVoxels, aRevision);
			}
			
			var Pixels = Enumerable.Repeat(cBackground, cSize * cSize).ToArray();
			var Min = V3(aVoxels.GetLength(0), aVoxels.GetLength(1), aVoxels.GetLength(2));
			var Max = V3(-1);

			for (var Z = 0; Z < aVoxels.GetLength(2); Z += 1)
			{
				for (var Y = 0; Y < aVoxels.GetLength(1); Y += 1)
				{
					for (var X = 0; X < aVoxels.GetLength(0); X += 1)
					{
						if (aVoxels[X, Y, Z].IsEmpty())
						{
							continue;
						}
						
						Min = mV3.Min(Min, V3(X, Y, Z));
						Max = mV3.Max(Max, V3(X, Y, Z));
					}
				}
			}

			var Empty = Max.X < 0;

			if (!Empty)
			{
				// Tight voxel bounds also keep sparse, large files cheap to preview.
				var Size = Max - Min + V3(1);
				// Sprite projection centers on an integer voxel. Pad even bounds so
				// supersampling cannot move the outermost pattern beyond the canvas.
				var PaddedSize = Size + V3(1 - Size.X % 2, 1 - Size.Y % 2, 1 - Size.Z % 2);
				var Voxels = aVoxels;

				if (Min != V3() || PaddedSize != V3(aVoxels.GetLength(0), aVoxels.GetLength(1), aVoxels.GetLength(2)))
				{
					Voxels = new tColor[PaddedSize.X, PaddedSize.Y, PaddedSize.Z];
					ShareCustomColors(aVoxels, Voxels);

					for (var Z = 0; Z < Size.Z; Z += 1)
					{
						for (var Y = 0; Y < Size.Y; Y += 1)
						{
							for (var X = 0; X < Size.X; X += 1)
							{
								Voxels[X, Y, Z] = aVoxels[X + Min.X, Y + Min.Y, Z + Min.Z];
							}
						}
					}
				}

				Size = PaddedSize;

				var PreviewEnv = this.PreviewEnvironment();
				var BaseExtent = (GetSpriteSize(Size, PreviewEnv.Camera.M).Max() - 2) / PreviewEnv.PatternScale + 2;
				
				var PatternScale =
				BaseExtent * 9 <= cSize - 16 ? 9
				: BaseExtent * 3 <= cSize - 16 ? 3
				: 1;
				
				if (PreviewEnv.PatternScale != PatternScale)
				{
					PreviewEnv._SetScale(PatternScale);
				}
				
				PreviewEnv._Update();
				var Canvas = CreateSprite(GetSpriteSize(Size, PreviewEnv.Camera.M))._Clear();
				var Source = Enumerable.Repeat(cBackground, Canvas.Size.X * Canvas.Size.Y).ToArray();
				var NoShadow = CreateShadow(V2(), V2());

				try
				{
					PreviewEnv._DrawTo(Canvas, NoShadow, CreateBlock(Voxels), V3());
				}
				finally
				{
					PreviewEnv.SpriteBuffer.Clear();
				}

				Environment = PreviewEnv;
				var Left = Canvas.Size.X;
				var Top = Canvas.Size.Y;
				var Right = -1;
				var Bottom = -1;

				for (var Y = 0; Y < Canvas.Size.Y; Y += 1)
				{
					for (var X = 0; X < Canvas.Size.X; X += 1)
					{
						if (Canvas.Color[X, Y].Value == 0)
						{
							continue;
						}
						
						var Normal = GetNormal3D(Canvas.Normal[X, Y], PreviewEnv.Camera);
						var H = 50 + Math.Max(0, mV3.Sum(Normal * PreviewEnv.LightDirection * V3(1, 1, -1))) / 9;
						var Color = mSpriteSmoothing.PixelRgb(Canvas, X, Y) * H / 256;
						
						Source[Y * Canvas.Size.X + X] =
						unchecked((tInt32)0xff000000)
						| (Math.Min(255, Color.X) << 16)
						| (Math.Min(255, Color.Y) << 8)
						| Math.Min(255, Color.Z);
						
						Left = Math.Min(Left, X);
						Top = Math.Min(Top, Y);
						Right = Math.Max(Right, X);
						Bottom = Math.Max(Bottom, Y);
					}
				}

				Empty = Right < Left;

				if (!Empty)
				{
					var Width = Right - Left + 1;
					var Height = Bottom - Top + 1;
					var Scale = MathF.Min((cSize - 16f) / Width, (cSize - 16f) / Height);
					var DrawWidth = Math.Max(1, (tInt32)(Width * Scale));
					var DrawHeight = Math.Max(1, (tInt32)(Height * Scale));
					var OffsetX = (cSize - DrawWidth) / 2;
					var OffsetY = (cSize - DrawHeight) / 2;

					for (var Y = 0; Y < DrawHeight; Y += 1)
					{
						for (var X = 0; X < DrawWidth; X += 1)
						{
							// Renderer coordinates grow toward +Z; screen coordinates grow downward.
							Pixels[(Y + OffsetY) * cSize + X + OffsetX] = Source[
								(Bottom - Y * Height / DrawHeight) * Canvas.Size.X + Left + X * Width / DrawWidth
							];
						}
					}
				}
			}

			var Texture = this.NewTexture(aRenderer);
			
			var Image = new tImage
			{
				Texture = Texture,
				Pixels = Pixels,
				Empty = Empty,
			};

			this.SetPixels(Texture, Pixels);

			return Image;
		}

		private tImage CreateNative(IntPtr aRenderer, tColor[,,] aVoxels, tInt64 aRevision)
		{
			this.FlushUI(aRenderer);
			var Native = this.Native!;
			var Asset = Native.GetAsset(aVoxels, aRevision);
			
			var Env = this.PreviewEnvironment();
			var Span = Asset.Max - Asset.Min;
			var Size = Span + V3(1 - Span.X % 2, 1 - Span.Y % 2, 1 - Span.Z % 2);
			var BaseExtent = (GetSpriteSize(Size, Env.Camera.M).Max() - 2) / Env.PatternScale + 2;
			
			var Scale =
			BaseExtent * 9 <= cSize - 16 ? 9
			: BaseExtent * 3 <= cSize - 16 ? 3
			: 1;
			
			if (Env.PatternScale != Scale)
			{
				Env._SetScale(Scale);
			}
			
			Env._Update();
			this.Environment = Env;
			var FrameSize = GetSpriteSize(Size, Env.Camera.M);
			Native.Begin(Env.Camera, Env.LightDirection, FrameSize, V2(), V2());
			Native.Queue(Asset, 0, -(Asset.Min + Size / 2), 0);
			Native.Render(0, tDebugRenderMode.None, false, V3(), 0, false, aBackground: cBackground);
			var Texture = this.NewTexture(aRenderer);
			var Handle = this.TextureHandle(Texture);
			Native.CopyPreview(Handle, V2(cSize), cBackground);
			
			return new()
			{
				Texture = Texture,
				Empty = Asset.Empty,
				ValidationReadback = () => Native.ReadTextureForValidation(Handle, V2(cSize)),
			};
		}

		public void Dispose()
		{
			this.Worker?.Dispose();
			this.Drain();
			Current?.Dispose();
			
			foreach (var Image in Files.Values)
			{
				Image.Dispose();
			}
			
			Files.Clear();
			this.Native?.Dispose();
			this.Native = null;
		}
	}

	internal static tBool DrawTile(
		mRef.tRef<tUIPanel> aParent,
		tImage aImage,
		(tText Group, tText Image, tText Button) aIds,
		tText aLabel,
		tText aDetail,
		tReal32 aWidth,
		tBool aSelected,
		tBool aSelectImage = false
	)
	{
		var Parent = aParent.RequireOpenPanel();
		var Selected = false;
		
		using var Cell = new mRef.tRef<tUIPanel>(
			Parent with
			{
				Draw = new(default, (aWidth, 0), new(aIds.Group), []),
				IsRoot = false,
				Size = default,
			}
		);

		Cell.AddListV(
			a => a with { MinSpacing = 3 },
			aP =>
			{
				Draw(aP, aImage, aIds.Image, aLabel, aWidth, aWidth, aSelected);
				var Panel = aP.RequireOpenPanel();
				
				if (
					aSelectImage
					&& Panel.Input.MouseLeftPressed
					&& Panel.GetHitRect(new(aIds.Image)).Contains(Panel.Input.Mouse)
				)
				{
					Selected = true;
				}
				
				var TextStyle = Panel.GetStyle(() => mUIText.tStyle.Default).Resolve(Panel);
				
				if (
					aP.AddButton(
						new(aIds.Button),
						TextStyle.Ellipsize(aLabel, aWidth - 8),
						a =>
						a with
						{
							MinWidth = aWidth,
							PaddingX = 4,
							PaddingY = 4,
							BackgroundStyle = a.BackgroundStyle with
							{
								Color = aSelected ? new(30, 131, 188) : new(35, 50, 63),
							},
						}
					)
				)
				{
					Selected = true;
				}
				
				aP.AddText(TextStyle.Ellipsize(aDetail, aWidth - 8));
			}
		);

		var Child = Cell.RequireOpenPanel();
		
		aParent.Set(
			mUI.AddElementDraw(
				Parent with
				{
					State = Child.State,
					AutomationRequests = Child.AutomationRequests,
					FocusOrderCurrent = Child.FocusOrderCurrent,
				},
				Child.Draw with
				{
					Size = (aWidth, Child.Size.Y),
				}
			)
		);
		
		return Selected;
	}

	internal static void Draw(
		mRef.tRef<tUIPanel> aP,
		tImage aImage,
		tText aId,
		tText aLabel,
		tReal32 aWidth,
		tReal32 aHeight,
		tBool aSelected = false
	)
	{
		var Side = MathF.Min(aWidth, aHeight);

		var Items = new List<mUICommands.tDraw>
		{
			new mUICommands.tFillRect(default, (aWidth, aHeight), new(17, 21, 26)),
		};

		if (!aImage.Loading && aImage.Error == null && aImage.Texture != IntPtr.Zero)
		{
			Items.Add(
				new mUICommands.tDrawTexture(((aWidth - Side) / 2, (aHeight - Side) / 2), (Side, Side), aImage.Texture)
			);
		}

		if (aImage.Loading)
		{
			var Phase = (tInt32)(Stopwatch.GetTimestamp() * 8 / Stopwatch.Frequency) % 8;
			
			for (var I = 0; I < 8; I++)
			{
				var Angle = I * MathF.PI / 4;
				
				Items.Add(
					new mUICommands.tFillRect(
						(aWidth / 2 + MathF.Cos(Angle) * 11 - 2, aHeight / 2 + MathF.Sin(Angle) * 11 - 2),
						(4, 4),
						I == Phase ? new(248, 216, 105) : new(83, 102, 119)
					)
				);
			}
		}
		else if (aImage.Empty || aImage.Error != null)
		{
			var Text = aImage.Error != null ? "?" : "Empty";
			var Panel = aP.RequireOpenPanel();
			var Style = Panel.GetStyle(() => mUIText.tStyle.Default).Resolve(Panel);
			var Width = Style.Width(Text);
			
			Items.Add(
				new mUICommands.tDrawText(
					((aWidth - Width) / 2, (aHeight - Style.Height) / 2),
					(Width, Style.Height),
					Text,
					new(153, 169, 183),
					Font: Style.Font
				)
			);
		}

		Items.Add(
			new mUICommands.tDrawStrokeRect(
				default,
				(aWidth, aHeight),
				aSelected ? new(248, 216, 105) : new(58, 72, 86)
			)
		);
		
		aP.Set(
			mUI.AddElementDraw(
				aP.RequireOpenPanel(),
				new(
					default,
					(aWidth, aHeight),
					new(aId),
					[.. Items],
					mUIAutomationShared.tNode.Group with
					{
						Id = new(aId),
						Text = aLabel,
					}
				)
			)
		);
	}
}