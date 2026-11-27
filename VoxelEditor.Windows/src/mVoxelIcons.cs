using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using SDL3;

internal static class mVoxelIcons
{
	internal enum tIcon
	{
		Settings,
		Add,
		Close,
		Open,
		Save,
		SaveAs,
		SaveAll,
		Undo,
		Redo,
		Voxel,
		Scene,
		Group,
		Ungroup,
		Folder,
		Search,
		Filter,
		Select,
		Move,
		Rotate,
		Mirror,
		Build,
		Paint,
		Erase,
		Pipette,
		Light,
		ZoomIn,
		ZoomOut,
		Fit,
		Grid,
		Camera,
		Shadows,
		Pattern,
		Smoothing,
		Scale3,
		BugReport,
		Left,
		Right,
		Up,
		Down,
		Check,
		Copy,
		Paste,
		Duplicate,
		Delete,
		Reset,
		Layers,
		Rectangle,
		Ellipse,
		Line,
		Fill,
		Hand,
		Orbit,
		Height,
		Tilt,
		Square,
	}

	internal sealed class tAtlas : IDisposable
	{
		private Bitmap? Image;
		private tInt32 TileSize;
		private tInt32 Columns;
		private readonly Dictionary<tIcon, tInt32> Indices = new();
		private readonly Dictionary<tIcon, IntPtr> Textures = new();

