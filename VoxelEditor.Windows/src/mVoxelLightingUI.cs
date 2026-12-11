using System;
using System.Globalization;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mV3;
using static mVoxelRenderer;

internal static class mVoxelLightingUI
{
	internal enum tField { None, Ambient, Directional }

	internal sealed class tPicker
	{
		internal tField Field;
		internal tText Text = "";
		internal tBool Invalid;
	}

	internal static tText Hex(tV3 aColor) => $"{aColor.X:X2}{aColor.Y:X2}{aColor.Z:X2}";

	internal static tBool TryColor(tText aText, out tV3 aColor)
	{
		var Text = aText.AsSpan().Trim();
		if (!Text.IsEmpty && Text[0] == '#') { Text = Text[1..]; }

		if (Text.Length == 6 && tInt32.TryParse(Text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var RGB))
		{
			aColor = V3(RGB >> 16, (RGB >> 8) & 255, RGB & 255);
			return true;
		}

		aColor = default;
		return false;
	}

	internal static void DrawGlobal(mRef.tRef<tUIPanel> aPanel, mVoxelEditorWin.tWindowState aState)
	{
		var Settings = aState.Settings;
		Draw(aPanel, aState, Settings.LightPicker, Settings.LightColors, Colors => Settings.LightColors = Colors);
		DrawViewport(aPanel, aState);
	}

	internal static void Draw(mRef.tRef<tUIPanel> aPanel, mVoxelEditorWin.tWindowState aState)
	{
		if (aState.Scene is { Data.Lighting: { } Lighting } Scene)
		{
			Draw(aPanel, aState, Scene.LightPicker, Lighting.Colors, Colors => mVoxelSceneEditor.SetLighting(aState, Lighting with { Colors = Colors }));
			DrawViewport(aPanel, aState);
		}
		else { DrawGlobal(aPanel, aState); }
	}

	private static void DrawViewport(mRef.tRef<tUIPanel> Panel, mVoxelEditorWin.tWindowState State)
	{
		var Settings = State.Settings;
		Draw(Panel, State, Settings.ViewPicker, new(Settings.BackgroundColor, Settings.GridColor), Colors => { Settings.BackgroundColor = Colors.Ambient; Settings.GridColor = Colors.Directional; }, true);
	}

	internal static tInt32 Packed(tV3 Color) => unchecked((tInt32)0xff000000) | (Color.X << 16) | (Color.Y << 8) | Color.Z;

	private static void Draw(mRef.tRef<tUIPanel> aPanel, mVoxelEditorWin.tWindowState aState, tPicker Picker, tLightColors aColors, Action<tLightColors> aApply, tBool Viewport = false)
	{
		var Colors = aColors;
		var Prefix = Viewport ? "viewport" : "lighting";
		var Default = Viewport ? new tLightColors(V3(255), V3(38, 54, 70)) : tLightColors.Default;
		DrawSwatch(tField.Ambient, Viewport ? "Background" : "Ambient", Colors.Ambient);
		DrawSwatch(tField.Directional, Viewport ? "Grid" : "Directional", Colors.Directional);

		if (Colors != Default && mVoxelChrome.Button(aPanel, aState, Prefix + "-reset", mVoxelIcons.tIcon.Reset, Viewport ? "Reset view colors" : "Reset light colors", "Restore the default colors"))
		{
			aApply(Default);
			Picker.Field = tField.None;
		}

		if (Picker.Field == tField.None) { return; }
		var Ambient = Picker.Field == tField.Ambient;
		var Color = Ambient ? Colors.Ambient : Colors.Directional;
		mVoxelColorPicker.Draw(aPanel, Prefix + "-color", Color, Set);

		var InputId = new tUIId(Prefix + "-hex");
		aPanel.AddTextInput(InputId, ref Picker.Text, "Hex color", a => a with { Length = 140, FieldHeight = 24 });
		var Panel = aPanel.RequireOpenPanel();
		var HasFocus = Panel.State.Focus == InputId;

		if (HasFocus && Panel.Input.IsPressed(SDL.Keycode.Escape))
		{
			Picker.Text = "#" + Hex(Ambient ? Colors.Ambient : Colors.Directional);
			Picker.Invalid = false;
		}

		var Enter = HasFocus && (Panel.Input.IsPressed(SDL.Keycode.Return) || Panel.Input.IsPressed(SDL.Keycode.KpEnter));

		if (mVoxelChrome.Button(aPanel, aState, Prefix + "-apply", mVoxelIcons.tIcon.Check, "Apply color", "Apply hex color | Enter", aHeight: 28) || Enter)
		{
			if (TryColor(Picker.Text, out var Parsed)) { Set(Parsed); }
			else { Picker.Invalid = true; }
		}

		if (Picker.Invalid) { aPanel.AddText("Use six hex digits, e.g. #405080.", a => a with { Color = new(255, 128, 128) }); }

		void Set(tV3 aColor)
		{
			Colors = Ambient ? Colors with { Ambient = aColor } : Colors with { Directional = aColor };
			aApply(Colors);

			Picker.Text = "#" + Hex(aColor);
			Picker.Invalid = false;
		}

		void DrawSwatch(tField aField, tText aLabel, tV3 aColor)
		{
			var HexText = "#" + Hex(aColor);
			var Background = new tUIColor((tNat8)aColor.X, (tNat8)aColor.Y, (tNat8)aColor.Z);

			var TextColor = aColor.X * 299 + aColor.Y * 587 + aColor.Z * 114 > 140000
			? new tUIColor(0, 0, 0)
			: new tUIColor(255, 255, 255);

			if (
				aPanel.AddButton(
					new((Viewport ? "viewport-" : "lighting-") + aLabel.ToLowerInvariant()),
					aLabel + " " + HexText,
					a => a with
					{
						BackgroundStyle = a.BackgroundStyle with { Color = Background, HoverColor = Background, ActiveColor = Background },
						TextStyle = p => p.GetStyle(() => mUIText.tStyle.Default) with { Color = TextColor },
					}
				)
			)
			{
				Picker.Field = Picker.Field == aField ? tField.None : aField;
				Picker.Text = HexText;
				Picker.Invalid = false;
			}
		}
	}
}