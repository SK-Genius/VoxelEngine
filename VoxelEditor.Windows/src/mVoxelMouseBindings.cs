using System;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mVoxelEditorWin;
using static mVoxelToolCatalog;

internal static class mVoxelMouseBindings
{
	// Tool configuration belongs to a button. A gesture temporarily installs it
	// into the existing editor commands and restores the configuration being edited.
	internal sealed record tBinding(tTool Tool, mVoxelMouseTools.tMode Mode, mVoxelEditor.tEditMode EditMode, mVoxelSelection.tTool Selection, tBool Place);

	internal sealed class tProfile(tTool Default)
	{
		internal readonly tBinding?[] Bindings = [Create(Default), null, null];
		internal tNat8 SelectedButton = 1;
	}
	internal sealed class tProfiles
	{
		internal readonly tProfile Voxel = new(tTool.Build);
		internal readonly tProfile Scene = new(tTool.SelectObjects);
		internal readonly tProfile Mesh = new(tTool.TransformMesh);
		internal tProfile Profile(tContext Context) => Context switch { tContext.Voxel => Voxel, tContext.Scene => Scene, _ => Mesh };
	}

	internal static tBinding Create(tTool Tool) => new(
		Tool,
		Tool is tTool.Build or tTool.Paint or tTool.Erase or tTool.Pick or tTool.Selection or tTool.TransformSelection or tTool.SelectObjects or tTool.TransformMesh ? mVoxelMouseTools.tMode.Edit : Enum.Parse<mVoxelMouseTools.tMode>(Tool.ToString()),
		Tool is tTool.Build or tTool.Paint or tTool.Erase or tTool.Pick ? Enum.Parse<mVoxelEditor.tEditMode>(Tool.ToString()) : mVoxelEditor.tEditMode.Build,
		Tool == tTool.Selection ? mVoxelSelection.tTool.Select : Tool == tTool.TransformSelection ? mVoxelSelection.tTool.Transform : mVoxelSelection.tTool.None,
		Tool == tTool.Place
	);

	internal static void LoadDefaults(tWindowState S)
	{
		var Profile = S.Settings.MouseBindings.Profile(Context(S));
		Array.Copy(Profile.Bindings, S.MouseTools.Bindings, 3);
		S.MouseTools.SelectedButton = Profile.SelectedButton;
		if (S.MouseTools.Bindings[Profile.SelectedButton - 1] is { } Binding) { Apply(S, Binding); }
		S.MouseTools.ObservedBinding = Capture(S);
	}

	private static void Remember(tWindowState S, tNat8 Button)
	{
		var Profile = S.Settings.MouseBindings.Profile(Context(S));
		Profile.Bindings[Button - 1] = S.MouseTools.Bindings[Button - 1];
		Profile.SelectedButton = S.MouseTools.SelectedButton;
	}

	private static tBinding Capture(tWindowState S) => new(Current(S), S.MouseTools.Mode, S.Editor.EditMode, S.Selection.Tool, S.Scene?.PlaceMode ?? false);
	private static void Apply(tWindowState S, tBinding Binding)
	{
		S.MouseTools.Mode = Binding.Mode;
		S.Editor.EditMode = Binding.EditMode;
		S.Selection.Tool = Binding.Selection;
		if (S.Scene is { } Scene) { Scene.PlaceMode = Binding.Place; }
	}

	internal static void Sync(tWindowState S)
	{
		if (S.Pointer.ToolsBefore != null) { return; }
		var Binding = Capture(S);
		if (S.MouseTools.ObservedBinding == Binding) { return; }
		S.MouseTools.ObservedBinding = Binding;
		S.MouseTools.Bindings[S.MouseTools.SelectedButton - 1] = Binding;
		Remember(S, S.MouseTools.SelectedButton);
	}

	internal static void Assign(tWindowState S, tTool Tool, tNat8 Button)
	{
		if (Button is < 1 or > 3 || !Enabled(S, Tool)) { return; }
		mVoxelPointer.Cancel(S);
		S.Chrome.ToolPress = null;
		Sync(S);
		Select(S, Tool);
		S.MouseTools.SelectedButton = Button;
		S.ClearTextFocus = true;
		S.MouseTools.Bindings[Button - 1] = S.MouseTools.ObservedBinding = Capture(S);
		Remember(S, Button);
		mVoxelSettings.Save(S);
	}

