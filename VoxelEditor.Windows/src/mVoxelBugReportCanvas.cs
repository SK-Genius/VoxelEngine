using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

internal sealed class mVoxelBugReportCanvas : Control
{
	internal enum tTool { Crop, Pen, Rectangle, Arrow, Text }
	internal sealed record tMark(tText Tool, tInt32 Argb, tReal32 Width, PointF[] Points, tText Text);
	private sealed record tEdit(Rectangle Crop, tMark[] Marks);

	internal sealed class tDocument
	{
		internal readonly Bitmap Original;
		internal Rectangle Crop;
		internal readonly List<tMark> Marks = new();
		private readonly Stack<tEdit> UndoStack = new();
		private readonly Stack<tEdit> RedoStack = new();
		internal tBool CanUndo => UndoStack.Count > 0;
		internal tBool CanRedo => RedoStack.Count > 0;
		internal tDocument(Bitmap aOriginal) { Original = aOriginal;Crop = new(Point.Empty, aOriginal.Size); }
		private tEdit Snapshot() => new(Crop, Marks.ToArray());
		private void Remember() { UndoStack.Push(Snapshot());RedoStack.Clear(); }
		private void Restore(tEdit aEdit) { Crop = aEdit.Crop;Marks.Clear();Marks.AddRange(aEdit.Marks); }
		internal void Add(tMark aMark) { Remember();Marks.Add(aMark); }
		internal void SetCrop(Rectangle aCrop)
		{
			var Next = Rectangle.Intersect(new(Point.Empty, Original.Size), aCrop);
			if (Next.Width < 2 || Next.Height < 2 || Next == Crop) { return; }
			Remember();
			Crop = Next;
		}
		internal void Reset() { Remember();Crop = new(Point.Empty, Original.Size);Marks.Clear(); }
		internal void Undo() { if (UndoStack.TryPop(out var Edit)) { RedoStack.Push(Snapshot());Restore(Edit); } }
		internal void Redo() { if (RedoStack.TryPop(out var Edit)) { UndoStack.Push(Snapshot());Restore(Edit); } }
		internal Bitmap Export()
		{
			var Image = new Bitmap(Crop.Width, Crop.Height);
			using var Graphics = System.Drawing.Graphics.FromImage(Image);
			Graphics.DrawImage(Original, new Rectangle(0, 0, Crop.Width, Crop.Height), Crop, GraphicsUnit.Pixel);
			Graphics.TranslateTransform(-Crop.X, -Crop.Y);
			foreach (var Mark in Marks) { DrawMark(Graphics, Mark); }
			return Image;
		}
	}

