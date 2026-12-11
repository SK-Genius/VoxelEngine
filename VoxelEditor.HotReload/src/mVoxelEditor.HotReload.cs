using System.Collections.Immutable;
using static mEvents;
using static mV2;
using static mV3;
using static mVoxelEditor;
using static mVoxelRenderer;

public static class mVoxelEditor_HotReload
{
	public static ref tEditorState Update(ref tEditorState aEditorState, ImmutableStack<iEvent> aEvents)
	{
		var Size = aEditorState.TargetBlock.GetSize();
		var SizeHalf = Size >> 1;
		var Changed = false;

		foreach (var Event in aEvents)
		{
			aEditorState.KeysUpdated = default;

			switch (Event)
			{
				case tKeyDown(var Key):
				{
					aEditorState.Keys |= Key;
					aEditorState.KeysUpdated |= Key;
					break;
				}
				case tKeyUp(var Key):
				{
					aEditorState.Keys &= ~Key;
					aEditorState.KeysUpdated |= Key;
					break;
				}
				case tMouseMove(var New):
				{
					aEditorState.MousePos = New;
					aEditorState.Pos3D = aEditorState.Pick(New);
					break;
				}
				case tMouseScroll(var Count):
				{
					mVoxelZoom.Step(ref aEditorState, Count);
					break;
				}
				default:
				{
					break;
				}
			}

			var Paint = aEditorState.EditMode == tEditMode.Paint;

			if (aEditorState.KeysUpdated.HasFlag(tKeys.MouseLeft))
			{
				if (aEditorState.Keys.HasFlag(tKeys.MouseLeft))
				{
					aEditorState.StartPos3D = aEditorState.Pos3D;
					aEditorState.StartMousePos = aEditorState.MousePos;
					var P2D = aEditorState.MousePos;
					var Pixel = aEditorState.RenderEnv.GetPixel(aEditorState.Canvas, P2D);
					var N = Pixel.Normal;

					if (Paint && (Pixel.Depth == tInt16.MaxValue || Pixel.Color.IsEmpty()))
					{
						aEditorState.SelectedAxis = tAxis._;
					}
					else if (Pixel.Depth == tInt16.MaxValue)
					{
						aEditorState.SelectedAxis = aEditorState.RenderEnv.Camera.BackgroundAxis();
					}
					else
					switch (N)
					{
						case (0, 0):
						{
							aEditorState.SelectedAxis = tAxis.Z;
							
							if (!Paint)
							{
								aEditorState.StartPos3D += GetNormal3D(N, aEditorState.RenderEnv.Camera).Sign();
							}
							
							break;
						}
						case (var X, 0):
						{
							aEditorState.SelectedAxis = tAxis.X;
							
							if (!Paint)
							{
								aEditorState.StartPos3D += V3(X.Sign(), 0, 0);
							}
							
							break;
						}
						case (0, var Y):
						{
							aEditorState.SelectedAxis = tAxis.Y;
							
							if (!Paint)
							{
								aEditorState.StartPos3D -= V3(0, Y.Sign(), 0);
							}
							
							break;
						}
					}
				}
				else if (aEditorState.SelectedAxis != tAxis._)
				{
					var Start3D = aEditorState.StartPos3D;
					var End3D = aEditorState.SelectionEnd();

					if (Paint)
					{
						var Picked = aEditorState.Pos3D;
						
						var SamePlane = aEditorState.SelectedAxis switch
						{
							tAxis.X => Picked.X == Start3D.X,
							tAxis.Y => Picked.Y == Start3D.Y,
							tAxis.Z => Picked.Z == Start3D.Z,
							_ => false,
						};
						
						var Pixel = aEditorState.RenderEnv.GetPixel(aEditorState.Canvas, aEditorState.MousePos);
						
						if (SamePlane && Pixel.Depth != tInt16.MaxValue && !Pixel.Color.IsEmpty())
						{
							End3D = Picked;
						}
					}

					if (aEditorState.Keys.HasFlag(tKeys.Shift))
					{
						var D = End3D - Start3D;

						var D_ = aEditorState.SelectedAxis switch
						{
							tAxis.X => D.Sign() * V3(D.Abs().YZ().Min()),
							tAxis.Y => D.Sign() * V3(D.Abs().XZ().Min()),
							tAxis.Z => D.Sign() * V3(D.Abs().XY().Min()),
							_ => throw new System.InvalidOperationException("No voxel selection plane."),
						};

						End3D = Start3D + D_;
					}

					if (aEditorState.Keys.HasFlag(tKeys.Control))
					{
						Start3D -= End3D - Start3D;
					}

					var Min = mV3.Min(Start3D, End3D) + SizeHalf;
					var Max = mV3.Max(Start3D, End3D) + SizeHalf;

					var C = (Max + Min) >> 1;
					var R = mV3.Max((Max - Min) >> 1, V3(1));

					for (var X = Min.X; X <= Max.X; X += 1)
					{
						for (var Y = Min.Y; Y <= Max.Y; Y += 1)
						{
							for (var Z = Min.Z; Z <= Max.Z; Z += 1)
							{
								var Pos = V3(X, Y, Z);

								if (Pos.IsInRange(V3(), Size - V3(1)))
								{
									if (
										!aEditorState.Keys.HasFlag(tKeys.Alt)
										|| (100 * (Pos - C).Abs() / R).Length2() <= 100 * 100
									)
									{
										ref var Voxel = ref aEditorState.TargetBlock[Pos.X, Pos.Y, Pos.Z];
										
										if (
											(!Paint || !Voxel.IsEmpty() && !aEditorState.SelectedColor.IsEmpty())
											&& Voxel != aEditorState.SelectedColor
										)
										{
											Voxel = aEditorState.SelectedColor;
											Changed = true;
										}
									}
								}
							}
						}
					}

					// Reset
					aEditorState.SelectedAxis = tAxis._;
				}
			}

			// Drag out a rectangle to erase (Control is only checked on release).
			if (!Paint && aEditorState.KeysUpdated.HasFlag(tKeys.MouseRight))
			{
				if (aEditorState.Keys.HasFlag(tKeys.MouseRight))
				{
					aEditorState.StartPos3D = aEditorState.Pos3D;
					aEditorState.StartMousePos = aEditorState.MousePos;
					var Pixel = aEditorState.RenderEnv.GetPixel(aEditorState.Canvas, aEditorState.MousePos);
					var N = Pixel.Normal;

					aEditorState.SelectedAxis = N switch
					{
						(0, 0) => tAxis.Z,
						(_, 0) => tAxis.X,
						(0, _) => tAxis.Y,
						_ => tAxis._,
					};

					if (Pixel.Depth == tInt16.MaxValue)
					{
						aEditorState.SelectedAxis = aEditorState.RenderEnv.Camera.BackgroundAxis();
					}
				}
				else
				{
					var Start3D = aEditorState.StartPos3D;
					var End3D = aEditorState.SelectionEnd();

					if (aEditorState.Keys.HasFlag(tKeys.Shift))
					{
						var D = End3D - Start3D;

						var D_ = aEditorState.SelectedAxis switch
						{
							tAxis.X => D.Sign() * V3(D.Abs().YZ().Min()),
							tAxis.Y => D.Sign() * V3(D.Abs().XZ().Min()),
							tAxis.Z => D.Sign() * V3(D.Abs().XY().Min()),
							_ => throw new System.InvalidOperationException("No voxel selection plane."),
						};

						End3D = Start3D + D_;
					}

					if (aEditorState.Keys.HasFlag(tKeys.Control))
					{
						Start3D -= End3D - Start3D;
					}

					var Min = mV3.Min(Start3D, End3D) + SizeHalf;
					var Max = mV3.Max(Start3D, End3D) + SizeHalf;

					var C = (Max + Min) >> 1;
					var R = mV3.Max((Max - Min) >> 1, V3(1));

					for (var X = Min.X; X <= Max.X; X += 1)
					{
						for (var Y = Min.Y; Y <= Max.Y; Y += 1)
						{
							for (var Z = Min.Z; Z <= Max.Z; Z += 1)
							{
								var Pos = V3(X, Y, Z);

								if (Pos.IsInRange(V3(), Size - V3(1)))
								{
									if (
										!aEditorState.Keys.HasFlag(tKeys.Alt)
										|| (100 * (Pos - C).Abs() / R).Length2() <= 100 * 100
									)
									{
										ref var Voxel = ref aEditorState.TargetBlock[Pos.X, Pos.Y, Pos.Z];
										
										if (Voxel != default)
										{
											Voxel = default;
											Changed = true;
										}
									}
								}
							}
						}
					}

					// Reset
					aEditorState.SelectedAxis = tAxis._;
				}
			}
		}

		if (Changed)
		{
			aEditorState.Revision += 1;
		}
		
		return ref aEditorState;
	}