		internal IntPtr Texture(IntPtr aRenderer, tIcon aIcon)
		{
			if (Textures.TryGetValue(aIcon, out var Cached)) { return Cached; }
			Load();
			using var Cell = CellImage(aIcon);
			var Data = Cell.LockBits(new(0, 0, TileSize, TileSize), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
			var Texture = SDL.CreateTexture(aRenderer, SDL.PixelFormat.ARGB8888, SDL.TextureAccess.Static, TileSize, TileSize);
			
			try
			{
				if (
					Texture == IntPtr.Zero || !SDL.UpdateTexture(Texture, IntPtr.Zero, Data.Scan0, Data.Stride)
					|| !SDL.SetTextureBlendMode(Texture, SDL.BlendMode.Blend) || !SDL.SetTextureScaleMode(Texture, SDL.ScaleMode.Nearest)
				)
				{
					throw new InvalidOperationException(SDL.GetError());
				}
				
				Textures.Add(aIcon, Texture);
				return Texture;
			}
			catch { if (Texture != IntPtr.Zero) { SDL.DestroyTexture(Texture); } throw; }
			finally { Cell.UnlockBits(Data); }
		}

		private Bitmap CellImage(tIcon aIcon)
		{
			if (Indices.TryGetValue(aIcon, out var Index)) { return Image!.Clone(new Rectangle(Index % Columns * TileSize, Index / Columns * TileSize, TileSize, TileSize), PixelFormat.Format32bppArgb); }
			var Cell = new Bitmap(TileSize, TileSize, PixelFormat.Format32bppArgb);
			using var G = Graphics.FromImage(Cell);
			using var Pen = new Pen(Color.FromArgb(235, 241, 246), 3) { LineJoin = System.Drawing.Drawing2D.LineJoin.Round };
			G.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
			
			switch (aIcon)
			{
				case tIcon.Copy:
				case tIcon.Duplicate:
				G.DrawLines(Pen, [new(16, 10), new(10, 10), new(10, 31), new(16, 31)]);
				G.DrawRectangle(Pen, 18, 17, 20, 23);
				if (aIcon == tIcon.Duplicate) { G.DrawLine(Pen, 23, 28, 33, 28); G.DrawLine(Pen, 28, 23, 28, 33); }
				break;
				case tIcon.Paste:
				G.DrawLines(Pen, [new(17, 12), new(11, 12), new(11, 39), new(37, 39), new(37, 12), new(31, 12)]);
				G.DrawRectangle(Pen, 18, 8, 12, 8);
				G.DrawLine(Pen, 18, 24, 30, 24);
				G.DrawLine(Pen, 18, 31, 30, 31);
				break;
				case tIcon.Delete:
				G.DrawLine(Pen, 10, 14, 38, 14);
				G.DrawRectangle(Pen, 19, 8, 10, 6);
				G.DrawLines(Pen, [new(14, 18), new(16, 39), new(32, 39), new(34, 18)]);
				G.DrawLine(Pen, 22, 20, 22, 33);
				G.DrawLine(Pen, 27, 20, 27, 33);
				break;
				case tIcon.Reset:
				G.DrawArc(Pen, 11, 11, 27, 27, 220, 305);
				G.DrawLines(Pen, [new(10, 8), new(10, 20), new(22, 20)]);
				break;
				case tIcon.Layers:
				G.DrawPolygon(Pen, [new(24, 8), new(40, 17), new(24, 26), new(8, 17)]);
				G.DrawLines(Pen, [new(8, 25), new(24, 34), new(40, 25)]);
				G.DrawLines(Pen, [new(8, 33), new(24, 42), new(40, 33)]);
				break;
				case tIcon.Rectangle: G.DrawRectangle(Pen, 10, 12, 28, 24);
				break;
				case tIcon.Ellipse: G.DrawEllipse(Pen, 9, 13, 30, 23);
				break;
				case tIcon.Line: G.DrawLine(Pen, 11, 37, 37, 11);
				G.DrawRectangle(Pen, 8, 34, 6, 6);
				G.DrawRectangle(Pen, 34, 8, 6, 6);
				break;
				case tIcon.Fill:
				G.DrawPolygon(Pen, [new(12, 12), new(29, 12), new(29, 29), new(12, 29)]);
				G.DrawLine(Pen, 9, 9, 33, 33);
				G.DrawLine(Pen, 10, 39, 38, 39);
				G.DrawLine(Pen, 35, 24, 35, 33);
				break;
				case tIcon.Hand:
				G.DrawLines(Pen, [new(12, 28), new(12, 18), new(17, 18), new(17, 8), new(22, 8), new(22, 22), new(22, 6), new(27, 6), new(27, 22), new(27, 10), new(32, 10), new(32, 24), new(32, 15), new(37, 15), new(37, 31), new(31, 40), new(18, 40), new(8, 29), new(8, 25), new(12, 25)]);
				break;
				case tIcon.Orbit:
				G.DrawEllipse(Pen, 15, 15, 18, 18);
				G.DrawArc(Pen, 5, 10, 38, 28, 30, 280);
				G.DrawLines(Pen, [new(32, 5), new(39, 11), new(31, 16)]);
				break;
				case tIcon.Height:
				G.DrawLine(Pen, 24, 7, 24, 40);
				G.DrawLines(Pen, [new(16, 15), new(24, 7), new(32, 15)]);
				G.DrawLines(Pen, [new(16, 32), new(24, 40), new(32, 32)]);
				G.DrawLine(Pen, 7, 24, 14, 24);
				G.DrawLine(Pen, 34, 24, 41, 24);
				break;
				case tIcon.Tilt:
				G.DrawRectangle(Pen, 9, 23, 16, 16);
				G.DrawArc(Pen, 12, 6, 28, 28, 190, 230);
				G.DrawLines(Pen, [new(33, 24), new(41, 26), new(40, 17)]);
				break;
				case tIcon.Square:
				G.DrawRectangle(Pen, 11, 11, 26, 26);
				G.DrawLine(Pen, 19, 7, 29, 7);
				G.DrawLine(Pen, 7, 19, 7, 29);
				break;
				default: Cell.Dispose();
				throw new ArgumentOutOfRangeException(nameof(aIcon));
			}
			
			return Cell;
		}

		private void Load()
		{
			if (Image != null) { return; }
			var Directory = Path.Combine(AppContext.BaseDirectory, "UI");
			var Metadata = Path.Combine(Directory, "EditorIcons.jni");
			var Fields = mJNI.ParseTree(mJNI.ToLines(File.ReadAllText(Metadata)), Metadata);
			TileSize = tInt32.Parse(mJNI.ToText(Fields["tileSize"].Lines), CultureInfo.InvariantCulture);
			Columns = tInt32.Parse(mJNI.ToText(Fields["columns"].Lines), CultureInfo.InvariantCulture);
			if (TileSize != 48 || Columns < 1) { throw new InvalidDataException("Invalid icon grid."); }
			var Icons = mJNI.ParseTree(Fields["icons"].Lines, Metadata);
			using var Stream = new MemoryStream(File.ReadAllBytes(Path.Combine(Directory, "EditorIcons.png")));
			using var Source = new Bitmap(Stream);
			
			foreach (var Icon in Enum.GetValues<tIcon>())
			{
				if (Icon > tIcon.Check) { continue; }
				var Index = tInt32.Parse(mJNI.ToText(Icons[Icon.ToString()].Lines), CultureInfo.InvariantCulture);
				
				if (Index < 0 || (Index / Columns + 1) * TileSize > Source.Height || Source.Width != Columns * TileSize)
				{
					throw new InvalidDataException("Icon is outside the PNG map: " + Icon);
				}
				
				Indices[Icon] = Index;
			}
			
			Image = Source.Clone(new(0, 0, Source.Width, Source.Height), PixelFormat.Format32bppArgb);
		}

		public void Dispose()
		{
			foreach (var Texture in Textures.Values) { SDL.DestroyTexture(Texture); }
			Textures.Clear();
			Image?.Dispose();
			Image = null;
		}
	}
}