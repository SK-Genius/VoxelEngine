using System;
using System.Linq;
using ImGUI.SDL3;
using SDL3;
using static mV2;
using static mV3;
using static mVoxelEditor;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class ClickChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext)
	{
		var Checks = 0;

		foreach (var Native in new[] { false, true })
		{
			using var State = new tWindowState
			{
				Editor = mVoxelEditor.Create(V2(720, 640), 1),
				UIRenderer = aContext.Renderer,
				ShowAssets = false,
			};
			
			var Voxels = mVoxelSprite.Create(8);
			
			for (var Z = 2; Z <= 6; Z++)
			{
				for (var Y = 2; Y <= 6; Y++)
				{
					for (var X = 2; X <= 6; X++)
					{
						Voxels[X, Y, Z] = RGB(2, 3, 1);
					}
				}
			}
			
			mVoxelDocuments.Add(State, Voxels, null);
			State.Editor.MousePos = V2(-1);
			State.Editor.Shadow.Mode = tShadowMode.Off;
			
			if (Native)
			{
				ToggleRenderer(State);
				
				Check(
					State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer,
					"Click checks require native GPU rendering."
				);
			}
			
			void Draw()
			{
				mVoxelEditorUI.Draw(State, aContext, mUIInput.tSnapshot.Empty);
				NativeCapture.Read(State);
			}
			
			tNat8[] Bytes() => State.Editor.TargetBlock.Cast<tColor>().Select(a => a.Value).ToArray();

			void Button(tBool aDown, tV2 aPixel)
			{
				State.ControlDown = true;
				var P = CanvasInput.At(aContext, State, aPixel);
				SDL.RenderCoordinatesToWindow(aContext.Renderer, P.X, P.Y, out var X, out var Y);
				
				var E = new SDL.Event
				{
					Type = (tNat32)(aDown ? SDL.EventType.MouseButtonDown : SDL.EventType.MouseButtonUp),
				};
				
				E.Button.Button = 1;
				E.Button.X = X;
				E.Button.Y = Y;
				State.Events.Enqueue(E);
			}

			void Motion(tV2 aPixel)
			{
				var P = CanvasInput.At(aContext, State, aPixel);
				SDL.RenderCoordinatesToWindow(aContext.Renderer, P.X, P.Y, out var X, out var Y);
				var E = new SDL.Event { Type = (tNat32)SDL.EventType.MouseMotion };
				E.Motion.X = X;
				E.Motion.Y = Y;
				State.Events.Enqueue(E);
			}

			void CheckPreview(tInt32[] aBefore, tV3 aTarget, tV2 aPointer, tText aContext)
			{
				var Camera = State.Editor.RenderEnv.Camera;
				var Size = State.Editor.Canvas.Size;
				var Pattern = V2(Camera.NormalPattern.GetLength(0), Camera.NormalPattern.GetLength(1));
				var Min = ((aTarget - State.Editor.ViewCenter) * Camera.M).XY() + ((Size - Pattern) >> 1) - V2(1);
				var Max = Min + Pattern + V2(2);
				var Outside = 0;

				for (var Y = 0; Y < Size.Y; Y++)
				{
					for (var X = 0; X < Size.X; X++)
					{
						if (aBefore[Y * Size.X + X] == State.Pixels[Y * Size.X + X])
						{
							continue;
						}
						
						if (
							V2(X, Y).IsInRange(Min, Max)
							|| X == aPointer.X && Math.Abs(Y - aPointer.Y) <= 5
							|| Y == aPointer.Y && Math.Abs(X - aPointer.X) <= 5
						)
						{
							continue;
						}
						
						Outside++;
					}
				}

				Check(
					Outside == 0,
					$"Stationary preview extended beyond one voxel and the cursor, pixels={Outside}: {aContext}"
				);
			}

			foreach (var Quadrant in Enumerable.Range(0, 4))
			{
				foreach (var Scale in new[] { 1, 2 })
				{
					State.Editor.RenderEnv.Dir =
					State.Editor.RenderEnv.Matrixes.GetLength(0) * Quadrant
					+ State.Editor.RenderEnv.Matrixes.GetLength(0) / 2;
					
					State.Editor.RenderEnv._SetScale(Scale)._Update();
					State.Editor.Zoom = 1;
					State.VoxelViewScale = Scale == 1 ? 1 : 3;
					State.Editor.ViewCenter = V3(1, -1, 1);
					State.Editor.MousePos = V2(-1);
					Draw();

					var Surface = (
						from X in Enumerable.Range(0, State.Editor.Canvas.Size.X)
						from Y in Enumerable.Range(0, State.Editor.Canvas.Size.Y)
						where
						!State.Editor.Canvas.Color[X, Y].IsEmpty()
						&& State.Editor.Canvas.Deep[X, Y] != tInt16.MaxValue
						select (P: V2(X, Y), Normal: State.Editor.Canvas.Normal[X, Y])
					)
					.GroupBy(a => a.Normal)
					.Select(a => a.First())
					.ToArray();

					Check(
						Surface.Length == 3,
						$"Click fixture must expose three face orientations: native={Native}, dir={State.Editor.RenderEnv.Dir}, directions={State.Editor.RenderEnv.Matrixes.GetLength(0)}, angle={State.Editor.RenderEnv.Angle}, normals={tText.Join(",", Surface.Select(a => a.Normal))}."
					);

					foreach (var Mode in new[] { tEditMode.Build, tEditMode.Erase })
					{
						foreach (var Face in Surface)
						{
							foreach (var Held in new[] { false, true })
							{
								foreach (
									var Modifiers in new[]
									{
										mEvents.tKeys.None,
										mEvents.tKeys.Shift | mEvents.tKeys.Control | mEvents.tKeys.Alt,
									}
								)
								{
									mVoxelEditorCommands.Tool(State, Mode);
									State.Editor.Keys = Modifiers;
									State.Editor.MousePos = V2(-1);
									State.Mouse = null;
									Draw();
									var Initial = Bytes();
									var Revision = State.Editor.Revision;
									var Steps = State.History.Index;
									var NextRevision = State.History.NextRevision;
									var BeforePreview = Held ? State.Pixels.ToArray() : Array.Empty<tInt32>();
									var Picked = State.Editor.Pick(Face.P);
									
									var Target =
									Picked
									+ (
										Mode == tEditMode.Build
										? GetNormal3D(Face.Normal, State.Editor.RenderEnv.Camera).Sign()
										: V3()
									);
									
									var Index = Target + V3(4);
									State.Editor.SelectedColor = RGB(4, 0, 1);
									
									var Context =
									$"native={Native}, quadrant={Quadrant}, scale={Scale}, mode={Mode}, normal={Face.Normal}, held={Held}, modifiers={Modifiers}";
									
									Button(true, Face.P);

									if (Held)
									{
										Draw();
										Draw();
										Draw();
										CheckPreview(BeforePreview, Target, Face.P, Context);
										Motion(Face.P + V2(12, 6));
										Draw();
										Motion(Face.P);
										Draw();
										
										CheckPreview(
											BeforePreview,
											Target,
											Face.P,
											Context + ", returned to mouse-down position"
										);
										
										Check(
											Bytes().SequenceEqual(Initial)
											&& State.Editor.Revision == Revision
											&& State.History.Index == Steps,
											"Holding a click changed voxels/history before release: " + Context
										);
									}

									Button(false, Face.P);
									Draw();
									Draw();
									var After = Bytes();
									var Changed = Initial.Zip(After).Count(a => a.First != a.Second);
									
									Check(
										Changed == 1,
										$"A stationary click must change exactly one voxel, changed={Changed}, start={State.Editor.StartPos3D}, target={Target}: {Context}"
									);
									
									Check(
										State.Editor.TargetBlock[Index.X, Index.Y, Index.Z]
										== (Mode == tEditMode.Build ? State.Editor.SelectedColor : default),
										"Click changed the wrong voxel: " + Context
									);
									
									Check(
										State.Editor.Revision == NextRevision + 1 && State.History.Index == Steps + 1,
										"Click must commit exactly once: " + Context
									);
									
									mVoxelHistory.Step(State);
									
									Check(
										Bytes().SequenceEqual(Initial),
										"Click undo did not restore the original bytes: " + Context
									);
									
									mVoxelHistory.Step(State, true);
									Check(Bytes().SequenceEqual(After), "Click redo changed the result: " + Context);
									mVoxelHistory.Step(State);
								}
							}

							mVoxelEditorCommands.Tool(State, Mode);
							State.Editor.MousePos = V2(-1);
							State.Mouse = null;
							Draw();
							var DragBefore = Bytes();
							var DragSteps = State.History.Index;
							
							var DragStart =
							State.Editor.Pick(Face.P)
							+ (
								Mode == tEditMode.Build
								? GetNormal3D(Face.Normal, State.Editor.RenderEnv.Camera).Sign()
								: V3()
							);
							
							var DragDelta = Face.Normal switch
							{
								(0, 0) => V3(DragStart.X < 0 ? 2 : -2, 0, 0),
								(0, _) => V3(DragStart.X < 0 ? 2 : -2, 0, 0),
								_ => V3(0, DragStart.Y < 0 ? 2 : -2, 0),
							};
							
							var DragPixel = Face.P + (DragDelta * State.Editor.RenderEnv.Camera.M).XY();
							Button(true, Face.P);
							Draw();
							Motion(DragPixel);
							Draw();
							Button(false, DragPixel);
							Draw();
							var DragAfter = Bytes();
							var Expected = (tNat8[])DragBefore.Clone();

							for (var I = 0; I <= 2; I++)
							{
								var P = DragStart + DragDelta * I / 2 + V3(4);
								
								Expected[(P.X * 8 + P.Y) * 8 + P.Z] =
								Mode == tEditMode.Build ? State.Editor.SelectedColor.Value : (tNat8)0;
							}

							Check(
								DragAfter.SequenceEqual(Expected) && State.History.Index == DragSteps + 1,
								$"Dragging must select the three voxels between anchored endpoints: native={Native}, quadrant={Quadrant}, scale={Scale}, mode={Mode}, normal={Face.Normal}, start={DragStart}, delta={DragDelta}, changed={DragBefore.Zip(DragAfter).Count(a => a.First != a.Second)}."
							);
							
							mVoxelHistory.Step(State);
							Check(Bytes().SequenceEqual(DragBefore), "Undo did not restore the complete drag.");
						}
					}
				}
			}

			mVoxelDocuments.Add(State, mVoxelSprite.Create(8), null);
			State.Editor.MousePos = V2(-1);
			State.Mouse = null;
			Draw();
			var EmptyPixel = State.Editor.Canvas.Size / 2;
			Button(true, EmptyPixel);
			Draw();
			Draw();
			Button(false, EmptyPixel);
			Draw();
			
			Check(
				Bytes().Count(a => a != 0) == 1 && State.History.Index == 1,
				"A stationary click in an empty model must create exactly one voxel."
			);
			
			mVoxelHistory.Step(State);
			Check(Bytes().All(a => a == 0), "Undo must restore the empty model.");
		}

		return Checks;
		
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