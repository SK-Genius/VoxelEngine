using System;
using System.Diagnostics;

internal sealed class mVoxelFrameTimings
{
	internal enum tPhase
	{
		InputPoll,
		ExternalOpen,
		Idle,
		UiPrepare,
		UiPanel,
		EditorInput,
		Render,
		Animation,
		ScenePrepare,
		PointLights,
		GpuFlush,
		GpuSetup,
		GpuContext,
		GpuTimingQueries,
		GpuQueue,
		GpuSubmit,
		SoftwareGeometry,
		SoftwareShade,
		SoftwareOutput,
		Layers,
		SdlDrawAndPresent,
		Settings,
		WindowTitle,
	}

	internal readonly record struct tFrame(
		tInt64 Number,
		tReal64 FrameIntervalMs,
		tReal64 TotalMs,
		tReal64 GcPauseMs,
		tReal64[] CpuMilliseconds,
		mGpuResidentRenderer.tProfileCounters Renderer,
		mV3.tV3? SceneCenter
	);

	internal static readonly tText[] PhaseNames = Enum.GetNames<tPhase>();
	private readonly tInt64[] Ticks = new tInt64[PhaseNames.Length];
	private readonly tFrame[] History = new tFrame[180];
	private tInt64 Count;
	private tInt64 PreviousStart;
	private tInt64 Started;
	private tReal64 Interval;
	private TimeSpan GcPauseBefore;
	private mGpuResidentRenderer.tRenderer? Renderer;
	private mGpuResidentRenderer.tProfileCounters Before;
	internal tFrame Latest => this.Count == 0 ? default : this.History[(this.Count - 1) % this.History.Length];
	internal tFrame Slowest { get; private set; }
	internal tBool Active => this.Started != 0;
	internal tInt64 FrameNumber => this.Count + 1;

	internal void Begin(mGpuResidentRenderer.tRenderer? aRenderer)
	{
		var Now = Stopwatch.GetTimestamp();
		this.Interval = this.PreviousStart == 0 ? 0 : Milliseconds(Now - this.PreviousStart);
		this.PreviousStart = this.Started = Now;
		this.Renderer = aRenderer;
		this.Before = aRenderer?.ProfileCounters ?? default;
		this.GcPauseBefore = GC.GetTotalPauseDuration();
		Array.Clear(this.Ticks);
	}

	internal void End(mGpuResidentRenderer.tRenderer? aRenderer, mV3.tV3? aCenter)
	{
		var Total = Milliseconds(Stopwatch.GetTimestamp() - this.Started);
		var Index = this.Count % this.History.Length;
		var Values = this.History[Index].CpuMilliseconds ?? new tReal64[PhaseNames.Length];
		var Counters = aRenderer?.ProfileCounters ?? default;
		this.Started = 0;

		for (var I = 0; I < Values.Length; I++) { Values[I] = Milliseconds(this.Ticks[I]); }

		var Frame = new tFrame(
			++this.Count,
			this.Interval,
			Total,
			(GC.GetTotalPauseDuration() - this.GcPauseBefore).TotalMilliseconds,
			Values,
			Counters - (ReferenceEquals(this.Renderer, aRenderer) ? this.Before : default),
			aCenter
		);
		
		this.History[Index] = Frame;
		
		if (Frame.TotalMs >= this.Slowest.TotalMs) { this.Slowest = Frame; }
		else if (this.Slowest.Number <= this.Count - this.History.Length)
		{
			this.Slowest = default;
			
			foreach (var Item in this.History)
			{
				if (Item.TotalMs > this.Slowest.TotalMs) { this.Slowest = Item; }
			}
		}
	}

	internal tFrame[] Snapshot()
	{
		var Frames = new tFrame[Math.Min(this.Count, this.History.Length)];
		
		for (var I = 0; I < Frames.Length; I++)
		{
			Frames[I] = this.History[(this.Count - Frames.Length + I) % this.History.Length];
		}
		
		return Frames;
	}

	internal void AfterModal() => this.PreviousStart = 0;
	internal static tReal64 Milliseconds(tInt64 aTicks) => aTicks * (1000d / Stopwatch.Frequency);
	internal void Add(tPhase aPhase, tInt64 aStart)
	{
		if (this.Active) { this.Ticks[(tInt32)aPhase] += Stopwatch.GetTimestamp() - aStart; }
	}

	internal tScope Measure(tPhase aPhase) => new(this, aPhase);

	internal readonly struct tScope(mVoxelFrameTimings aTiming, tPhase aPhase) : IDisposable
	{
		private readonly tInt64 Start = Stopwatch.GetTimestamp();
		public void Dispose() => aTiming.Add(aPhase, this.Start);
	}
}