using System.Collections.Immutable;
using System.IO;
using static mEvents;
using static mHotReload;
using static mMath;
using static mStd;
using static mV2;
using static mV3;
using static mVoxelRenderer;

public static class mVoxelEditor
{
	public static readonly tNat8 c000p = 0;
	public static readonly tNat8 c100p = 4;

	public static tColor R = RGB(c100p, c000p, c000p);
	public static tColor T = RGBA(c100p, c100p, c100p, true);

	public static tBlock EmptyBlock = CreateBlock(V3().CreateArray<tColor>());

	public static tBlock OneTransparentBlock = CreateBlock(
		new tColor[1, 1, 1]
		{
			{
				{ T },
			},
		}
	);

	public static tBlock XAxis = CreateBlock(
		new tColor[9, 1, 1]
		{
			{
				{ T },
			},
			{
				{ T },
			},
			{
				{ T },
			},
			{
				{ T },
			},
			{
				{ T },
			},
			{
				{ T },
			},
			{
				{ T },
			},
			{
				{ T },
			},
			{
				{ T },
			},
		}
	);

	public static tBlock YAxis = CreateBlock(
		new tColor[1, 9, 1]
		{
			{
				{ T },
				{ T },
				{ T },
				{ T },
				{ T },
				{ T },
				{ T },
				{ T },
				{ T },
			},
		}
	);

	public static tBlock ZAxis = CreateBlock(
		new tColor[1, 1, 9]
		{
			{
				{ T, T, T, T, T, T, T, T, T },
			},
		}
	);

	public enum tEditMode
	{
		Build,
		Paint,
		Erase,
		Pick,
	}

	public struct tEditorState
	{
		public tInt32 Zoom = 1;
		public tEditMode EditMode;
		public mVoxelZoom.tZoomMode ZoomMode;
		public tDebugRenderMode DebugRenderMode;
		public tBool ShowSmoothing;
		public tRenderEnv RenderEnv;
		public tSprite Canvas;

		public tColor[,,] TargetBlock = new tColor[0, 0, 0];
		public tInt64 Revision;
		public tShadow Shadow;
		public tV3 Pos3D;
		public tV2 MousePos;
		public tKeys Keys;
		public tKeys KeysUpdated;
		public tColor SelectedColor = R;
		public tAxis SelectedAxis;
		public tV3 StartPos3D;
		public tV2 StartMousePos;
		public tV3 ViewCenter;

		public tHotReload<tEditorDLL> HotReload = new(new FileInfo("./VoxelEditor.HotReload.dll"));

		public tEditorState() { }
	}

	public static tEditorState Create(tV2 aCanvasSize, tInt32 aZoom, tBool aAllocateCanvas = true)
	{
		var BlockSize = 32;

		var RenderEnv = CreateEnv();

		RenderEnv._SetScale(1)._SetLightDirection(V3(0, 0, BlockSize))._Update();

		var TargetSize = V3(BlockSize);
		var TargetBlock = TargetSize.CreateArray<tColor>();

		for (var Z = (tNat8)0; Z < TargetSize.Z; Z += 1)
		{
			for (var Y = (tNat8)0; Y < TargetSize.Y; Y += 1)
			{
				for (var X = (tNat8)0; X < TargetSize.X; X += 1)
				{
					TargetBlock[X, Y, Z] = RGB((tNat8)(X % 5), (tNat8)(Y % 5), (tNat8)(Z % 5));
				}
			}
		}

		return new tEditorState
		{
			RenderEnv = RenderEnv,
			Shadow = CreateShadow(V2(), V2(), tShadowMode.Soft),
			Zoom = aZoom,
			Canvas = CreateSprite(V2(aCanvasSize.X, aCanvasSize.Y) / aZoom, aAllocateCanvas),
			TargetBlock = TargetBlock,

			DebugRenderMode = default,
		};
	}

	public static tAxis BackgroundAxis(this tCamera aCamera) => GetMainAxis(aCamera.GetRayFromScreen(V2()).Dir).Axis;

	public static tV3 SelectionEnd(this ref tEditorState aEditor)
	{
		var Start = aEditor.StartPos3D;
		
		if (aEditor.MousePos == aEditor.StartMousePos)
		{
			return Start;
		}

		var (A, B) = aEditor.SelectedAxis switch
		{
			tAxis.X => (tV3.cY, tV3.cZ),
			tAxis.Y => (tV3.cX, tV3.cZ),
			tAxis.Z => (tV3.cX, tV3.cY),
			_ => (V3(), V3()),
		};

		var Camera = aEditor.RenderEnv.Camera;
		var U = (A * Camera.M).XY();
		var V = (B * Camera.M).XY();
		var Det = U.X * V.Y - U.Y * V.X;
		
		if (Det == 0)
		{
			return Start;
		}
		
		// Anchor the selection at mouse-down and invert only the movement in its
		// plane. Round once, after inversion, so voxel-sized drags stay exact.
		var D = (aEditor.MousePos - aEditor.StartMousePos) * Camera.Step;
		return Start + A * Div(D.X * V.Y - D.Y * V.X, Det) + B * Div(U.X * D.Y - U.Y * D.X, Det);
	}

	public static tV3 Pick(this ref tEditorState aEditor, tV2 aPixel)
	{
		if (!aPixel.IsInRange(V2(), aEditor.Canvas.Size - V2(1)))
		{
			return V3();
		}
		
		var Pos = aEditor.RenderEnv.To3D(aEditor.Canvas, aPixel);

		if (
			aEditor.RenderEnv.GetPixel(aEditor.Canvas, aPixel).Depth == tInt16.MaxValue
			&& aEditor.RenderEnv.Camera.TryGet3DPos(
				aEditor.RenderEnv.Camera.BackgroundAxis(),
				aPixel - (aEditor.Canvas.Size >> 1),
				-aEditor.ViewCenter,
				out var PlanePos
			)
		)
		{
			return PlanePos + aEditor.ViewCenter;
		}

		return Pos + aEditor.ViewCenter;
	}

	public static ref tEditorState Update(this ref tEditorState aEditorState, iEvent aEvent)
	{
		try
		{
			if (aEditorState.HotReload.HasNewDLL)
			{
				aEditorState.HotReload._LoadDLL();
			}

			return ref aEditorState.HotReload.DLL.Update(ref aEditorState, ImmutableStack.Create(aEvent));
		}
		catch (System.Exception e)
		{
			System.Console.WriteLine(e);
			return ref aEditorState;
		}
	}

	public static ref tEditorState Render(ref tEditorState aEditorState)
	{
		try
		{
			if (aEditorState.HotReload.HasNewDLL)
			{
				aEditorState.HotReload._LoadDLL();
			}

			return ref aEditorState.HotReload.DLL.Render(ref aEditorState);
		}
		catch (System.Exception e)
		{
			// Let the host retry the frame in software when a GPU operation fails.
			if (
				aEditorState.RenderEnv.Renderer != null
				&& e is System.InvalidOperationException or System.NotSupportedException
			)
			{
				throw;
			}
			
			System.Console.WriteLine(e);
			return ref aEditorState;
		}
	}

	public class tEditorDLL
	{
		public required tMeth<tEditorState, ImmutableStack<iEvent>> Update;
		public required tMeth<tEditorState> Render;
	}
}