using System;
using System.Collections.Generic;
using System.Linq;

public static partial class mGpuResidentRenderer
{
	public readonly record struct tGpuProfile(
		tInt64 Frame,
		tReal64 TotalMs,
		tReal64 QueueMs,
		tReal64 CompositionMs,
		tReal64 ShadeMs,
		tReal64 PostMs
	);

	public sealed partial class tRenderer
	{
		private const tInt32 cTimingQueries = 5;
		private sealed record tGpuProfileSlot(tNat32[] Queries)
		{
			internal tInt64 Frame;
		}

		private tGpuProfileSlot? ActiveProfile;
		private readonly Queue<tGpuProfileSlot> PendingProfiles = new();
		private readonly Stack<tGpuProfileSlot> FreeProfiles = new();
		private readonly Queue<tGpuProfile> CompletedProfiles = new();
		private tInt32 ProfileSlots;
		public tGpuProfile? LatestGpuProfile { get; private set; }
		public tGpuProfile[] GpuProfiles() => this.CompletedProfiles.ToArray();

		public tGpuProfileScope MeasureGpu(tInt64 aFrame)
		{
			if (aFrame == 0) { return default; }
			using var Scope = this.GL.Enter();
			this.CollectGpuProfiles();
			if (this.FreeProfiles.Count == 0 && this.ProfileSlots >= 8) { return default; }
			
			if (!this.FreeProfiles.TryPop(out var Slot))
			{
				Slot = new(Enumerable.Range(0, cTimingQueries).Select(_ => this.GL.NewTimingQuery()).ToArray());
				this.ProfileSlots++;
			}

			Slot.Frame = aFrame;
			this.ActiveProfile = Slot;
			this.ProfileTimestamp(0);
			return new(this);
		}

		private void ProfileTimestamp(tInt32 aIndex)
		{
			if (this.ActiveProfile is { } Slot) { this.GL.Timestamp(Slot.Queries[aIndex]); }
		}

		private void FinishGpuProfile()
		{
			if (this.ActiveProfile is not { } Slot) { return; }
			this.ProfileTimestamp(cTimingQueries - 1);
			this.PendingProfiles.Enqueue(Slot);
			this.ActiveProfile = null;
		}

		private void CollectGpuProfiles()
		{
			// Only read completed samples. Delayed or skipped samples never stall drawing.
			while (this.PendingProfiles.TryPeek(out var Slot) && this.GL.TimingQueryReady(Slot.Queries[^1]))
			{
				var Start = this.GL.TimingTimestamp(Slot.Queries[0]);
				var QueueEnd = this.GL.TimingTimestamp(Slot.Queries[1]);
				var ComposeEnd = this.GL.TimingTimestamp(Slot.Queries[2]);
				var ShadeEnd = this.GL.TimingTimestamp(Slot.Queries[3]);
				var End = this.GL.TimingTimestamp(Slot.Queries[4]);
				var Result = new tGpuProfile(Slot.Frame, Ms(Start, End), Ms(Start, QueueEnd), Ms(QueueEnd, ComposeEnd), Ms(ComposeEnd, ShadeEnd), Ms(ShadeEnd, End));
				this.LatestGpuProfile = Result;
				if (this.CompletedProfiles.Count == 180) { this.CompletedProfiles.Dequeue(); }
				this.CompletedProfiles.Enqueue(Result);
				this.FreeProfiles.Push(this.PendingProfiles.Dequeue());
			}

			static tReal64 Ms(tNat64 aFrom, tNat64 aTo) => aTo >= aFrom ? (aTo - aFrom) / 1_000_000d : 0;
		}

		public readonly struct tGpuProfileScope : IDisposable
		{
			private readonly tRenderer? Renderer;
			internal tGpuProfileScope(tRenderer aRenderer) => this.Renderer = aRenderer;
			public void Dispose()
			{
				if (this.Renderer is { ActiveProfile: { } Slot } Renderer)
				{
					Renderer.FreeProfiles.Push(Slot);
					Renderer.ActiveProfile = null;
				}
			}
		}
	}
}