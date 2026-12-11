using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mV3;
using static mVoxelEditorWin;
using static mVoxelRenderer;
using static mVoxelShapes;

internal static class mVoxelProcedural
{
	internal sealed class tDraft
	{
		internal required iShapePlugin Plugin;
		internal required tValues Values;
		internal required tColor[,,] Source;
		internal required tColor[,,] Preview;
		internal tV3 Min;
		internal tV3 Size;
		internal readonly Dictionary<tText, tText> Text = new();
		internal mVoxelShapeGizmo.tDrag? Drag;
		internal (tText Id, tValue Original)? FieldEdit;
		internal tText ColorField = "";
		internal tText Error = "";
	}
	internal sealed class tState
	{
		internal tDraft? Draft;
		internal tText DragId = "";
		internal (tReal32 X, tReal32 Y) Down;
		internal tBool Moved;
	}
	private static readonly Lazy<tRegistry> Plugins = new(() => { var R = new tRegistry(); R.Load(Path.Combine(AppContext.BaseDirectory, "plugin", "shapes")); return R; });
	internal static tRegistry Registry => Plugins.Value;
	internal static tBool Available(tWindowState S) => mVoxelEditorCommands.IsVoxelItem(S) && S.MeshImport == null;
	internal static void CancelDrag(tWindowState S) { S.Procedural.DragId = ""; }
	internal static void Create(tWindowState S, tText Id, tV3 Center)
	{
		if (!Available(S)) { return; }
		var Plugin = Registry.Plugins.FirstOrDefault(P => P.Descriptor.Id == Id);
		if (Plugin == null) { return; }
		mVoxelPointer.Cancel(S);
		Apply(S);
		mVoxelSelection.Release(S);
		if (S.Animation is { } Animation) { Animation.Playing = false; }
		var Edge = S.Editor.TargetBlock.GetLength(0);
		var Size = V3(Math.Min(16, Edge));
		var Min = mV3.Max(V3(-Edge / 2), mV3.Min(Center - Size / 2, V3(Edge - Edge / 2) - Size));
		S.Procedural.Draft = new() { Plugin = Plugin, Values = new(Plugin.Descriptor), Source = S.Editor.TargetBlock, Preview = S.Editor.TargetBlock, Min = Min, Size = Size };
		CancelDrag(S);
		Rebuild(S);
		if (!S.Settings.QuadView) { mVoxelQuadView.Toggle(S); }
		mVoxelPanels.Select(S, mVoxelPanels.tPanel.Shapes);
		mVoxelQuadView.FrameAll(S);
	}
	internal static void Rebuild(tWindowState S)
	{
		if (S.Procedural.Draft is not { } D) { return; }
		
		try
		{
			var Shape = Voxelize(D.Plugin, D.Values, D.Size);
			var Preview = (tColor[,,])D.Source.Clone();
			ShareCustomColors(D.Source, Preview);
			var Offset = D.Min + D.Source.GetSize() / 2;
			
			for (var Z = 0; Z < D.Size.Z; Z++)
			for (var Y = 0; Y < D.Size.Y; Y++)
			for (var X = 0; X < D.Size.X; X++)
			{
				if (!Shape[X, Y, Z].IsEmpty()) { Preview[X + Offset.X, Y + Offset.Y, Z + Offset.Z] = Shape[X, Y, Z]; }
			}
			
			D.Preview = Preview;
			D.Error = "";
		}
		catch (Exception Error) { D.Error = D.Plugin.Descriptor.Name + ": " + Error.GetBaseException().Message; }
	}
	internal static void Apply(tWindowState S)
	{
		if (S.Procedural.Draft is not { } D || D.Error.Length > 0) { return; }
		mVoxelShapeGizmo.End(S, true);
		mVoxelHistory.Begin(S);
		S.Editor.TargetBlock = D.Preview;
		S.Selection.Model = null;
		S.Procedural.Draft = null;
		mVoxelSelection.Changed(S);
		mVoxelHistory.Commit(S);
		mVoxelDocuments.Capture(S);
	}
	internal static void Cancel(tWindowState S)
	{
		CancelDrag(S);
		S.Procedural.Draft = null;
		mVoxelDocuments.Capture(S);
	}
	internal static void Draw(mRef.tRef<tUIPanel> P, tWindowState S)
	{
		P.AddText("PROCEDURAL SHAPES", T => T with { Color = new(80, 200, 255) });
		if (!Available(S)) { P.AddText("Open a voxel model to add shapes."); return; }
		
		P.AddListWrappedH(
			A => mVoxelTools.Row(A, 4),
			Row =>
			{
				foreach (var Plugin in Registry.Plugins)
				{
					var Id = Plugin.Descriptor.Id;
					
					var Icon = Id switch
					{
						"sphere" => mVoxelIcons.tIcon.Sphere,
						"box" => mVoxelIcons.tIcon.Box,
						"cylinder" => mVoxelIcons.tIcon.Cylinder,
						"cone" => mVoxelIcons.tIcon.Cone,
						_ => mVoxelIcons.tIcon.Shapes,
					};
					
					var Hint = Plugin.Descriptor.Name + " | " + Plugin.Descriptor.Description + " | Drag into a view or click";
					
					if (
						mVoxelChrome.Button(
							Row,
							S,
							"shape-item-" + Id,
							Icon,
							Plugin.Descriptor.Name,
							Hint,
							aActive: S.Procedural.Draft?.Plugin == Plugin,
							aCaption: Icon == mVoxelIcons.tIcon.Shapes ? Plugin.Descriptor.Name : ""
						)
					)
					{
						Create(S, Id, V3());
					}
				}
			}
		);
		
		foreach (var Error in Registry.Errors) { Text(P, Error); }
		if (S.Procedural.Draft is not { } D) { return; }
		if (D.FieldEdit is { } Edit && P.RequireOpenPanel().State.Focus != new tUIId("shape-value-" + Edit.Id)) { D.FieldEdit = null; }
		P.AddText(D.Plugin.Descriptor.Name, T => T with { Color = new(80, 200, 255) });
		
		P.AddListH(
			T => T with { MinSpacing = 6 },
			Row =>
			{
				if (mVoxelChrome.Button(Row, S, "shape-apply", mVoxelIcons.tIcon.Check, "Apply shape", "Apply shape | Enter", aCaption: "Apply shape", aEnabled: D.Error.Length == 0)) { Apply(S); }
				if (mVoxelChrome.Button(Row, S, "shape-cancel", mVoxelIcons.tIcon.Close, "Cancel shape", "Discard shape | Esc")) { Cancel(S); }
			}
		);
		
		if (S.Procedural.Draft == null) { return; }
		P.AddText($"Size: {D.Size.X} x {D.Size.Y} x {D.Size.Z}");
		
		foreach (var Param in D.Plugin.Descriptor.Parameters)
		{
			var Value = D.Values[Param.Id];
			var Id = (Param.Type == tParameterType.Integer ? "shape-value-" : "shape-param-") + Param.Id;
			S.Chrome.Hints[new(Id)] = Param.Description + " | Default: " + Format(Param, Param.Default);
			
			if (Param.Type == tParameterType.Flag)
			{
				if (mVoxelChrome.Button(P, S, Id, Value.Flag ? mVoxelIcons.tIcon.Solid : mVoxelIcons.tIcon.Wireframe, Param.Name, Param.Description, Value.Flag, aCaption: Param.Name)) { D.Values[Param.Id] = tValue.Bool(!Value.Flag); Rebuild(S); }
			}
			else if (Param.Type == tParameterType.Integer)
			{
				var Before = D.Text.GetValueOrDefault(Param.Id, Format(Param, Value));
				var Input = Before;
				P.AddText(Param.Name + $" ({Param.Minimum}–{Param.Maximum})");
				P.AddTextInput(new(Id), ref Input, Param.Name, T => T with { Length = 220 });
				if (P.RequireOpenPanel().State.Focus == new tUIId(Id) && D.FieldEdit?.Id != Param.Id) { D.FieldEdit = (Param.Id, Value); }
				D.Text[Param.Id] = Input;
				
				if (Input != Before)
				{
					if (tInt32.TryParse(Input, NumberStyles.Integer, CultureInfo.InvariantCulture, out var Number) && Number >= Param.Minimum && Number <= Param.Maximum) { D.Values[Param.Id] = tValue.Int(Number); Rebuild(S); }
					else { D.Error = Param.Name + $": enter {Param.Minimum} to {Param.Maximum}."; }
				}
			}
			else
			{
				var Options = Param.Choices!;
				
				var IsColor = Param.Id is "outside" or "inside";
				var Swatch = IsColor ? Palette(Value.Choice) : V3();
				var Label = Param.Name + ": " + (IsColor ? "#" + mVoxelLightingUI.Hex(Swatch) : Value.Choice);
				
				if (
					P.AddButton(
						new(Id),
						Label,
						A => !IsColor ? A : A with
						{
							BackgroundStyle = A.BackgroundStyle with { Color = new((tNat8)Swatch.X, (tNat8)Swatch.Y, (tNat8)Swatch.Z), HoverColor = new((tNat8)Swatch.X, (tNat8)Swatch.Y, (tNat8)Swatch.Z), ActiveColor = new((tNat8)Swatch.X, (tNat8)Swatch.Y, (tNat8)Swatch.Z) },
							TextStyle = Panel => Panel.GetStyle(() => mUIText.tStyle.Default) with { Color = Swatch.X * 299 + Swatch.Y * 587 + Swatch.Z * 114 > 140000 ? new(0, 0, 0) : new(255, 255, 255) },
						}
					)
				)
				{
					if (Param.Id is "outside" or "inside") { D.ColorField = D.ColorField == Param.Id ? "" : Param.Id; }
					else { D.Values[Param.Id] = tValue.Option(Options[(Array.IndexOf(Options, Value.Choice) + 1) % Options.Length]); Rebuild(S); }
				}
				
				if (D.ColorField == Param.Id && Param.Id is "outside" or "inside")
				{
					var Color = Palette(Value.Choice);
					mVoxelColorPicker.Draw(P, "shape-color-" + Param.Id, Color, C => { D.Values[Param.Id] = tValue.Option((1 + Math.Clamp((C.X + 31) / 63, 0, 4) * 25 + Math.Clamp((C.Y + 31) / 63, 0, 4) * 5 + Math.Clamp((C.Z + 31) / 63, 0, 4)).ToString(CultureInfo.InvariantCulture)); Rebuild(S); });
				}
			}
		}
		
		if (D.Error.Length > 0) { Text(P, D.Error); }
	}
	internal static void DiscardField(tWindowState S, tText Id)
	{
		if (S.Procedural.Draft is not { } D) { return; }
		if (D.FieldEdit is { } Edit && Edit.Id == Id) { D.Values[Id] = Edit.Original; }
		D.FieldEdit = null;
		D.Text.Remove(Id);
		Rebuild(S);
	}

