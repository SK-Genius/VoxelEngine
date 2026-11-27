using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using static mVoxelEditorWin;

internal static class mVoxelSettings
{
	internal const tText cFileName = "settings.jni";

	internal sealed class tStore
	{
		internal tText? Path;
		internal tText? Saved;
		internal tText Error = "";
	}

	internal static void Load(tWindowState aState, tText aPath)
	{
		if (aState.Settings.Folder.Length == 0) { aState.Settings.Folder = aState.Settings.FolderText = aState.File.AssetsDirectory; }
		var Store = aState.SettingsFile;
		Store.Path = Path.GetFullPath(aPath);
		Store.Error = "";
		Store.Saved = null;
		
		try
		{
			if (!File.Exists(Store.Path)) { return; }
			var Loaded = Parse(File.ReadAllText(Store.Path), Store.Path);
			if (Loaded.Folder.Length == 0) { Loaded.Folder = aState.Settings.Folder; }
			if (!Directory.Exists(Loaded.Folder)) { Loaded.Folder = mVoxelEditorFiles.FindAssetsDirectory(); }
			var Settings = aState.Settings;
			Settings.UseGpu = Loaded.UseGpu;
			Settings.QuadView = Loaded.QuadView;
			Settings.Folder = Settings.FolderText = Loaded.Folder;
			Settings.Edge = Loaded.Edge;
			Settings.EdgeText = Loaded.EdgeText;
			Settings.DisplayContext = Loaded.DisplayContext;
			
			foreach (var Kind in Enum.GetValues<mVoxelDisplaySettings.tKind>())
			{
				var Source = Loaded.Profile(Kind);
				var Target = Settings.Profile(Kind);
				Target.Pattern = Source.Pattern;
				Target.ZoomMode = Source.ZoomMode;
				Target.ShadowMode = Source.ShadowMode;
				Target.DepthOutlines = Source.DepthOutlines;
			}
			
			if (Settings.Folder.Length > 0) { aState.File.AssetsDirectory = Settings.Folder; }
			Store.Saved = Format(Settings, Path.GetDirectoryName(Store.Path)!);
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
			Text.Append("|shadowMode=").Append(Profile.ShadowMode).Append('\n');
			Text.Append("|depthOutlines=").Append(Profile.DepthOutlines ? "true" : "false").Append('\n');
		}
		
		return Text.ToString();
	}

	private static mVoxelWorkspace.tSettings Parse(tText aText, tText aPath)
	{
		var Fields = mJNI.ParseTree(mJNI.ToLines(aText), aPath);
		var Result = new mVoxelWorkspace.tSettings();
		var Directory = Path.GetDirectoryName(aPath)!;
		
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
		
		foreach (var Kind in Enum.GetValues<mVoxelDisplaySettings.tKind>())
		{
			if (!Fields.TryGetValue(Kind.ToString(), out var Entry)) { continue; }
			var ProfileFields = mJNI.ParseTree(Entry.Lines, aPath);
			var Profile = Result.Profile(Kind);
			Profile.ZoomMode = EnumValue(ProfileFields, "zoomMode", Profile.ZoomMode);
			Profile.ShadowMode = EnumValue(ProfileFields, "shadowMode", Profile.ShadowMode);
			
			if (Value(ProfileFields, "depthOutlines") is { } ProfileOutlines)
			{
				Profile.DepthOutlines = tBool.TryParse(ProfileOutlines, out var Enabled) ? Enabled
				: throw new InvalidDataException("Invalid setting: " + Kind + ".depthOutlines=" + ProfileOutlines);
			}
			
			if (Value(ProfileFields, "pattern") is { Length: > 0 } Pattern)
			{
				Profile.Pattern = Path.GetFullPath(Pattern, Directory);
				if (!File.Exists(Profile.Pattern)) { throw new InvalidDataException("Pattern not found: " + Profile.Pattern); }
			}
		}
		
		return Result;
	}

	private static tText? Value(Dictionary<tText, mJNI.tEntry> aFields, tText aKey) =>
	aFields.TryGetValue(aKey, out var Entry) ? mJNI.ToText(Entry.Lines) : null;

	private static T EnumValue<T>(Dictionary<tText, mJNI.tEntry> aFields, tText aKey, T aDefault) where T : struct,
	Enum
	{
		if (Value(aFields, aKey) is not { } Text) { return aDefault; }
		
		return Enum.TryParse<T>(Text, out var Parsed) && Enum.IsDefined(Parsed)
		? Parsed : throw new InvalidDataException("Invalid setting: " + aKey + "=" + Text);
	}
}