	internal readonly tDocument Document;
	internal tTool Tool = tTool.Crop;
	internal Color Ink = Color.FromArgb(235, 56, 56);
	internal tReal32 Stroke = 4;
	internal tText Label = "Here";
	internal Action? Changed;
	private List<PointF>? Drag;
	internal mVoxelBugReportCanvas(tDocument aDocument)
	{
		Document = aDocument;
		DoubleBuffered = true;
		Dock = DockStyle.Fill;
		BackColor = Color.FromArgb(24, 30, 37);
		SetStyle(ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
		TabStop = true;
		Cursor = Cursors.Cross;
		AccessibleName = "Crop and annotate screenshot";
	}

	internal RectangleF ImageBounds
	{
		get
		{
			var Crop = Document.Crop;
			var Scale = Math.Min(Math.Max(1, ClientSize.Width - 24f) / Crop.Width, Math.Max(1, ClientSize.Height - 24f) / Crop.Height);
			return new((ClientSize.Width - Crop.Width * Scale) / 2, (ClientSize.Height - Crop.Height * Scale) / 2, Crop.Width * Scale, Crop.Height * Scale);
		}
	}

	private PointF ImagePoint(Point aPoint)
	{
		var Bounds = ImageBounds;
		var Crop = Document.Crop;
		
		return new(
			Math.Clamp(Crop.X + (aPoint.X - Bounds.X) * Crop.Width / Bounds.Width, Crop.Left, Crop.Right),
			Math.Clamp(Crop.Y + (aPoint.Y - Bounds.Y) * Crop.Height / Bounds.Height, Crop.Top, Crop.Bottom)
		);
	}

	private static Rectangle Rect(PointF aStart, PointF aEnd) => Rectangle.FromLTRB(
		(tInt32)MathF.Floor(Math.Min(aStart.X, aEnd.X)),
		(tInt32)MathF.Floor(Math.Min(aStart.Y, aEnd.Y)),
		(tInt32)MathF.Ceiling(Math.Max(aStart.X, aEnd.X)),
		(tInt32)MathF.Ceiling(Math.Max(aStart.Y, aEnd.Y))
	);

	internal tBool CancelGesture()
	{
		if (Drag == null) { return false; }
		Drag = null;
		Capture = false;
		Invalidate();
		return true;
	}

	internal void BeginGesture(Point aPoint, MouseButtons aButton)
	{
		if (aButton == MouseButtons.Right) { CancelGesture();return; }
		if (aButton != MouseButtons.Left || !ImageBounds.Contains(aPoint)) { return; }
		Focus();
		var P = ImagePoint(aPoint);
		
		if (Tool == tTool.Text)
		{
			if (!tText.IsNullOrWhiteSpace(Label)) { Document.Add(new(Tool.ToString(), Ink.ToArgb(), Stroke, [P], Label));Changed?.Invoke();Invalidate(); }
			return;
		}
		
		Drag = [P, P];
		Capture = true;
		Invalidate();
	}

	internal void MoveGesture(Point aPoint)
	{
		if (Drag == null) { return; }
		var P = ImagePoint(aPoint);
		
		if (Tool == tTool.Pen)
		{
			if (Math.Abs(P.X - Drag[^1].X) + Math.Abs(P.Y - Drag[^1].Y) >= .75 && Drag.Count < 20000) { Drag.Add(P); }
		}
		else { Drag[^1] = P; }
		
		Invalidate();
	}

	internal void EndGesture(Point aPoint)
	{
		if (Drag == null) { return; }
		MoveGesture(aPoint);
		var Points = Drag.ToArray();
		Drag = null;
		Capture = false;
		
		if (Tool == tTool.Crop) { Document.SetCrop(Rectangle.Intersect(Document.Crop, Rect(Points[0], Points[^1]))); }
		else if (Tool == tTool.Pen || Math.Abs(Points[^1].X - Points[0].X) + Math.Abs(Points[^1].Y - Points[0].Y) >= 2) { Document.Add(new(Tool.ToString(), Ink.ToArgb(), Stroke, Points, "")); }
		
		Changed?.Invoke();
		Invalidate();
	}

	protected override void OnMouseDown(MouseEventArgs aEvent) { base.OnMouseDown(aEvent);BeginGesture(aEvent.Location, aEvent.Button); }
	protected override void OnMouseMove(MouseEventArgs aEvent) { base.OnMouseMove(aEvent);MoveGesture(aEvent.Location); }
	protected override void OnMouseUp(MouseEventArgs aEvent) { base.OnMouseUp(aEvent);if (aEvent.Button == MouseButtons.Left) { EndGesture(aEvent.Location); } }

	protected override void OnPaint(PaintEventArgs aEvent)
	{
		base.OnPaint(aEvent);
		var Graphics = aEvent.Graphics;
		var Bounds = ImageBounds;
		var Crop = Document.Crop;
		Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
		Graphics.DrawImage(Document.Original, Bounds, Crop, GraphicsUnit.Pixel);
		var State = Graphics.Save();
		Graphics.TranslateTransform(Bounds.X, Bounds.Y);
		Graphics.ScaleTransform(Bounds.Width / Crop.Width, Bounds.Height / Crop.Height);
		Graphics.TranslateTransform(-Crop.X, -Crop.Y);
		Graphics.SetClip(Crop);
		foreach (var Mark in Document.Marks) { DrawMark(Graphics, Mark); }
		
		if (Drag is { } Points)
		{
			if (Tool == tTool.Crop)
			{
				using var Pen = new Pen(Color.Gold, 2 * Crop.Width / Bounds.Width) { DashStyle = DashStyle.Dash };
				Graphics.DrawRectangle(Pen, Rect(Points[0], Points[^1]));
			}
			else { DrawMark(Graphics, new(Tool.ToString(), Ink.ToArgb(), Stroke, Points.ToArray(), "")); }
		}
		
		Graphics.Restore(State);
	}

	private static void DrawMark(Graphics aGraphics, tMark aMark)
	{
		if (aMark.Points.Length == 0) { return; }
		aGraphics.SmoothingMode = SmoothingMode.AntiAlias;
		using var Pen = new Pen(Color.FromArgb(aMark.Argb), Math.Max(1, aMark.Width)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
		var Start = aMark.Points[0];
		var End = aMark.Points[^1];
		
		switch (aMark.Tool)
		{
			case nameof(tTool.Rectangle):aGraphics.DrawRectangle(Pen, Rect(Start, End));
			break;
			case nameof(tTool.Arrow):
			using (var Arrow = new AdjustableArrowCap(4, 6)) { Pen.CustomEndCap = Arrow;aGraphics.DrawLine(Pen, Start, End); }
			break;
			case nameof(tTool.Text):
			using (var Font = new Font("Segoe UI", Math.Max(16, aMark.Width * 5), FontStyle.Bold, GraphicsUnit.Pixel))
			using (var Brush = new SolidBrush(Color.FromArgb(aMark.Argb))) { aGraphics.DrawString(aMark.Text, Font, Brush, Start); }
			
			break;
			default:
			if (aMark.Points.Length >= 2 && aMark.Points.Any(a => a != Start)) { aGraphics.DrawLines(Pen, aMark.Points); }
			else { using var Brush = new SolidBrush(Pen.Color);aGraphics.FillEllipse(Brush, Start.X - aMark.Width / 2, Start.Y - aMark.Width / 2, aMark.Width, aMark.Width); }
			
			break;
		}
	}
}