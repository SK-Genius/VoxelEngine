using System;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using static mEvents;
using static mV2;
using static mV3;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class PaintChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext)
	{
		var Checks = 0;

		foreach (var Native in new[] { false, true })
		{
			var Voxels = mVoxelSprite.Create(8);
			
			for (var X = 2; X <= 6; X++)
			{
				for (var Y = 2; Y <= 6; Y++)
				{
					for (var Z = 2; Z <= 6; Z++)
					{
						Voxels[X, Y, Z] = RGB(2, 3, 1);
					}
				}
			}
			
			Voxels[3, 3, 6] = default;
			
			using var State = new tWindowState
			{
				ShowView = true,
				ShowLighting = true,
				ShowDebug = true,
				ShowObjects = true,
				ShowColorDefaults = true,
				Editor = mVoxelEditor.Create(V2(720, 640), 1),
				UIRenderer = aContext.Renderer,
			};
			
			mVoxelDocuments.Add(State, Voxels, null);
			
			if (Native)
			{
				ToggleRenderer(State);
				
				Check(
					State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer,
					"Paint checks require native GPU rendering."
				);
			}
			
			void Draw()
			{
				State.Editor.MousePos = V2(-1);
				mVoxelEditorUI.Draw(State, aContext, mUIInput.tSnapshot.Empty);
				NativeCapture.Read(State);
			}
			
			void Invoke(tText aId)
			{
				aContext.QueueUIAutomationRequest(new(new(aId), mUIAutomationShared.tAction.Invoke, null));
				Draw();
				Draw();
			}
			
			tNat8[] Bytes() => State.Editor.TargetBlock.Cast<tColor>().Select(a => a.Value).ToArray();
			tBool[] Occupancy() => State.Editor.TargetBlock.Cast<tColor>().Select(a => !a.IsEmpty()).ToArray();
			
			void Move(tV2 aP)
			{
				Update(State, new tMouseMove(aP));
			}
			
			void Click(tV2 aP, tKeys aButton = tKeys.MouseLeft)
			{
				Move(aP);
				Update(State, new tKeyDown(aButton));
				Update(State, new tKeyUp(aButton));
			}
			
			Draw();
			Invoke("edit-mode-Paint");
			
			Check(
				State.Editor.EditMode == mVoxelEditor.tEditMode.Paint && !mVoxelEditorFiles.IsDirty(State),
				"The Paint control did not switch mode without editing the document."
			);
			
			var Filled = Occupancy();

			var Surface = (
				from X in Enumerable.Range(0, State.Editor.Canvas.Size.X)
				from Y in Enumerable.Range(0, State.Editor.Canvas.Size.Y)
				let P = V2(X, Y)
				where !State.Editor.Canvas.Color[X, Y].IsEmpty() && State.Editor.Canvas.Deep[X, Y] != tInt16.MaxValue
				select (P, Normal: State.Editor.Canvas.Normal[X, Y])
			)
			.GroupBy(a => a.Normal)
			.Select(a => a.First())
			.ToArray();

			Check(Surface.Length == 3, "Paint fixture must expose all three visible face orientations.");

			foreach (var Face in Surface)
			{
				Draw();
				var P = Face.P;
				var Pos = State.Editor.Pick(P) + V3(4);
				var Before = Bytes();
				var Index = State.History.Index;
				State.Editor.SelectedColor = new() { Value = 255 };
				Click(P);
				
				Check(
					State.Editor.TargetBlock[Pos.X, Pos.Y, Pos.Z].Value == 255
					&& Before.Zip(Bytes()).Count(a => a.First != a.Second) == 1,
					$"Paint must recolor the picked voxel, including its material bits, rather than the adjacent voxel: native={Native}, normal={Face.Normal}, point={P}, picked={Pos}, start={State.Editor.StartPos3D}, value={State.Editor.TargetBlock[Pos.X, Pos.Y, Pos.Z].Value}, changed={Before.Zip(Bytes()).Count(a => a.First != a.Second)}."
				);
				
				Check(
					Filled.SequenceEqual(Occupancy()) && State.History.Index == Index + 1,
					"Paint changed geometry or did not create one undo step."
				);
				
				mVoxelHistory.Step(State);
				Check(Bytes().SequenceEqual(Before), "Paint undo did not restore the original voxel bytes.");
				mVoxelHistory.Step(State, true);
				
				Check(
					State.Editor.TargetBlock[Pos.X, Pos.Y, Pos.Z].Value == 255,
					"Paint redo lost the custom color/transparency bits."
				);
				
				mVoxelHistory.Step(State);
			}

			Draw();
			var Point = Surface[0].P;
			var Initial = Bytes();
			var Steps = State.History.Index;
			State.Editor.SelectedColor = default;
			Click(Point);
			
			Check(
				Bytes().SequenceEqual(Initial) && State.History.Index == Steps,
				"An empty paint color deleted a voxel or recorded a no-op."
			);
			
			State.Editor.SelectedColor = RGB(4, 0, 1);
			Draw();
			Click(V2(10));
			Click(Point, tKeys.MouseRight);
			
			Check(
				Bytes().SequenceEqual(Initial) && State.History.Index == Steps,
				"Painting the background or right-clicking changed geometry/history."
			);
			
			Draw();
			Move(Point);
			Update(State, new tKeyDown(tKeys.MouseLeft));
			Move(Point + V2(30, 15));
			Update(State, new tKeyDown(tKeys.Control | tKeys.Alt));
			Update(State, new tKeyUp(tKeys.MouseLeft));
			Update(State, new tKeyUp(tKeys.Control | tKeys.Alt));
			
			Check(
				Filled.SequenceEqual(Occupancy())
				&& !Bytes().SequenceEqual(Initial)
				&& State.History.Index == Steps + 1,
				"A shaped paint drag must recolor existing voxels and skip every empty cell."
			);
			
			var Tab = State.ActiveDocument;
			mVoxelDocuments.Add(State, mVoxelSprite.Create(4), null);
			mVoxelDocuments.Activate(State, Tab);
			Draw();
			
			Check(
				State.Editor.EditMode == mVoxelEditor.tEditMode.Paint,
				"Switching documents lost the selected edit mode."
			);
			
			Invoke("edit-mode-Build");
			Draw();
			State.Editor.SelectedColor = RGB(4, 0, 1);
			var BuildCanvas = State.Editor.Canvas;
			
			var BuildPoint = (
				from X in Enumerable.Range(0, BuildCanvas.Size.X)
				from Y in Enumerable.Range(0, BuildCanvas.Size.Y)
				where !BuildCanvas.Color[X, Y].IsEmpty() && BuildCanvas.Normal[X, Y] == Surface[0].Normal
				select V2(X, Y)
			).First();
			
			Click(BuildPoint);
			
			Check(
				State.Editor.EditMode == mVoxelEditor.tEditMode.Build
				&& Occupancy().Count(a => a) > Filled.Count(a => a),
				"Switching back to Build did not restore adding adjacent voxels."
			);
		}

		return Checks + SurfacePaintChecks.Run(aContext);
		
		void Check(tBool aCondition, tText aMessage)
		{
			if (!aCondition)
			{
				throw new Exception(aMessage);
			}
			
			Checks++;
		}
	}
}