using System;
using System.IO;
using System.Text.Json;

public static class mVoxelMetrics
{
	public readonly record struct tMetrics(tInt32 Meter, tInt32 Substep, tInt32 RoomHeight, tInt32 StoreyHeight);

	public static readonly tMetrics Default = new(32, 8, 96, 104);

	private static readonly System.Collections.Concurrent.ConcurrentDictionary<
		tText,
		(tInt64 Stamp, tInt64 Length, tMetrics Value)
	> cCache = new(StringComparer.OrdinalIgnoreCase);

	private static tInt32 Substep(tInt32 aMeter) =>
	aMeter % 4 == 0 ? aMeter / 4
	: 1;

	public static tMetrics For(mVoxelEnvironment.tEnvironment aScene)
	{
		var Meter = aScene.VoxelsPerMeter ?? Default.Meter;
		var Height = aScene.RoomHeight ?? 3 * Meter;
		
		return new(
			Meter,
			aScene.GridStep ?? Substep(Meter),
			Height,
			aScene.StoreyHeight ?? (Meter == Default.Meter ? Default.StoreyHeight : Height)
		);
	}

	public static tMetrics Read(tText aDirectory)
	{
		var File = new FileInfo(Path.Combine(aDirectory, "Haus_Set.json"));
		
		if (!File.Exists)
		{
			return Default;
		}
		
		if (
			cCache.TryGetValue(File.FullName, out var Cached)
			&& Cached.Stamp == File.LastWriteTimeUtc.Ticks
			&& Cached.Length == File.Length
		)
		{
			return Cached.Value;
		}
		
		var Value = Default;

		try
		{
			using var Json = JsonDocument.Parse(System.IO.File.ReadAllText(File.FullName));
			var Root = Json.RootElement;
			
			tInt32 Get(tText aName, tInt32 aFallback) =>
			Root.TryGetProperty(aName, out var Item) && Item.TryGetInt32(out var N) ? N : aFallback;
			
			var Meter = Get("voxelsPerMeter", Default.Meter);
			var Substep = Get("gridStep", mVoxelMetrics.Substep(Meter));
			var Height = Get("roomHeight", 3 * Meter);
			var Storey = Get("storeyHeight", Height);
			
			if (Meter >= 1 && Meter <= mVoxelSprite.cMaxEdge && Substep > 0 && Meter % Substep == 0 && Height > 0 && Storey >= Height)
			{
				Value = new(Meter, Substep, Height, Storey);
			}
		}
		catch (Exception Error) when (Error is IOException or JsonException or UnauthorizedAccessException) { }

		cCache[File.FullName] = (File.LastWriteTimeUtc.Ticks, File.Length, Value);
		return Value;
	}

	public static void Apply(mVoxelEnvironment.tEnvironment aScene, tMetrics aMetrics)
	{
		if (aScene.VoxelsPerMeter is { } Meter && Meter != aMetrics.Meter)
		{
			return;
		}
		
		aScene.VoxelsPerMeter ??= aMetrics.Meter;
		aScene.GridStep ??= aMetrics.Substep;
		aScene.RoomHeight ??= aMetrics.RoomHeight;
		aScene.StoreyHeight ??= aMetrics.StoreyHeight;
	}
}