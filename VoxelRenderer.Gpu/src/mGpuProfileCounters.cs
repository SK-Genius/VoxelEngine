using System.Diagnostics;

public static partial class mGpuResidentRenderer
{
	public readonly record struct tProfileCounters(
		tInt64 AssetLoadTicks,
		tInt64 SpriteBuildTicks,
		tInt64 SmoothingTicks,
		tInt64 ShadowBuildTicks,
		tInt64 PickTicks,
		tInt64 SpriteBuilds,
		tInt64 SmoothingBuilds,
		tInt64 ShadowBuilds,
		tInt64 VoxelUploadBytes,
		tInt64 CommandUploadBytes,
		tInt64 PointLightUploadBytes,
		tInt64 PickCalls
	)
	{
		public static tProfileCounters operator -(tProfileCounters a, tProfileCounters b) =>
		new(
			a.AssetLoadTicks - b.AssetLoadTicks,
			a.SpriteBuildTicks - b.SpriteBuildTicks,
			a.SmoothingTicks - b.SmoothingTicks,
			a.ShadowBuildTicks - b.ShadowBuildTicks,
			a.PickTicks - b.PickTicks,
			a.SpriteBuilds - b.SpriteBuilds,
			a.SmoothingBuilds - b.SmoothingBuilds,
			a.ShadowBuilds - b.ShadowBuilds,
			a.VoxelUploadBytes - b.VoxelUploadBytes,
			a.CommandUploadBytes - b.CommandUploadBytes,
			a.PointLightUploadBytes - b.PointLightUploadBytes,
			a.PickCalls - b.PickCalls
		);
	}

	public sealed partial class tRenderer
	{
		private tInt64 AssetLoadTicks;
		private tInt64 SpriteBuildTicks;
		private tInt64 SmoothingTicks;
		private tInt64 ShadowBuildTicks;
		private tInt64 PickTicks;

		public tProfileCounters ProfileCounters => new(
			this.AssetLoadTicks,
			this.SpriteBuildTicks,
			this.SmoothingTicks,
			this.ShadowBuildTicks,
			this.PickTicks,
			this.Statistics.SpriteBuilds,
			this.Statistics.SmoothingBuilds,
			this.Statistics.ShadowBuilds,
			this.Statistics.VoxelUploadBytes,
			this.Statistics.CommandUploadBytes,
			this.Statistics.LightUploadBytes + this.Statistics.LightVoxelUploadBytes,
			this.Statistics.PickReadBytes / 32
		);
	}

	private ref struct tProfileScope(ref tInt64 aTicks)
	{
		private readonly ref tInt64 Ticks = ref aTicks;
		private readonly tInt64 Start = Stopwatch.GetTimestamp();
		public void Dispose() => this.Ticks += Stopwatch.GetTimestamp() - this.Start;
	}
}