	public static ref tEditorState Render(ref tEditorState aEditorState)
	{
		var RenderEnv = aEditorState.RenderEnv;
		var Canvas = aEditorState.Canvas._Clear();

		if (RenderEnv.HotReload.HasNewDLL)
		{
			RenderEnv.HotReload._LoadDLL();
		}

		var Shadow = CreateShadow(
			aEditorState.Shadow.Mode != tShadowMode.Off && RenderEnv.HasDirectionalLight
			? GetShadowSize(3 * aEditorState.TargetBlock.GetSize(), RenderEnv.LightDirection) : V2(),
			V2(),
			aEditorState.Shadow.Mode
		)
		._Clear();

		Shadow.Origin = aEditorState.ViewCenter;

		{ // targetBlock
			var Block = CreateBlock(aEditorState.TargetBlock);
			Block.Smoothing &= aEditorState.ShowSmoothing && RenderEnv.SmoothingEnabled;
			RenderEnv._DrawTo(Canvas, Shadow, Block, -aEditorState.ViewCenter);
		}

		var P2D = aEditorState.MousePos;
		var P3D = V3();

		var Size = aEditorState.TargetBlock.GetSize();
		var SizeHalf = Size >> 1;

		if (
			aEditorState.EditMode is not (tEditMode.Paint or tEditMode.Pick)
			&& (aEditorState.Keys.HasFlag(tKeys.MouseLeft) || aEditorState.Keys.HasFlag(tKeys.MouseRight))
		)
		{
			// Remove Area Marker

			var Start3D = aEditorState.StartPos3D;
			var End3D = aEditorState.SelectionEnd();

			if (aEditorState.Keys.HasFlag(tKeys.Shift))
			{
				var D = End3D - Start3D;

				var D_ = aEditorState.SelectedAxis switch
				{
					tAxis.X => D.Sign() * V3(D.Abs().YZ().Min()),
					tAxis.Y => D.Sign() * V3(D.Abs().XZ().Min()),
					tAxis.Z => D.Sign() * V3(D.Abs().XY().Min()),
					_ => throw new System.InvalidOperationException("No voxel selection plane."),
				};

				End3D = Start3D + D_;
			}

			if (aEditorState.Keys.HasFlag(tKeys.Control))
			{
				Start3D -= End3D - Start3D;
			}

			var Min = mV3.Min(Start3D, End3D) + SizeHalf;
			var Max = mV3.Max(Start3D, End3D) + SizeHalf;

			var Map_ = System.Collections.Immutable.ImmutableList.Create<(tV3, tBlock)>();

			var C = (Max + Min) >> 1;
			var R = mV3.Max((Max - Min) >> 1, V3(1));

			for (var X = Min.X; X <= Max.X; X += 1)
			{
				for (var Y = Min.Y; Y <= Max.Y; Y += 1)
				{
					for (var Z = Min.Z; Z <= Max.Z; Z += 1)
					{
						var Pos = V3(X, Y, Z);

						if (Pos.IsInRange(V3(), Size - V3(1)))
						{
							if (
								!aEditorState.Keys.HasFlag(tKeys.Alt)
								|| (100 * (Pos - C).Abs() / R).Length2() <= 100 * 100
							)
							{
								Map_ = Map_.Add((Pos - SizeHalf, OneTransparentBlock));
							}
						}
					}
				}
			}

			foreach (var (Pos, Block) in Map_)
			{
				RenderEnv._DrawTo(Canvas, Shadow, Block, Pos - aEditorState.ViewCenter);
			}
		}
		else if (aEditorState.EditMode is not (tEditMode.Paint or tEditMode.Pick))
		{ // Axis Marker
			var X_ = XAxis;
			var Y_ = YAxis;
			var Z_ = ZAxis;
			var HasSurface = false;

			if (P2D.IsInRange(V2(), aEditorState.Canvas.Size - V2(1)))
			{
				P3D = aEditorState.Pick(P2D);
				HasSurface = aEditorState.Canvas.Deep[P2D.X, P2D.Y] != tInt16.MaxValue;

				var N = aEditorState.Canvas.Normal[P2D.X, P2D.Y];

				switch (N)
				{
					case (0, 0):
					{
						Z_ = EmptyBlock;
						break;
					}
					case (_, 0):
					{
						X_ = EmptyBlock;
						break;
					}
					case (0, _):
					{
						Y_ = EmptyBlock;
						break;
					}
				}
			}

			var Map_ = System.Collections.Immutable.ImmutableList.Create<(tV3, tBlock)>();

			if (HasSurface && P3D.IsInRange(V3(-3 * (32 / 2)), V3(3 * (32 / 2))))
			{
				for (var I = -2; I <= 2; I += 1)
				{
					Map_ = Map_.Add((V3(8 * I, P3D.Y, P3D.Z), X_));
					Map_ = Map_.Add((V3(P3D.X, 8 * I, P3D.Z), Y_));
					Map_ = Map_.Add((V3(P3D.X, P3D.Y, 8 * I), Z_));
				}
			}

			foreach (var (Pos, Block) in Map_)
			{
				RenderEnv._DrawTo(Canvas, Shadow, Block, Pos - aEditorState.ViewCenter);
			}
		}

		{ // Mouse
			var Color = RGB(c100p, c000p, c100p);

			if (P2D.IsInRange(V2(5), Canvas.Size - V2(5 + 1)))
			{
				for (var I = -5; I <= 5; I += 1)
				{
					Canvas.Color[P2D.X + I, P2D.Y] = Color;
					Canvas.Color[P2D.X, P2D.Y + I] = Color;
				}
			}
		}

		aEditorState.Shadow = Shadow;

		return ref aEditorState;
	}

	public static tEditorDLL Create() => new tEditorDLL { Render = Render, Update = Update };
}