	internal static tBool Begin(tWindowState S, tNat8 Button)
	{
		if (Button is < 1 or > 3) { return false; }
		Sync(S);
		if (S.MouseTools.Bindings[Button - 1] is not { } Binding || !Enabled(S, Binding.Tool)) { return false; }
		S.Pointer.ToolsBefore = Capture(S);
		S.Pointer.Button = Button;
		Apply(S, Binding);
		return true;
	}

	internal static void End(tWindowState S)
	{
		if (S.Pointer.ToolsBefore is not { } Before) { return; }
		S.MouseTools.Bindings[S.Pointer.Button - 1] = Capture(S);
		Remember(S, S.Pointer.Button);
		if (S.Pointer.Button != S.MouseTools.SelectedButton) { Apply(S, Before); }
		S.Pointer.ToolsBefore = null;
	}

	internal static void Register(mRef.tRef<tUIPanel> Panel, tWindowState S, tText Id, tTool Tool)
	{
		S.Chrome.ToolButtons[Panel.RequireOpenPanel().ResolveUIId(new(Id))] = Tool;
	}

	// SDL carries all three buttons. ImGUI buttons supply left clicks and keyboard
	// activation, while secondary clicks use the same visible, clipped tile bounds.
	internal static tBool Event(tWindowState S, mUIContext.tUIContext Context, SDL.Event E)
	{
		if ((SDL.EventType)E.Type is not (SDL.EventType.MouseButtonDown or SDL.EventType.MouseButtonUp) || E.Button.Button is not (2 or 3)) { return false; }
		SDL.RenderCoordinatesFromWindow(Context.Renderer, E.Button.X, E.Button.Y, out var X, out var Y);
		var Hit = S.Chrome.ToolButtons.Keys.FirstOrDefault(Id => Context.State.ElementRectsPrev.TryGetValue(Id, out var Rect) && Rect.Contains((X, Y)) && new[] { "editor", "tool-shortcuts" }.Any(Parent => Context.State.ElementRectsPrev.TryGetValue(new(Parent), out var Bounds) && Bounds.Contains((X, Y))));
		
		if ((SDL.EventType)E.Type == SDL.EventType.MouseButtonDown)
		{
			if (Hit == default) { return false; }
			mVoxelPointer.Cancel(S);
			S.Chrome.ToolPress = Hit;
			S.Chrome.ToolButton = E.Button.Button;
			return true;
		}
		
		if (S.Chrome.ToolPress is not { } Press || S.Chrome.ToolButton != E.Button.Button) { return false; }
		S.Chrome.ToolPress = null;
		if (Hit == Press && S.Chrome.ToolButtons.TryGetValue(Press, out var Tool)) { Assign(S, Tool, E.Button.Button); }
		return true;
	}

	internal static void DrawStatus(mRef.tRef<tUIPanel> Row, tWindowState S)
	{
		Sync(S);
		
		for (tNat8 Button = 1; Button <= 3; Button++)
		{
			var Binding = S.MouseTools.Bindings[Button - 1];
			var Definition = Binding == null ? null : Get(Binding.Tool);
			var Id = Button switch { 1 => "mouse-left", 2 => "mouse-middle", _ => "mouse-right" };
			var Name = Button switch { 1 => "Left", 2 => "Middle", _ => "Right" };
			var Hint = Name + " mouse button | " + (Definition?.Name ?? "Unassigned") + " | Click a tool with this mouse button to assign it";
			
			if (mVoxelChrome.Button(Row, S, Id, Definition?.Icon ?? mVoxelIcons.tIcon.Add, Name + " mouse button", Hint, S.MouseTools.SelectedButton == Button, aEnabled: Binding != null, aBadge: Name[..1], aHeight: 28) && Binding != null)
			{
				mVoxelPointer.Cancel(S);
				S.MouseTools.SelectedButton = Button;
				Apply(S, Binding);
				Remember(S, Button);
			}
		}
	}
}