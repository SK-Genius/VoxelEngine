using System;
using ImGUI;
using ImGUI.SDL3;
using static mVoxelRenderer;

internal static class mVoxelShaderLoading
{
	internal static void Draw(mUIContext.tUIContext aContext, mGpuResidentRenderer.tShaderProgress aProgress, tBool aPollInput = true)
	{
		if (aPollInput)
		{
			aContext.PollInput();
			if (!aContext.Running) { throw new OperationCanceledException(); }
		}
		
		mUI.CreatePanel(
			mUIInput.tSnapshot.Empty,
			aContext,
			new(18, 23, 29),
			Root =>
			{
				var Panel = Root.Value!;
				var Width = MathF.Min(640, MathF.Max(280, Panel.Draw.Size.X - 64));
				var X = (Panel.Draw.Size.X - Width) / 2;
				var Y = MathF.Max(24, (Panel.Draw.Size.Y - 240) / 2);
				var Height = aContext.Font?.Height / aContext.Scale ?? 20;
				var Style = Panel.GetStyle(() => mUIText.tStyle.Default).Resolve(Panel) with { Height = Height };
				var Count = $"Compiled: {aProgress.Completed} / {aProgress.Total}";
				var Remaining = $"Remaining: {Math.Max(0, aProgress.Total - aProgress.Completed)}";
				var Current = aProgress.Current.Length > 0 ? "Current: " + aProgress.Current : aProgress.Completed == aProgress.Total ? "Ready" : "Preparing next shader";
				var Fraction = aProgress.Total == 0 ? 0 : Math.Clamp(aProgress.Completed / (tReal32)aProgress.Total, 0, 1);
				
				Root.Set(
					mUI.AddElementDraw(
						Panel,
						new mUICommands.tDrawGroup(
							(X, Y),
							(Width, 240),
							new("shader-loading"),
							[
								new mUICommands.tDrawText((0, 0), (Width, Height), "Loading GPU shaders", new(229, 235, 241), Font: Style.Font),
								new mUICommands.tDrawText((0, Height + 24), (Width, Height), Count, new(160, 195, 218), Font: Style.Font),
								new mUICommands.tDrawText((0, Height * 2 + 32), (Width, Height), Remaining, new(160, 195, 218), Font: Style.Font),
								new mUICommands.tFillRect((0, Height * 3 + 52), (Width, 12), new(37, 49, 60)),
								new mUICommands.tFillRect((0, Height * 3 + 52), (Width * Fraction, 12), new(36, 143, 201)),
								new mUICommands.tDrawText((0, Height * 3 + 80), (Width, Height), Style.Ellipsize(Current, Width), new(213, 222, 230), Font: Style.Font),
							],
							mUIAutomationShared.tNode.TextNode with { Id = new("shader-loading"), Text = "Loading GPU shaders | " + Count + " | " + Remaining + " | " + Current }
						)
					)
				);
			}
		);
	}
}