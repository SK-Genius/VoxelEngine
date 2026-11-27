using System;
using System.Drawing;
using System.Windows.Forms;

internal sealed class mVoxelBugReportForm : Form
{
	private readonly mVoxelBugReports.tCapture Snapshot;
	private readonly tText Root;
	internal readonly mVoxelBugReportCanvas Canvas;
	internal readonly TextBox Comment = new() { Multiline = true, AcceptsReturn = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, AccessibleName = "Bug report comment" };
	internal readonly ToolStripTextBox Annotation = new() { Text = "Here", Width = 130, AccessibleName = "Annotation text" };
	private readonly ToolStripStatusLabel Status = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
	private readonly ToolStripButton Undo = new("Undo") { ToolTipText = "Undo annotation / crop (Ctrl+Z)" };
	private readonly ToolStripButton Redo = new("Redo") { ToolTipText = "Redo annotation / crop (Ctrl+Y)" };
	internal tText? SavedDirectory;
	internal tText StatusText => Status.Text ?? "";
	internal tBool WithoutActivationForValidation;
	protected override tBool ShowWithoutActivation => WithoutActivationForValidation || base.ShowWithoutActivation;

	internal mVoxelBugReportForm(mVoxelBugReports.tCapture aSnapshot, tText aRoot)
	{
		Snapshot = aSnapshot;
		Root = aRoot;
		Text = "Bug report - Crop, annotate, and comment";
		StartPosition = FormStartPosition.CenterParent;
		ClientSize = new(1120, 820);
		MinimumSize = new(820, 620);
		AutoScaleMode = AutoScaleMode.Dpi;
		Font = new("Segoe UI", 10);
		KeyPreview = true;
		Canvas = new(new(aSnapshot.Screenshot));
		Canvas.Changed = UpdateStatus;
		var Layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new(10) };
		Layout.RowStyles.Add(new(SizeType.AutoSize));
		Layout.RowStyles.Add(new(SizeType.Percent, 100));
		Layout.RowStyles.Add(new(SizeType.Absolute, 24));
		Layout.RowStyles.Add(new(SizeType.Absolute, 105));
		Layout.RowStyles.Add(new(SizeType.Absolute, 42));
		var Toolbar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Stretch = true, Dock = DockStyle.Fill, AccessibleName = "Screenshot tools" };
		
		foreach (var (Tool, Label) in new[] { (mVoxelBugReportCanvas.tTool.Crop, "Crop"), (mVoxelBugReportCanvas.tTool.Pen, "Pencil"), (mVoxelBugReportCanvas.tTool.Rectangle, "Rectangle"), (mVoxelBugReportCanvas.tTool.Arrow, "Arrow"), (mVoxelBugReportCanvas.tTool.Text, "Text") })
		{
			var Button = new ToolStripButton(Label) { Tag = Tool, Checked = Tool == Canvas.Tool, CheckOnClick = false };
			
			Button.Click += (_, _) =>
			{
				Canvas.CancelGesture();
				Canvas.Tool = Tool;
				foreach (ToolStripItem Item in Toolbar.Items) { if (Item is ToolStripButton Choice && Choice.Tag is mVoxelBugReportCanvas.tTool Kind) { Choice.Checked = Kind == Tool; } }
				Canvas.Focus();
				UpdateStatus();
			};
			
			Toolbar.Items.Add(Button);
		}
		
		Toolbar.Items.Add(new ToolStripSeparator());
		var Colors = new ToolStripDropDownButton("Color") { ForeColor = Canvas.Ink };
		
		foreach (var (Name, Ink) in new[] { ("Red", Color.FromArgb(235, 56, 56)), ("Yellow", Color.Gold), ("Blue", Color.DeepSkyBlue), ("Green", Color.LimeGreen), ("White", Color.White), ("Black", Color.Black) })
		{
			var Choice = new ToolStripMenuItem(Name);
			Choice.Click += (_, _) => { Canvas.Ink = Ink;Colors.ForeColor = Ink; };
			Colors.DropDownItems.Add(Choice);
		}
		
		Toolbar.Items.Add(Colors);
		var Thickness = new ToolStripComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AutoSize = false, Width = 75, AccessibleName = "Stroke width" };
		Thickness.Items.AddRange(["2 px", "4 px", "7 px"]);
		Thickness.SelectedIndex = 1;
		Thickness.SelectedIndexChanged += (_, _) => Canvas.Stroke = new[] { 2, 4, 7 }[Thickness.SelectedIndex];
		Toolbar.Items.Add(Thickness);
		Annotation.TextChanged += (_, _) => Canvas.Label = Annotation.Text;
		Toolbar.Items.Add(Annotation);
		Toolbar.Items.Add(new ToolStripSeparator());
		Toolbar.Items.Add(Undo);
		Toolbar.Items.Add(Redo);
		Undo.Click += (_, _) => { Canvas.CancelGesture();Canvas.Document.Undo();Canvas.Invalidate();UpdateStatus(); };
		Redo.Click += (_, _) => { Canvas.CancelGesture();Canvas.Document.Redo();Canvas.Invalidate();UpdateStatus(); };
		var Reset = new ToolStripButton("Reset");
		Reset.Click += (_, _) => { Canvas.CancelGesture();Canvas.Document.Reset();Canvas.Invalidate();UpdateStatus(); };
		Toolbar.Items.Add(Reset);
		Layout.Controls.Add(Toolbar, 0, 0);
		Layout.Controls.Add(Canvas, 0, 1);
		Layout.Controls.Add(new Label { Text = "Comment - What happened, and what was expected?", AutoSize = true, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, 2);
		Layout.Controls.Add(Comment, 0, 3);
		var Footer = new TableLayoutPanel { ColumnCount = 3, RowCount = 1, Dock = DockStyle.Fill, Padding = new(0, 6, 0, 0) };
		Footer.ColumnStyles.Add(new(SizeType.Percent, 100));
		Footer.ColumnStyles.Add(new(SizeType.Absolute, 175));
		Footer.ColumnStyles.Add(new(SizeType.Absolute, 100));
		Footer.Controls.Add(new Label { Text = "Save location: " + aRoot, AutoEllipsis = true, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, 0);
		var Save = new Button { Text = "Save report", Dock = DockStyle.Fill, AccessibleName = "Save report" };
		Save.Click += (_, _) => SaveReport();
		Footer.Controls.Add(Save, 1, 0);
		var Cancel = new Button { Text = "Cancel", Dock = DockStyle.Fill, DialogResult = DialogResult.Cancel };
		Footer.Controls.Add(Cancel, 2, 0);
		CancelButton = Cancel;
		Layout.Controls.Add(Footer, 0, 4);
		Controls.Add(Layout);
		var Bar = new StatusStrip();
		Bar.Items.Add(Status);
		Controls.Add(Bar);
		UpdateStatus();
	}

	private void UpdateStatus()
	{
		Undo.Enabled = Canvas.Document.CanUndo;
		Redo.Enabled = Canvas.Document.CanRedo;
		Status.ForeColor = SystemColors.ControlText;
		Status.Text = $"{Canvas.Document.Crop.Width} × {Canvas.Document.Crop.Height} px · {Canvas.Document.Marks.Count} annotations · Crop: drag an area · Text: click the image · Esc cancels";
	}

	internal tBool SaveReport()
	{
		Canvas.CancelGesture();
		
		try
		{
			SavedDirectory = mVoxelBugReports.Save(Snapshot, Canvas.Document, Comment.Text, Root);
			DialogResult = DialogResult.OK;
			Close();
			return true;
		}
		catch (Exception Error)
		{
			Status.ForeColor = Color.DarkRed;
			Status.Text = "Save failed: " + Error.Message;
			return false;
		}
	}

	internal tBool Shortcut(Keys aKeys)
	{
		if (aKeys == Keys.Escape)
		{
			if (!Canvas.CancelGesture()) { DialogResult = DialogResult.Cancel;Close(); }
			return true;
		}
		
		if (aKeys == (Keys.Control | Keys.S)) { SaveReport();return true; }
		
		if (!Comment.ContainsFocus && ActiveControl != Comment && !Annotation.TextBox.ContainsFocus)
		{
			if (aKeys == (Keys.Control | Keys.Z)) { Undo.PerformClick();return true; }
			if (aKeys == (Keys.Control | Keys.Y) || aKeys == (Keys.Control | Keys.Shift | Keys.Z)) { Redo.PerformClick();return true; }
		}
		
		return false;
	}

	protected override tBool ProcessCmdKey(ref Message aMessage, Keys aKeys) => Shortcut(aKeys) || base.ProcessCmdKey(ref aMessage, aKeys);
}