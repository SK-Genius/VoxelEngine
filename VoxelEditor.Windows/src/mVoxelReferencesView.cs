using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using ImGUI.SDL3;
using static mV2;
using static mV3;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static partial class mVoxelReferencesView
{
	internal sealed class tState
	{
		internal readonly mVoxelReferences.tSession Session = new();
		internal readonly Dictionary<mVoxelGroups.tNode, mVoxelSceneEditor.tLinked> Software = new();
		internal tBool ShowDock;
		internal tBool ShowList;
		internal tBool Multiple;
		internal tBool Range;
		internal tText AssetId = "";
		internal tText X = "0";
		internal tText Y = "0";
		internal tText Z = "0";
		internal tText Error = "";
		internal tReal32 Scroll;
		internal tReal32 ScrollMax;
		internal tInt64 LastRefresh;
	}
	internal static tBool Available(tWindowState aState) => aState.WorkspaceTab == mVoxelWorkspace.tTab.Document && aState.MeshImport == null && mVoxelEditorCommands.IsVoxelItem(aState);
	internal static void Open(tWindowState aState)
	{
		aState.References.ShowDock = true;
		mVoxelPanels.Select(aState, mVoxelPanels.tPanel.Assets);
		aState.References.ShowList = false;
		aState.ShowAssets = true;
		aState.Dock.Inspector = false;
		aState.Dock.LastScan = -1000;
		aState.RequestedFocus = new("dock-filter");
	}
	internal static void Add(tWindowState aState, tText aId)
	{
		var Asset = aState.Dock.Assets.FirstOrDefault(A => A.Id.Equals(aId, StringComparison.OrdinalIgnoreCase));
		if (Asset == null) { return; }
		
		Try(
			aState,
			() =>
			{
				aState.References.Session.Add(Asset.Path, aState.Editor.TargetBlock.GetSize());
				aState.References.ShowList = true;
				Sync(aState);
			}
		);
	}
	internal static void Refresh(tWindowState aState)
	{
		if (!Available(aState) || aState.Clock.ElapsedMilliseconds - aState.References.LastRefresh < 1000) { return; }
		aState.References.LastRefresh = aState.Clock.ElapsedMilliseconds;
		Try(aState, () => aState.References.Session.Refresh());
		var Current = aState.References.Session.Items.SelectMany(R => R.Parts).Select(P => P.Node).ToHashSet();
		foreach (var Node in aState.References.Software.Keys.Where(N => !Current.Contains(N)).ToArray()) { aState.References.Software.Remove(Node); }
	}
	internal static void Try(tWindowState aState, Action aAction)
	{
		try { aAction(); aState.References.Error = ""; }
		catch (Exception Error) when (Error is ArgumentException or System.IO.IOException or InvalidOperationException) { aState.References.Error = Error.Message; }
	}
	internal static void Sync(tWindowState aState)
	{
		var P = aState.References.Session.Selected().FirstOrDefault()?.Position ?? V3();
		aState.References.X = P.X.ToString(CultureInfo.InvariantCulture);
		aState.References.Y = P.Y.ToString(CultureInfo.InvariantCulture);
		aState.References.Z = P.Z.ToString(CultureInfo.InvariantCulture);
	}
	internal static void ApplyPosition(tWindowState aState)
	{
		var State = aState.References;
		if (!int.TryParse(State.X, out var X) || !int.TryParse(State.Y, out var Y) || !int.TryParse(State.Z, out var Z)) { State.Error = "Reference positions use whole voxels."; return; }
		Try(aState, () => { var Current = State.Session.Selected().FirstOrDefault()?.Position ?? V3(); State.Session.Translate(V3(X, Y, Z) - Current); Sync(aState); });
	}
	private static mVoxelReferences.tReference[] Visible(tWindowState aState) => Available(aState) && aState.Editor.DebugRenderMode == tDebugRenderMode.None
	? aState.References.Session.Items.Where(R => R.Alpha > 0).Concat(mVoxelAnimationEditor.Ghosts(aState)).ToArray() : [];

	internal static tInt32 PrepareGpu(tWindowState aState, mGpuResidentRenderer.tRenderer aRenderer, tV2 aSize)
	{
		var Layers = Visible(aState);
		
		for (var I = 0; I < Layers.Length; I++)
		{
			aRenderer.Begin(aState.Editor.RenderEnv.Camera, aState.Editor.RenderEnv.LightDirection, aSize, V2(), V2(), V3(), tShadowMode.Off);
			
			foreach (var Part in mVoxelReferences.Placed(Layers[I]))
			{
				var Asset = aRenderer.GetAsset(Part.Node.Voxels!, Part.Node.Modified);
				var Item = Part.Item;
				aRenderer.Queue(Asset, mVoxelEnvironment.Orientation(Item), V3(Item.Position[0], Item.Position[1], Item.Position[2]) - aState.Editor.ViewCenter, 0, mVoxelEnvironment.Colors(Item, Part.Node.Voxels!), aSmoothing: aState.Editor.RenderEnv.SmoothingEnabled);
			}
			
			aRenderer.Render(0, tDebugRenderMode.None, false, aState.Editor.ViewCenter, 0, false);
			aRenderer.StoreReferenceLayer(I, Layers.Length, Layers[I].Alpha, Layers[I].Tint);
		}
		
		return Layers.Length;
	}

	internal static void Software(tWindowState aState, tBool[]? aSelected)
	{
		var References = Visible(aState);
		if (References.Length == 0) { return; }
		var Size = aState.Editor.Canvas.Size;
		var Layers = new List<(tSprite Canvas, tInt32[] Pixels, tInt32 Alpha, tV3 Tint)>();
		
		foreach (var Reference in References)
		{
			var Env = aState.Editor.RenderEnv;
			Env.DepthOutlineThreshold = 0;
			Env.DepthOutlineCursor = null;
			Env.PointLighting = null;
			var Canvas = CreateSprite(Size)._Clear();
			var Shadow = CreateShadow(V2(), V2(), tShadowMode.Off);
			var Items = new List<(tV3 Pos, tBlock Block)>();
			
			foreach (var Part in mVoxelReferences.Placed(Reference))
			{
				if (!aState.References.Software.TryGetValue(Part.Node, out var Linked))
				{
					Linked = new() { Asset = Part.Node.Asset, Voxels = Part.Node.Voxels!, Modified = Part.Node.Modified };
					aState.References.Software[Part.Node] = Linked;
				}
				
				var Render = mVoxelSceneEditor.RenderBlock(Linked, mVoxelEnvironment.Orientation(Part.Item));
				var Block = Render.Block;
				Block.CustomColors = mVoxelEnvironment.Colors(Part.Item, Linked.Voxels);
				Block.Smoothing &= Env.SmoothingEnabled;
				Items.Add((V3(Part.Item.Position[0], Part.Item.Position[1], Part.Item.Position[2]) + Render.Center - aState.Editor.ViewCenter, Block));
			}
			
			Env._DrawScene(Canvas, Shadow, Items, []);
			var Pixels = new tInt32[Size.X * Size.Y];
			Array.Fill(Pixels, -1);
			var Pin = GCHandle.Alloc(Pixels, GCHandleType.Pinned);
			
			try { Env._RenderToBuffer(Canvas, Shadow, Pin.AddrOfPinnedObject(), Size, tDebugRenderMode.None); }
			finally { Pin.Free(); }
			
			Layers.Add((Canvas, Pixels, Reference.Alpha / 25, Reference.Tint));
		}
		
		var Mouse = aState.Editor.MousePos;
		var HasCursor = Mouse.IsInRange(V2(5), Size - V2(6));
		Span<tInt32> Cursor = stackalloc tInt32[22];
		
		if (HasCursor)
		{
			for (var D = -5; D <= 5; D++) { Cursor[(D + 5) * 2] = aState.Pixels[Mouse.Y * Size.X + Mouse.X + D]; Cursor[(D + 5) * 2 + 1] = aState.Pixels[(Mouse.Y + D) * Size.X + Mouse.X]; }
		}
		
		for (var Y = 0; Y < Size.Y; Y++)
		for (var X = 0; X < Size.X; X++)
		{
			var I = Y * Size.X + X;
			var Model = aState.Editor.Canvas.Color[X, Y].IsEmpty() ? tInt16.MaxValue : aState.Editor.Canvas.Deep[X, Y];
			var C = V3(255);
			
			var PreviousDepth = tInt32.MaxValue;
			var PreviousIndex = -1;
			
			for (var Step = 0; Step <= Layers.Count; Step++)
			{
				var N = -1;
				var Depth = tInt32.MinValue;
				
				for (var Candidate = 0; Candidate <= Layers.Count; Candidate++)
				{
					var D = Candidate == Layers.Count ? Model : Layers[Candidate].Canvas.Color[X, Y].IsEmpty() ? tInt16.MaxValue : Layers[Candidate].Canvas.Deep[X, Y];
					if (D == tInt16.MaxValue || D > PreviousDepth || D == PreviousDepth && Candidate <= PreviousIndex) { continue; }
					if (D > Depth) { N = Candidate; Depth = D; }
				}
				
				if (N < 0) { break; }
				var Packed = (tNat32)(N == Layers.Count ? aState.Pixels[I] : Layers[N].Pixels[I]);
				var Color = V3((tInt32)((Packed >> 16) & 255), (tInt32)((Packed >> 8) & 255), (tInt32)(Packed & 255));
				if (N != Layers.Count) { Color = Color * Layers[N].Tint / 255; }
				var A = N == Layers.Count ? 4 : Layers[N].Alpha;
				if (N == Layers.Count && aSelected != null && !aSelected[I]) { A = 1; Color = mV3.Max(V3(), mV3.Min(V3(255), Color * 4 - V3(765))); }
				C = (Color * A + C * (4 - A)) / 4;
				PreviousDepth = Depth;
				PreviousIndex = N;
			}
			
			aState.Pixels[I] = unchecked((tInt32)(0xff000000u | (tNat32)(C.X << 16 | C.Y << 8 | C.Z)));
		}
		
		if (HasCursor)
		{
			for (var D = -5; D <= 5; D++) { aState.Pixels[Mouse.Y * Size.X + Mouse.X + D] = Cursor[(D + 5) * 2]; aState.Pixels[(Mouse.Y + D) * Size.X + Mouse.X] = Cursor[(D + 5) * 2 + 1]; }
		}
	}
}