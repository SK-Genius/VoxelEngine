using static mV2;
using static mVoxelRenderer;

public static partial class mGpuResidentRenderer
{
	public sealed partial class tRenderer
	{
		private void SetObjectView(tNat32 aProgram, tObjectView? aView)
		{
			this.GL.Set(aProgram, "objectView", aView == null ? 0 : 1);
			if (aView is not { } View) { return; }
			this.GL.Set(aProgram, "objectCosine", View.Cosine);
			this.GL.Set(aProgram, "objectSine", View.Sine);
			this.V(aProgram, "objectInverseX", View.Local.InvM.X);
			this.V(aProgram, "objectInverseY", View.Local.InvM.Y);
			this.V(aProgram, "objectInverseZ", View.Local.InvM.Z);
			this.GL.Set(aProgram, "objectDeterminant", View.Local.Det);
			this.GL.Set(aProgram, "objectDepthOffset", View.Local.DepthOffset);
		}

		private void ResolveObjectView(tSpriteEntry aEntry, tV2 aFullSize, tV2 aClip, tObjectView? aView)
		{
			if (aView is not { } View) { return; }
			this.GL.Bind(2, this.SpriteAtlas.Buffer);
			var Program = this.Use("ObjectView");
			this.SetCamera(Program);
			this.GL.Set(Program, "depthOffset", View.Scene.DepthOffset);
			this.SetObjectView(Program, View);
			this.V(Program, "spriteSize", aEntry.Size);
			this.V(Program, "spriteFullSize", aFullSize);
			this.V(Program, "spriteClip", aClip);
			
			foreach (var Offset in new[] { aEntry.Offset, aEntry.TransparentOffset })
			{
				if (Offset < 0) { continue; }
				this.GL.Set(Program, "atlasBase", Offset);
				this.GL.Dispatch(aEntry.Size.X, aEntry.Size.Y);
			}
		}
	}
}