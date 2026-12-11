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
		ObjectProperties,
		References,
		Display,
		Lighting,
		Diagnostics,
		Shapes,
		Surface,
		SelectObject,
		PlaceObject,
		TransformSelection,
		TransformMesh,
		QuadView,
		Compact,
		Shortcut,
		Sphere,
		Box,
		Cylinder,
		Cone,
		MeshImport,
		Voxelize,
		Wireframe,
		Solid,
		Axis,
		Scale,
		Stop,
		Play,
		Pause,
		PreviousFrame,
		NextFrame,
		Timeline,
		OnionSkin,
		NewFrame,
		Rename,
		Tag,
		PlanePosition,
		Pivot,
		Stamp,
		Deselect,
		SelectAll,
		Depth,
		Union,
		Intersection,
		Transparency,
		LightAdd,
		Outline,
		Processor,
		Gpu,
		Lasso,
		PaintFace,
		PaintPlane,
		Minus,
		RotateLeft,
		RotateRight,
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
				default: DrawEditorIcon(G, Pen, aIcon);
				break;
			}
			
			return Cell;
		}

		private static void DrawEditorIcon(Graphics G, Pen Pen, tIcon Icon)
		{
			using var Dashed = new Pen(Pen.Color, Pen.Width) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash };
			void Line(params (tInt32 X, tInt32 Y)[] Points) => G.DrawLines(Pen, Array.ConvertAll(Points, P => new Point(P.X, P.Y)));
			void Poly(params (tInt32 X, tInt32 Y)[] Points) => G.DrawPolygon(Pen, Array.ConvertAll(Points, P => new Point(P.X, P.Y)));
			void Rect(tInt32 X, tInt32 Y, tInt32 W, tInt32 H) => G.DrawRectangle(Pen, X, Y, W, H);
			void Circle(tInt32 X, tInt32 Y, tInt32 D) => G.DrawEllipse(Pen, X, Y, D, D);
			
			void Cube(tInt32 X, tInt32 Y, tInt32 D)
			{
				var Half = D / 2;
				var Third = D / 3;
				Poly((X, Y + Third), (X + Half, Y), (X + D, Y + Third), (X + D, Y + D - Third), (X + Half, Y + D), (X, Y + D - Third));
				Line((X, Y + Third), (X + Half, Y + 2 * Third), (X + D, Y + Third));
				Line((X + Half, Y + 2 * Third), (X + Half, Y + D));
			}

			switch (Icon)
			{
				case tIcon.ObjectProperties:
				Cube(9,8,25);
				Line((27,32),(41,32));
				Line((27,39),(41,39));
				break;
				case tIcon.References:
				Rect(7,9,23,23);
				Line((30,17),(39,17),(39,40),(16,40),(16,32));
				Line((13,21),(24,21));
				break;
				case tIcon.Display:
				Rect(6,9,36,25);
				Line((24,34),(24,41));
				Line((15,41),(33,41));
				break;
				case tIcon.Lighting:
				Circle(17,17,14);
				Line((24,5),(24,11));
				Line((24,37),(24,43));
				Line((5,24),(11,24));
				Line((37,24),(43,24));
				Line((10,10),(14,14));
				Line((34,34),(38,38));
				Line((10,38),(14,34));
				Line((34,14),(38,10));
				break;
				case tIcon.Diagnostics:
				Line((5,33),(12,33),(18,13),(24,39),(30,24),(43,24));
				break;
				case tIcon.Shapes:
				Circle(6,7,17);
				Poly((33,8),(43,25),(24,25));
				Rect(14,29,18,13);
				break;
				case tIcon.Surface:
				Poly((7,18),(24,8),(41,18),(24,28));
				Line((7,18),(7,30),(24,40),(41,30),(41,18));
				Line((24,28),(24,40));
				Line((14,17),(24,12),(34,17));
				break;
				case tIcon.SelectObject:
				Cube(12,9,24);
				Line((6,16),(6,7),(15,7));
				Line((42,16),(42,7),(34,7));
				Line((6,32),(6,41),(15,41));
				Line((42,32),(42,41),(34,41));
				break;
				case tIcon.PlaceObject:
				Cube(13,5,22);
				Line((24,28),(24,38));
				Line((19,34),(24,39),(29,34));
				Line((7,43),(41,43));
				break;
				case tIcon.TransformSelection:
				G.DrawRectangle(Dashed, 11, 11, 26, 26);
				Rect(7,7,8,8);
				Rect(33,7,8,8);
				Rect(7,33,8,8);
				Rect(33,33,8,8);
				Line((18,30),(30,18));
				break;
				case tIcon.TransformMesh:
				Poly((24,6),(41,36),(9,36));
				Line((24,6),(23,28),(9,36));
				Line((23,28),(41,36));
				Rect(21,3,6,6);
				Rect(6,33,6,6);
				Rect(38,33,6,6);
				break;
				case tIcon.QuadView:
				Rect(6,7,36,34);
				Line((24,7),(24,41));
				Line((6,24),(42,24));
				break;
				case tIcon.Compact:
				Rect(5,9,38,30);
				Line((14,9),(14,39));
				Line((34,9),(34,39));
				Line((21,19),(17,24),(21,29));
				Line((27,19),(31,24),(27,29));
				break;
				case tIcon.Shortcut:
				Rect(5,11,38,26);
				foreach (var X in new[] { 12, 20, 28, 36 }) { Line((X,18),(X,20)); } Line((14,29),(34,29));
				break;
				case tIcon.Sphere:
				Circle(8,8,32);
				G.DrawEllipse(Pen, 18, 8, 12, 32);
				G.DrawEllipse(Pen, 8, 18, 32, 12);
				break;
				case tIcon.Box:
				Cube(7,6,34);
				break;
				case tIcon.Cylinder:
				G.DrawEllipse(Pen, 10, 7, 28, 13);
				Line((10,13),(10,34));
				Line((38,13),(38,34));
				G.DrawArc(Pen, 10, 27, 28, 14, 0, 180);
				break;
				case tIcon.Cone:
				G.DrawEllipse(Pen, 8, 29, 32, 13);
				Line((8,35),(24,6),(40,35));
				break;
				case tIcon.MeshImport:
				Poly((24,7),(42,34),(6,34));
				Line((24,7),(24,19));
				Line((24,28),(24,42));
				Line((19,37),(24,42),(29,37));
				break;
				case tIcon.Voxelize:
				Rect(7,7,14,14);
				Rect(25,7,14,14);
				Rect(7,25,14,14);
				Rect(27,27,10,10);
				break;
				case tIcon.Wireframe:
				Poly((24,6),(42,36),(6,36));
				Line((24,6),(24,24),(6,36));
				Line((24,24),(42,36));
				break;
				case tIcon.Solid:
				G.FillPolygon(Pen.Brush, new Point[] { new(24,7), new(41,39), new(7,39) });
				break;
				case tIcon.Axis:
				Line((12,36),(12,8));
				Line((7,13),(12,8),(17,13));
				Line((12,36),(41,36));
				Line((36,31),(41,36),(36,41));
				Line((12,36),(30,18));
				Line((23,18),(30,18),(30,25));
				break;
				case tIcon.Scale:
				Rect(8,27,13,13);
				Line((22,8),(40,8),(40,26));
				Line((24,24),(40,8));
				break;
				case tIcon.Stop:
				G.FillRectangle(Pen.Brush, 12, 12, 24, 24);
				break;
				case tIcon.Play:
				G.FillPolygon(Pen.Brush, new Point[] { new(14,8), new(40,24), new(14,40) });
				break;
				case tIcon.Pause:
				G.FillRectangle(Pen.Brush, 13, 9, 7, 30);
				G.FillRectangle(Pen.Brush, 28, 9, 7, 30);
				break;
				case tIcon.PreviousFrame:
				Line((11,9),(11,39));
				Poly((37,9),(16,24),(37,39));
				break;
				case tIcon.NextFrame:
				Line((37,9),(37,39));
				Poly((11,9),(32,24),(11,39));
				break;
				case tIcon.Timeline:
				Rect(5,10,38,28);
				Line((5,17),(43,17));
				Line((5,31),(43,31));
				Line((17,17),(17,31));
				Line((31,17),(31,31));
				break;
				case tIcon.OnionSkin:
				G.DrawEllipse(Dashed, 6, 9, 22, 30);
				G.DrawEllipse(Pen, 20, 9, 22, 30);
				break;
				case tIcon.NewFrame:
				Rect(6,9,32,28);
				Line((12,9),(12,37));
				Line((25,16),(25,30));
				Line((18,23),(32,23));
				break;
				case tIcon.Rename:
				Line((21,9),(9,9),(9,39),(38,39),(38,27));
				Poly((18,31),(20,23),(34,9),(41,16),(27,30));
				break;
				case tIcon.Tag:
				Poly((6,11),(23,11),(42,30),(30,42),(6,19));
				Circle(11,14,4);
				break;
				case tIcon.PlanePosition:
				Poly((5,27),(24,16),(43,27),(24,38));
				Line((24,7),(24,23));
				Line((18,17),(24,23),(30,17));
				break;
				case tIcon.Pivot:
				Circle(12,12,24);
				Line((24,5),(24,17));
				Line((24,31),(24,43));
				Line((5,24),(17,24));
				Line((31,24),(43,24));
				break;
				case tIcon.Stamp:
				Line((12,29),(36,29),(36,22),(29,20),(29,9),(19,9),(19,20),(12,22),(12,29));
				Rect(8,34,32,6);
				break;
				case tIcon.Deselect:
				G.DrawRectangle(Dashed, 8, 8, 31, 31);
				Line((16,24),(31,24));
				break;
				case tIcon.SelectAll:
				G.DrawRectangle(Dashed, 6, 6, 36, 36);
				Rect(12,12,24,24);
				break;
				case tIcon.Depth:
				Line((8,17),(24,8),(40,17),(24,26),(8,17));
				G.DrawLines(Dashed, [new(8,26),new(24,35),new(40,26)]);
				break;
				case tIcon.Union:
				Circle(6,12,24);
				Circle(18,12,24);
				break;
				case tIcon.Intersection:
				G.DrawEllipse(Dashed, 6, 12, 24, 24);
				G.DrawEllipse(Dashed, 18, 12, 24, 24);
				G.DrawArc(Pen, 6, 12, 24, 24, -60, 120);
				G.DrawArc(Pen, 18, 12, 24, 24, 120, 120);
				break;
				case tIcon.Transparency:
				Rect(8,8,32,32);
				
				for (
					var Y = 0;
					Y < 4;
					Y++
				) {
					for (
						var X = Y % 2;
						X < 4;
						X += 2
					) { G.FillRectangle(Pen.Brush, 8 + X * 8, 8 + Y * 8, 8, 8); }
				}
				
				break;
				case tIcon.LightAdd:
				Circle(7,8,18);
				Line((16,3),(16,5));
				Line((16,29),(16,32));
				Line((2,17),(4,17));
				Line((28,17),(31,17));
				Line((34,24),(34,42));
				Line((25,33),(43,33));
				break;
				case tIcon.Outline:
				Poly((11,9),(34,9),(41,20),(35,38),(12,38),(7,22));
				Line((16,15),(30,15),(34,22));
				break;
				case tIcon.Processor:
				Rect(11,11,26,26);
				Rect(18,18,12,12);
				
				foreach (var N in new[] { 15, 24, 33 }) {
					Line((N,5),(N,11));
					Line((N,37),(N,43));
					Line((5,N),(11,N));
					Line((37,N),(43,N));
				}
				
				break;
				case tIcon.Gpu:
				Rect(5,12,36,23);
				Circle(12,16,15);
				Line((31,19),(36,19));
				Line((31,27),(36,27));
				Line((11,35),(11,40),(32,40),(32,35));
				break;
				case tIcon.Minus:
				Line((10, 24), (38, 24));
				break;
				case tIcon.RotateLeft:
				G.DrawArc(Pen, 9, 9, 30, 30, -135, 285);
				Line((7, 7), (7, 17), (17, 17));
				break;
				case tIcon.RotateRight:
				G.DrawArc(Pen, 9, 9, 30, 30, 30, 285);
				Line((31, 17), (41, 17), (41, 7));
				break;
				case tIcon.PaintFace:
				Poly((7, 16), (21, 8), (35, 16), (21, 24));
				Line((7, 16), (7, 28), (21, 36), (31, 30));
				Line((21, 24), (21, 36));
				Line((26, 22), (40, 14), (40, 27), (26, 35), (26, 22));
				Line((30, 25), (36, 21));
				Line((30, 30), (36, 26));
				break;
				case tIcon.PaintPlane:
				Rect(8, 8, 32, 32);
				G.DrawRectangle(Dashed, 14, 14, 20, 20);
				G.FillRectangle(Pen.Brush, 20, 20, 8, 8);
				break;
				case tIcon.Lasso:
				G.DrawBezier(Pen, new(13,29), new(-4,16), new(20,3), new(35,12));
				G.DrawBezier(Pen, new(35,12), new(53,26), new(24,36), new(13,29));
				G.DrawBezier(Pen, new(13,29), new(7,22), new(5,40), new(17,42));
				break;
				default: throw new ArgumentOutOfRangeException(nameof(Icon));
			}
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