	private static tV3 Palette(tText Value)
	{
		var N = tInt32.Parse(Value, CultureInfo.InvariantCulture) - 1;
		return V3(N / 25 * 63, N / 5 % 5 * 63, N % 5 * 63);
	}
	private static tText Format(tParameter P, tValue V) => P.Type switch { tParameterType.Integer => V.Number.ToString(CultureInfo.InvariantCulture), tParameterType.Flag => V.Flag.ToString(), _ => V.Choice };
	private static void Text(mRef.tRef<tUIPanel> P, tText Value)
	{
		while (Value.Length > 0)
		{
			var Length = Math.Min(30, Value.Length);
			if (Length < Value.Length && Value.LastIndexOf(' ', Length - 1, Length) is > 0 and var Break) { Length = Break; }
			P.AddText(Value[..Length]);
			Value = Value[Length..].TrimStart();
		}
	}
	internal static tBool Button(tWindowState S, mUIContext.tUIContext Context, SDL.MouseButtonEvent E, tBool Down, tBool Inside)
	{
		if (!Available(S) || E.Button != 1) { return false; }
		SDL.RenderCoordinatesFromWindow(Context.Renderer, E.X, E.Y, out var X, out var Y);
		
		if (Down)
		{
			if (S.Panels.Active != mVoxelPanels.tPanel.Shapes || S.Layout.Compact && !S.Layout.PanelExpanded || !Context.State.ElementRectsPrev.TryGetValue(new("document-panel"), out var Bounds) || !Bounds.Contains((X, Y))) { return false; }
			var Plugin = Registry.Plugins.FirstOrDefault(P => Context.State.ElementRectsPrev.TryGetValue(new("shape-item-" + P.Descriptor.Id), out var Rect) && Rect.Contains((X, Y)));
			if (Plugin == null) { return false; }
			mVoxelPointer.Cancel(S);
			S.Procedural.DragId = Plugin.Descriptor.Id;
			S.Procedural.Down = (X, Y);
			S.Procedural.Moved = false;
			return true;
		}
		
		if (S.Procedural.DragId.Length == 0) { return false; }
		var Id = S.Procedural.DragId;
		var Moved = S.Procedural.Moved;
		CancelDrag(S);
		if (Moved && Inside) { Create(S, Id, S.Editor.Pick(S.Editor.MousePos)); }
		return true;
	}
	internal static void Motion(tWindowState S, mUIContext.tUIContext Context, tReal32 X, tReal32 Y)
	{
		if (S.Procedural.DragId.Length == 0) { return; }
		SDL.RenderCoordinatesFromWindow(Context.Renderer, X, Y, out X, out Y);
		S.Procedural.Moved |= Math.Abs(X - S.Procedural.Down.X) + Math.Abs(Y - S.Procedural.Down.Y) > 4;
	}
}