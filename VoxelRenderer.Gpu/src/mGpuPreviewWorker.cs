using System;

public static partial class mGpuResidentRenderer
{
	public sealed partial class tRenderer
	{
		public void ReleaseToPreviewWorker() => this.GL.ReleaseToWorker();

		public void AdoptPreviewWorker() => this.GL.AdoptWorker();

		public IntPtr PreviewAllocationFence() => this.GL.SharedAllocationFence();

		public void WaitPreviewAllocation(IntPtr aFence) => this.GL.WaitWorkerAllocation(aFence);

		public IntPtr TakePreviewFence() => this.GL.TakeWorkerFence();

		public void PublishPreviewFence(IntPtr aFence) => this.GL.PublishWorkerFence(aFence);
	}
}