using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using static mV3;
using static mVoxelEditorWin;
using static mVoxelToolCatalog;

internal static class mVoxelSettings
{
	internal const tText cFileName = "settings.jni";

	internal sealed class tStore
	{
		internal tText? Path;
		internal tText? Saved;
		internal tText Error = "";
	}

	internal static void Load(tWindowState aState, tText aPath, tText? aLegacyShortcuts = null)
	{
		if (aState.Settings.Folder.Length == 0) { aState.Settings.Folder = aState.Settings.FolderText = aState.File.AssetsDirectory; }
		var Store = aState.SettingsFile;
		Store.Path = Path.GetFullPath(aPath);
		Store.Error = "";
		Store.Saved = null;
		
		try
		{
			var Legacy = aLegacyShortcuts ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VoxelGames", "tool-shortcuts.jni");
			if (!File.Exists(Store.Path)) { mVoxelTools.Load(aState.Tools, Legacy); return; }
			var Loaded = Parse(File.ReadAllText(Store.Path), Store.Path, out var HasShortcuts, out var HasMouseBindings);
			if (!HasShortcuts) { mVoxelTools.Load(Loaded.Tools, Legacy); }
			if (Loaded.Folder.Length == 0) { Loaded.Folder = aState.Settings.Folder; }
			if (!Directory.Exists(Loaded.Folder)) { Loaded.Folder = mVoxelEditorFiles.FindAssetsDirectory(); }
			var Settings = aState.Settings;
			Settings.UseGpu = Loaded.UseGpu;
			Settings.QuadView = Loaded.QuadView;
			Settings.LightColors = Loaded.LightColors;
			Settings.BackgroundColor = Loaded.BackgroundColor;
			Settings.GridColor = Loaded.GridColor;
			Settings.Folder = Settings.FolderText = Loaded.Folder;
			Settings.Edge = Loaded.Edge;
			Settings.EdgeText = Loaded.EdgeText;
			Settings.DisplayContext = Loaded.DisplayContext;
			Array.Copy(Loaded.Tools.Slots, Settings.Tools.Slots, Settings.Tools.Slots.Length);
			
			foreach (var Context in Enum.GetValues<tContext>())
			{
				var Target = Settings.MouseBindings.Profile(Context);
				var Source = Loaded.MouseBindings.Profile(Context);
				Array.Copy(Source.Bindings, Target.Bindings, 3);
				Target.SelectedButton = Source.SelectedButton;
			}
			
			if (aState.ActiveDocument >= 0 && aState.Editor.TargetBlock != null) { mVoxelMouseBindings.LoadDefaults(aState); }

			
			foreach (var Kind in Enum.GetValues<mVoxelDisplaySettings.tKind>())
			{
				Settings.Profile(Kind).CopyFrom(Loaded.Profile(Kind));
			}
			
			if (Settings.Folder.Length > 0) { aState.File.AssetsDirectory = Settings.Folder; }
			Store.Saved = HasShortcuts && HasMouseBindings ? Format(Settings, Path.GetDirectoryName(Store.Path)!) : null;
		}
		catch (Exception Error) when (Error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
		{
			Store.Error = "Could not load settings: " + Error.Message;
			// Retain an unreadable file until the user actually changes a setting.
			Store.Saved = Format(aState.Settings, Path.GetDirectoryName(Store.Path)!);
		}
	}

	internal static void Save(tWindowState aState)
	{
		var Store = aState.SettingsFile;
		if (Store.Path == null) { return; }
		var Text = Format(aState.Settings, Path.GetDirectoryName(Store.Path)!);
		if (Store.Saved == Text) { return; }
		var Temporary = Store.Path + "." + Guid.NewGuid().ToString("N") + ".tmp";
		
		try
		{
			File.WriteAllText(Temporary, Text, new UTF8Encoding(false));
			File.Move(Temporary, Store.Path, true);
			Store.Saved = Text;
			Store.Error = "";
		}
		catch (Exception Error) when (Error is IOException or UnauthorizedAccessException)
		{
			Store.Error = "Could not save settings: " + Error.Message;
		}
		finally
		{
			try { File.Delete(Temporary); }
			catch (Exception Error) when (Error is IOException or UnauthorizedAccessException) { }
		}
	}

	internal static tText Format(mVoxelWorkspace.tSettings aSettings, tText aDirectory)
	{
		var Text = new StringBuilder("# Voxel Editor settings / JNI\nversion=1\n");
		Text.Append("renderer=").Append(aSettings.UseGpu ? "GPU" : "Software").Append('\n');
		Text.Append("quadView=").Append(aSettings.QuadView ? "true" : "false").Append('\n');
		Text.Append("ambientColor=").Append(mVoxelLightingUI.Hex(aSettings.LightColors.Ambient)).Append('\n');
		Text.Append("directionalColor=").Append(mVoxelLightingUI.Hex(aSettings.LightColors.Directional)).Append('\n');
		Text.Append("backgroundColor=").Append(mVoxelLightingUI.Hex(aSettings.BackgroundColor)).Append('\n');
		Text.Append("gridColor=").Append(mVoxelLightingUI.Hex(aSettings.GridColor)).Append('\n');
		Text.Append("assetFolder=").Append(aSettings.Folder).Append('\n');
		Text.Append("itemEdge=").Append(aSettings.Edge.ToString(CultureInfo.InvariantCulture)).Append('\n');
		Text.Append("displayContext=").Append(aSettings.DisplayContext).Append('\n');
		
		foreach (var Kind in Enum.GetValues<mVoxelDisplaySettings.tKind>())
		{
			var Profile = aSettings.Profile(Kind);
			var Pattern = Profile.Pattern;
			
			if (Path.IsPathFullyQualified(Pattern) && tText.Equals(Path.GetDirectoryName(Pattern), aDirectory, StringComparison.OrdinalIgnoreCase))
			{
				Pattern = Path.GetFileName(Pattern);
			}
			
			Text.Append(Kind).Append(":\n|pattern=").Append(Pattern).Append('\n');
			Text.Append("|zoomMode=").Append(Profile.ZoomMode).Append('\n');
			Text.Append("|pixelFilter=").Append(Profile.PixelFilter).Append('\n');
			Text.Append("|shadowMode=").Append(Profile.ShadowMode).Append('\n');
			Text.Append("|depthOutlines=").Append(Profile.DepthOutlines ? "true" : "false").Append('\n');
			Text.Append("|smoothing=").Append(Profile.Smoothing ? "true" : "false").Append('\n');
			Text.Append("|pointLights=").Append(Profile.PointLights ? "true" : "false").Append('\n');
		}
		
		Text.Append("toolShortcuts:\n");
		for (var I = 0; I < aSettings.Tools.Slots.Length; I++) { Text.Append('|').Append(mVoxelTools.Digit(I)).Append('=').Append(aSettings.Tools.Slots[I]?.ToString() ?? "Empty").Append('\n'); }
		Text.Append("mouseBindings:\n");
		
		foreach (var Context in Enum.GetValues<tContext>())
		{
			var Profile = aSettings.MouseBindings.Profile(Context);
			Text.Append('|').Append(Context).Append(":\n||selectedButton=").Append(Profile.SelectedButton).Append('\n');
			
			for (var I = 0; I < 3; I++)
			{
				var Name = new[] { "left", "middle", "right" }[I];
				var Binding = Profile.Bindings[I];
				Text.Append("||").Append(Name).Append('=').Append(Binding?.Tool.ToString() ?? "Empty").Append('\n');
				if (Binding?.Tool == tTool.Selection) { Text.Append("||").Append(Name).Append("Selection=").Append(Binding.Selection).Append('\n'); }
			}
		}
		
		return Text.ToString();
	}

	private static mVoxelWorkspace.tSettings Parse(tText aText, tText aPath, out tBool aHasShortcuts, out tBool aHasMouseBindings)
	{
		var Fields = mJNI.ParseTree(mJNI.ToLines(aText), aPath);
		var Result = new mVoxelWorkspace.tSettings();
		var Directory = Path.GetDirectoryName(aPath)!;
		aHasShortcuts = Fields.TryGetValue("toolShortcuts", out var ShortcutsEntry);
		aHasMouseBindings = Fields.TryGetValue("mouseBindings", out var MouseEntry);
		
		if (aHasShortcuts)
		{
			var Shortcuts = mJNI.ParseTree(ShortcutsEntry!.Lines, aPath);
			
			for (var I = 0; I < Result.Tools.Slots.Length; I++)
			{
				if (Value(Shortcuts, mVoxelTools.Digit(I)) is { } Tool) { Result.Tools.Slots[I] = ToolValue(Tool); }
			}
		}
		
		if (aHasMouseBindings)
		{
			var Contexts = mJNI.ParseTree(MouseEntry!.Lines, aPath);
			
			foreach (var Context in Enum.GetValues<tContext>())
			{
				if (!Contexts.TryGetValue(Context.ToString(), out var Entry)) { continue; }
				var Buttons = mJNI.ParseTree(Entry.Lines, aPath);
				var Profile = Result.MouseBindings.Profile(Context);
				
				if (Value(Buttons, "selectedButton") is { } Selected)
				{
					if (!byte.TryParse(Selected, out Profile.SelectedButton) || Profile.SelectedButton is < 1 or > 3) { throw new InvalidDataException("Invalid selected mouse button: " + Selected); }
				}
				
				for (var I = 0; I < 3; I++)
				{
					var Name = new[] { "left", "middle", "right" }[I];
					if (Value(Buttons, Name) is not { } Text) { continue; }
					var Tool = ToolValue(Text);
					if (!Tool.HasValue) { Profile.Bindings[I] = null; continue; }
					if (!Available(Context, Tool.Value)) { throw new InvalidDataException("Mouse tool is unavailable in " + Context + ": " + Text); }
					var Binding = mVoxelMouseBindings.Create(Tool.Value);
					
					if (Tool == tTool.Selection)
					{
						var Selection = EnumValue(Buttons, Name + "Selection", Binding.Selection);
						if (Selection is mVoxelSelection.tTool.None or mVoxelSelection.tTool.Transform) { throw new InvalidDataException("Invalid selection mouse tool: " + Selection); }
						Binding = Binding with { Selection = Selection };
					}
					
					Profile.Bindings[I] = Binding;
				}
			}
		}

		
		if (Value(Fields, "version") is { } Version && Version != "1") { throw new InvalidDataException("Unknown settings version: " + Version); }
		
		if (Value(Fields, "renderer") is { } Renderer)
		{
			Result.UseGpu = Renderer switch
			{
				"GPU" => true,
				"Software" => false,
				_ => throw new InvalidDataException("Unknown renderer: " + Renderer),
			};
		}
		
		// The original top-level preference applies only to the voxel profile.
		if (Value(Fields, "depthOutlines") is { } Outlines)
		{
			Result.DepthOutlines = tBool.TryParse(Outlines, out var Enabled) ? Enabled
			: throw new InvalidDataException("Invalid setting: depthOutlines=" + Outlines);
		}
		
		if (Value(Fields, "assetFolder") is { Length: > 0 } Folder) { Result.Folder = Result.FolderText = Path.GetFullPath(Folder, Directory); }
		
		if (Value(Fields, "quadView") is { } Quad)
		{
			Result.QuadView = tBool.TryParse(Quad, out var Enabled) ? Enabled
			: throw new InvalidDataException("Invalid setting: quadView=" + Quad);
		}
		
		if (Value(Fields, "itemEdge") is { } EdgeText)
		{
			if (!tInt32.TryParse(EdgeText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var Edge) || !mVoxelSprite.IsEdge(Edge))
			{
				throw new InvalidDataException("Item edge length must be a power of two from 1 to 256.");
			}
			
			Result.Edge = Edge;
			Result.EdgeText = Edge.ToString(CultureInfo.InvariantCulture);
		}
		
		Result.DisplayContext = EnumValue(Fields, "displayContext", Result.DisplayContext);

		Result.LightColors = new(
			ColorValue(Fields, "ambientColor", Result.LightColors.Ambient),
			ColorValue(Fields, "directionalColor", Result.LightColors.Directional)
		);

		Result.BackgroundColor = ColorValue(Fields, "backgroundColor", Result.BackgroundColor);
		Result.GridColor = ColorValue(Fields, "gridColor", Result.GridColor);

		var LegacyVoxel = !Fields.ContainsKey(nameof(mVoxelDisplaySettings.tKind.VoxelSpace));
		if (LegacyVoxel) { Result.Voxel.Smoothing = true; }
		
		foreach (var Kind in Enum.GetValues<mVoxelDisplaySettings.tKind>())
		{
			if (!Fields.TryGetValue(Kind.ToString(), out var Entry)) { continue; }
			var ProfileFields = mJNI.ParseTree(Entry.Lines, aPath);
			var Profile = Result.Profile(Kind);
			Profile.ZoomMode = EnumValue(ProfileFields, "zoomMode", Profile.ZoomMode);
			Profile.PixelFilter = EnumValue(ProfileFields, "pixelFilter", Profile.PixelFilter);
			Profile.ShadowMode = EnumValue(ProfileFields, "shadowMode", Profile.ShadowMode);
			
			Profile.DepthOutlines = BoolValue(ProfileFields, "depthOutlines", Profile.DepthOutlines);
			Profile.Smoothing = BoolValue(ProfileFields, "smoothing", Profile.Smoothing);
			Profile.PointLights = BoolValue(ProfileFields, "pointLights", Profile.PointLights);
			
			if (Value(ProfileFields, "pattern") is { Length: > 0 } Pattern)
			{
				Profile.Pattern = Path.GetFullPath(Pattern, Directory);
				if (!File.Exists(Profile.Pattern)) { throw new InvalidDataException("Pattern not found: " + Profile.Pattern); }
			}
		}
		
		if (LegacyVoxel)
		{
			Result.VoxelSpace.CopyFrom(Result.Voxel);
			Result.VoxelSpace.ZoomMode = mVoxelZoom.tZoomMode.Pixel;
			Result.VoxelSpace.DepthOutlines = false;
			Result.Voxel.Smoothing = false;
		}

		return Result;
	}

	private static tTool? ToolValue(tText Text)
	{
		if (Text is "Empty" or "Planes" or "5") { return null; }
		
		return Enum.TryParse<tTool>(Text, out var Tool) && Enum.IsDefined(Tool)
		? Tool : throw new InvalidDataException("Unknown tool: " + Text);
	}

	private static tText? Value(Dictionary<tText, mJNI.tEntry> aFields, tText aKey) =>
	aFields.TryGetValue(aKey, out var Entry) ? mJNI.ToText(Entry.Lines) : null;

	private static tBool BoolValue(Dictionary<tText, mJNI.tEntry> aFields, tText aKey, tBool aDefault)
	{
		if (Value(aFields, aKey) is not { } Text) { return aDefault; }

		return tBool.TryParse(Text, out var Enabled) ? Enabled
		: throw new InvalidDataException("Invalid setting: " + aKey + "=" + Text);
	}

	private static tV3 ColorValue(Dictionary<tText, mJNI.tEntry> aFields, tText aKey, tV3 aDefault)
	{
		if (Value(aFields, aKey) is not { } Text) { return aDefault; }

		return mVoxelLightingUI.TryColor(Text, out var Color)
		? Color : throw new InvalidDataException("Invalid setting: " + aKey + "=" + Text);
	}

	private static T EnumValue<T>(Dictionary<tText, mJNI.tEntry> aFields, tText aKey, T aDefault) where T : struct,
	Enum
	{
		if (Value(aFields, aKey) is not { } Text) { return aDefault; }
		
		return Enum.TryParse<T>(Text, out var Parsed) && Enum.IsDefined(Parsed)
		? Parsed : throw new InvalidDataException("Invalid setting: " + aKey + "=" + Text);
	}
}