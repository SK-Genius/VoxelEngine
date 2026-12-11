using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ImGUI;
using ImGUI.SDL3;
using static mV2;
using static mV3;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static partial class mVoxelSceneEditor
{
	internal sealed class tLinked
	{
		public required mVoxelAssets.tAsset Asset;
		public required tColor[,,] Voxels;
		public tInt64 Modified;
		public mVoxelEnvironment.tEnvironment? Group;
		public mVoxelAnimation.tClip? Animation;
		public tInt32 FrameIndex;
		public tReal64 AnimationStarted = -1;
		public readonly Dictionary<tInt32, tLinked> FrameVariants = new();
		public tLinked? RenderSource;
		public (mVoxelEnvironment.tInstance Item, tLinked Linked, tText Path)[]? GroupParts;
		public readonly Dictionary<tInt32, tBlock> Blocks = new();
		public readonly Dictionary<tInt32, (mV3.tV3 Min, mV3.tV3 Max)> Bounds = new();
		public readonly Dictionary<tInt32, (tBlock Block, mV3.tV3 Center)> RenderBlocks = new();
		public readonly Dictionary<(tInt32 Limit, tInt32 Orientation), tLinked> HeightCuts = new();
	}

	internal sealed class tSceneState
	{
		public mVoxelEnvironment.tEnvironment Data = new();
		public mVoxelMetrics.tMetrics Metrics => mVoxelMetrics.For(this.Data);
		public readonly Dictionary<tText, tLinked> Linked = new(StringComparer.OrdinalIgnoreCase);
		public readonly Dictionary<(tText Id, tInt32 Orientation), (tV3 Min, tV3 Max)> KnownBounds = new();
		public mVoxelGroups.tLibrary? GroupLibrary;
		public mVoxelEnvironment.tEnvironment? ExpandedData;
		public tInt32[]? ExpandedOwners;
		public readonly Dictionary<mVoxelEnvironment.tInstance, tLinked> ExpandedLinks = new();
		public tInt32? ExpandedStamp;
		public tText Error = "";
		public tText SourceError = "";
		public tInt32 Selected = -1;
		public readonly HashSet<tInt32> Selection = new();
		public readonly Dictionary<tInt32, mVoxelEnvironment.tInstance> DragItems = new();
		public (tInt32 Yaw, tInt32 Pitch, tInt32 Fine) DragRotation;
		public tText AssetId = "";
		public tText ColorKey = "";
		public tText X = "0";
		public tText Y = "0";
		public tText Z = "0";
		public tInt32 Rotation;
		public tInt32 Tilt;
		public tBool MirrorX;
		public tBool MirrorY;
		public tBool PlaceMode;
		public tBool Dragging;
		public tBool Panning;
		public mV3.tV3 DragOrigin;
		public mV3.tV3? DragStart;
		public tInt32 DragHeight;
		public tInt32 DragSource;
		public tInt64 DragRevision;
		public tShadowMode ShadowMode = tShadowMode.Soft;
		public mV3.tV3 Center;
		public tReal32 Zoom = 1;
		public tBool NeedsFit = true;
		public tInt32 InstancePage;
		public tInt32 GridStep;
		public tInt32 BaseHeight;
		public tInt32? ViewFloor;
		public tText BaseHeightText = "0";
		public tText FloorNumberText = "0";
		public tBool ShowAll = true;
		public tInt64 LastScan = -1000;
		public tText LightBrightness = "2";
		public readonly mVoxelLightingUI.tPicker LightPicker = new();
		public tPointLightCache? LightCache;
		public mPointLighting.tFrame? Lighting;
		public tInt32 LightingStamp;
		public tRenderEnv ViewEnvironment;
	}

	internal static void Reload(tWindowState aState)
	{
		var Scene = aState.Scene!;
		Scene.LastScan = aState.Clock.ElapsedMilliseconds;
		mVoxelMissingAssets.Remember(Scene);
		var Errors = new List<tText>();

		try
		{
			var Assets = mVoxelAssets.Index(aState.File.AssetsDirectory);
			Scene.GroupLibrary ??= new(Assets);
			Scene.GroupLibrary.Refresh(Assets);

			foreach (
				var Id in Scene
				.Data.Assets.Append(Scene.AssetId)
				.Where(a => a.Length > 0)
				.Distinct(StringComparer.OrdinalIgnoreCase)
			)
			{
				try
				{
					Scene.GroupLibrary.Load(Id);
				}
				catch (Exception Error)
				when (Error is IOException or InvalidDataException or UnauthorizedAccessException)
				{
					Scene.Linked.Remove(Id);
					Errors.Add(Id + ": " + Error.Message);
				}
			}
			
			foreach (var (Id, Node) in Scene.GroupLibrary.Nodes)
			{
				if (!Assets.ContainsKey(Id) || Errors.Any(a => a.StartsWith(Id + ":", StringComparison.OrdinalIgnoreCase)))
				{
					continue;
				}
				
				if (
					!Scene.Linked.TryGetValue(Id, out var Existing) || Existing.Modified != Node.Modified
					|| Existing.Asset.Path != Node.Asset.Path || Node.Voxels != null && !ReferenceEquals(Existing.Voxels, Node.Voxels)
				)
				{
					Scene.Linked[Id] = new() {
						Asset = Node.Asset,
						Modified = Node.Modified,
						Voxels = Node.Voxels ?? new tColor[0, 0, 0],
						Group = Node.Group,
						Animation = Node.Animation
					};
				}
			}
			
			foreach (var Linked in Scene.Linked.Values.Where(a => a.Group != null).ToArray())
			{
				try
				{
					Linked.GroupParts = Scene.GroupLibrary.Expand(Linked.Group!)
					.Select(a => (a.Item, a.Id == null ? LightMarker : Scene.Linked[a.Id], a.Path)).ToArray();
					
					Linked.Bounds.Clear();
				}
				catch (Exception Error) when (Error is IOException or InvalidDataException or KeyNotFoundException)
				{
					Scene.Linked.Remove(Linked.Asset.Id);
					Errors.Add(Linked.Asset.Id + ": " + Error.Message);
				}
			}
			
			Scene.ExpandedStamp = null;
		}
		catch (Exception Error) when (Error is IOException or InvalidDataException or UnauthorizedAccessException)
		{
			Scene.Linked.Clear();
			Errors.Add(Error.Message);
		}

		var PreviousSourceError = Scene.SourceError;
		Scene.SourceError = tText.Join(" | ", Errors);
		
		if (Scene.Error == PreviousSourceError)
		{
			Scene.Error = Scene.SourceError;
		}

		if (aState.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer Native)
		{
			// Opening another document replaces the active source working set.
			// Release the previous frame's cache pins before preloading its bounds.
			Native.BeginAssetLoad();

			foreach (var Linked in Scene.Linked.Values)
			{
				if (Linked.Group != null) { continue; }
				var Asset = Native.GetAsset(Linked.Voxels, Linked.Modified);
				
				for (var Rotation = 0; Rotation < 96; Rotation += 1)
				{
					Linked.Bounds[Rotation] = Asset.Bounds(Rotation);
				}
			}
		}
	}

	internal static tBlock Block(tLinked aLinked, tInt32 aRotation)
	{
		if (aLinked.Blocks.TryGetValue(aRotation, out var Existing))
		{
			return Existing;
		}
		
		var Voxels = mVoxelEnvironment.Transform(aLinked.Voxels, aRotation);
		var Result = CreateBlock(Voxels);
		aLinked.Blocks.Add(aRotation, Result);
		return Result;
	}

	internal static (mV3.tV3 Min, mV3.tV3 Max) Bounds(tSceneState aScene, tBool aVisibleOnly = true)
	{
		var Min = V3(tInt32.MaxValue);
		var Max = V3(tInt32.MinValue);

		foreach (var Instance in RenderInstances(aScene))
		{
			var Linked = aVisibleOnly ? VisibleAsset(aScene, Instance) : FullAsset(aScene, Instance);
			
			if (Linked == null)
			{
				continue;
			}
			
			var Position = V3(Instance.Position[0], Instance.Position[1], Instance.Position[2]);
			var Local = InstanceBounds(aScene, Instance, Linked);
			Min = mV3.Min(Min, Position + Local.Min);
			Max = mV3.Max(Max, Position + Local.Max);
		}

		if (aVisibleOnly)
		{
			foreach (var Marker in mVoxelMissingAssets.Markers(aScene)) { Min = mV3.Min(Min, Marker.Min); Max = mV3.Max(Max, Marker.Max); }
		}
		
		return Min.X == tInt32.MaxValue ? (V3(-27, -27, 0), V3(27, 27, 1)) : (Min, Max);
	}

	internal static (mV3.tV3 Min, mV3.tV3 Max) AssetBounds(tLinked aLinked, tInt32 aRotation)
	{
		if (aLinked.Animation is { Frames.Count: > 1 }) { return (V3(), aLinked.Voxels.GetSize()); }
		
		if (aLinked.Bounds.TryGetValue(aRotation, out var Cached))
		{
			return Cached;
		}
		
		if (aLinked.GroupParts is { } Parts)
		{
			var Lo = V3(tInt32.MaxValue);
			var Hi = V3(tInt32.MinValue);
			var Parent = new mVoxelEnvironment.tInstance();
			mVoxelGroups.SetOrientation(Parent, aRotation);
			
			foreach (var Part in Parts)
			{
				var Item = mVoxelGroups.Place(Parent, Part.Item, Part.Linked.Asset.Dimensions);
				var Box = AssetBounds(Part.Linked, mVoxelEnvironment.Orientation(Item));
				var P = V3(Item.Position[0], Item.Position[1], Item.Position[2]);
				Lo = mV3.Min(Lo, P + Box.Min);
				Hi = mV3.Max(Hi, P + Box.Max);
			}
			
			var Result = Lo.X == tInt32.MaxValue ? (V3(), V3(1)) : (Lo, Hi);
			aLinked.Bounds[aRotation] = Result;
			return Result;
		}
		
		var Colors = Block(aLinked, aRotation).Colors;
		var Size = Colors.GetSize();
		var Min = Size;
		var Max = V3(-1);

		for (var Z = 0; Z < Size.Z; Z += 1)
		{
			for (var Y = 0; Y < Size.Y; Y += 1)
			{
				for (var X = 0; X < Size.X; X += 1)
				{
					if (Colors[X, Y, Z].IsEmpty())
					{
						continue;
					}
					
					Min = mV3.Min(Min, V3(X, Y, Z));
					Max = mV3.Max(Max, V3(X + 1, Y + 1, Z + 1));
				}
			}
		}

		if (Max.X < 0)
		{
			Min = V3();
			Max = Size;
		}
		
		aLinked.Bounds[aRotation] = (Min, Max);
		return (Min, Max);
	}

	internal static (tBlock Block, mV3.tV3 Center) RenderBlock(tLinked aLinked, tInt32 aRotation)
	{
		if (aLinked.RenderBlocks.TryGetValue(aRotation, out var Cached))
		{
			return Cached;
		}
		
		var Bounds = AssetBounds(aLinked.RenderSource ?? aLinked, aRotation);
		var Span = Bounds.Max - Bounds.Min;
		var Size = Span + V3(1 - Span.X % 2, 1 - Span.Y % 2, 1 - Span.Z % 2);
		var Source = Block(aLinked, aRotation).Colors;
		var Colors = new tColor[Size.X, Size.Y, Size.Z];
		ShareCustomColors(Source, Colors);

		for (var Z = 0; Z < Span.Z; Z += 1)
		{
			for (var Y = 0; Y < Span.Y; Y += 1)
			{
				for (var X = 0; X < Span.X; X += 1)
				{
					Colors[X, Y, Z] = Source[X + Bounds.Min.X, Y + Bounds.Min.Y, Z + Bounds.Min.Z];
				}
			}
		}

		var Result = (CreateBlock(Colors), Bounds.Min + Size / 2);
		aLinked.RenderBlocks[aRotation] = Result;
		return Result;
	}

	internal static tInt32 Grid(tWindowState aState)
	{
		var Scene = aState.Scene!;

		return aState.AltDown ? 1 : aState.ShiftDown ? Scene.Metrics.Substep
		: Scene.GridStep > 0 ? Scene.GridStep
		: Scene.Linked.TryGetValue(Scene.AssetId, out var Asset)
		? Asset.Asset.Placement?.Step
		?? (Asset.Asset.Edge == Scene.Metrics.Substep ? Scene.Metrics.Substep : Scene.Metrics.Meter)
		: Scene.Metrics.Meter;
	}

	internal static tV3 ModuleShift(
		tLinked aLinked,
		tInt32 aRotation,
		tBool aMirrorX = false,
		tBool aMirrorY = false,
		tInt32 aTilt = 0
	)
	{
		if (aLinked.Group != null) { return V3(); }
		
		if (aLinked.Asset.Placement is not { } P)
		{
			return V3();
		}
		
		if (aTilt != 0)
		{
			return mVoxelOrientation
			.Bounds(
				V3(),
				V3(P.Footprint[0], P.Footprint[1], aLinked.Voxels.GetLength(0)),
				V3(aLinked.Voxels.GetLength(0)),
				aRotation | (aMirrorX ? 4 : 0) | (aMirrorY ? 8 : 0) | (aTilt << 4)
			)
			.Min;
		}
		
		var N = aLinked.Voxels.GetLength(0);
		var W = P.Footprint[0];
		var H = P.Footprint[1];
		var X0 = aMirrorX ? N - W : 0;
		var Y0 = aMirrorY ? N - H : 0;
		var X1 = X0 + W;
		var Y1 = Y0 + H;
		
		for (var R = 0; R < aRotation; R++)
		{
			(X0, Y0, X1, Y1) = (N - Y1, X0, N - Y0, X1);
		}
		
		return V3(X0, Y0, 0);
	}

	internal static void MoveHeight(tWindowState aState, tInt32 aSteps)
	{
		var Scene = aState.Scene!;
		var Indices = SelectedIndices(Scene);
		var DZ = (tInt64)aSteps * Grid(aState);

		if (Indices.Length == 0 || Indices.Any(I => Scene.Data.Instances[I].Position[2] + DZ is < -1000000 or > 1000000))
		{
			return;
		}
		
		var Record = mVoxelHistory.Begin(aState);

		foreach (var I in Indices)
		{
			Scene.Data.Instances[I].Position[2] += (tInt32)DZ;
		}

		if (Scene.Dragging)
		{
			Scene.DragHeight += (tInt32)DZ;
		}
		
		Select(aState, Scene.Selected, false, true);
		
		if (Record)
		{
			mVoxelHistory.Commit(aState);
		}
	}

	internal static void Duplicate(tWindowState aState)
	{
		InsertCopies(aState, SelectionCopy(aState.Scene!), V3(Grid(aState), 0, 0));
	}

	internal static void Focus(tWindowState aState)
	{
		var Scene = aState.Scene!;
		
		if (Scene.Selected < 0 || Scene.Selected >= Scene.Data.Instances.Count)
		{
			Scene.NeedsFit = true;
			return;
		}
		
		var Item = Scene.Data.Instances[Scene.Selected];
		
		if (VisibleAsset(Scene, Item) is not { } Linked)
		{
			Scene.NeedsFit = true;
			return;
		}
		
		var Box = AssetBounds(Linked, mVoxelEnvironment.Orientation(Item));
		Scene.Center = V3(Item.Position[0], Item.Position[1], Item.Position[2]) + (Box.Min + Box.Max) / 2;
		Scene.NeedsFit = false;
	}

	internal static mV3.tV3 Snap(tWindowState aState, mV3.tV3 aPosition)
	{
		var Step = Grid(aState);

		return V3(
			(tInt32)Math.Round(aPosition.X / (tReal64)Step, MidpointRounding.AwayFromZero) * Step,
			(tInt32)Math.Round(aPosition.Y / (tReal64)Step, MidpointRounding.AwayFromZero) * Step,
			(tInt32)Math.Round(aPosition.Z / (tReal64)Step, MidpointRounding.AwayFromZero) * Step
		);
	}

	internal static void Fit(tWindowState aState, tV2 aViewport)
	{
		var Scene = aState.Scene!;
		var Bounds = mVoxelSceneEditor.Bounds(Scene);
		Scene.Center = (Bounds.Min + Bounds.Max) / 2;
		aState.Editor.RenderEnv._SetScale(1)._Update();
		var Size = GetSpriteSize(Bounds.Max - Bounds.Min + V3(1), aState.Editor.RenderEnv.Camera.M);
		Scene.Zoom = Math.Clamp(MathF.Min((aViewport.X - 48f) / Size.X, (aViewport.Y - 48f) / Size.Y), 1f / 81, 4);
		
		mVoxelZoomUI.SetSceneScale(aState, Scene.Zoom, true);
		
		Scene.NeedsFit = false;
	}

	internal static void PrepareSoftware(tWindowState aState)
	{
		var Scene = aState.Scene!;
		Scene.ViewEnvironment = aState.Editor.RenderEnv;
		
		if (aState.Clock.ElapsedMilliseconds - Scene.LastScan > 1000)
		{
			Reload(aState);
		}
		
		if (!aState.Editor.RenderEnv.ParallelSoftware)
		{
			return;
		}
		
		var Requests = new Dictionary<tLinked, HashSet<tInt32>>();

		foreach (var Instance in RenderInstances(Scene))
		{
			Request(VisibleAsset(Scene, Instance), mVoxelEnvironment.Orientation(Instance));
			
			if (Instance.Light == null && !Scene.ShowAll && Scene.ShadowMode != tShadowMode.Off && Scene.ViewEnvironment.HasDirectionalLight)
			{
				Request(FullAsset(Scene, Instance), mVoxelEnvironment.Orientation(Instance));
			}
		}

		// A linked asset has a single worker, including all requested rotations.
		// Its bounds/block dictionaries never have concurrent writers.
		Parallel.ForEach(
			Requests,
			aJob =>
			{
				foreach (var Rotation in aJob.Value)
				{
					RenderBlock(aJob.Key, Rotation);
				}
			}
		);

		void Request(tLinked? aLinked, tInt32 aOrientation)
		{
			if (aLinked == null || aLinked.RenderBlocks.ContainsKey(aOrientation))
			{
				return;
			}
			
			if (!Requests.TryGetValue(aLinked, out var Rotations))
			{
				Requests.Add(aLinked, Rotations = new());
			}
			
			Rotations.Add(aOrientation);
		}
	}

	internal static void Render(tWindowState aState, tV2 aViewport)
	{
		var Scene = aState.Scene!;
		Scene.ViewEnvironment = aState.Editor.RenderEnv;
		
		if (aState.Clock.ElapsedMilliseconds - Scene.LastScan > 1000)
		{
			Reload(aState);
		}
		
		if (Scene.NeedsFit)
		{
			Fit(aState, aViewport);
		}
		
		ref var Editor = ref aState.Editor;
		var CastShadows = Scene.ShadowMode != tShadowMode.Off && Editor.RenderEnv.HasDirectionalLight;

		if (!CastShadows)
		{
			Editor.Shadow = CreateShadow(V2(), V2(), tShadowMode.Off);
		}
		else
		{
			var Box = Bounds(Scene, false);
			var Layout = GetShadowLayout(Box.Min, Box.Max, Editor.RenderEnv.LightDirection, Scene.Center);
			
			if (Editor.Shadow.Size != Layout.Size || Editor.Shadow.Deep.Length == 0)
			{
				Editor.Shadow = CreateShadow(Layout.Size, V2());
			}
			
			Editor.Shadow.Offset = Layout.Offset;
			Editor.Shadow.Origin = Layout.Origin;
			Editor.Shadow.Mode = Scene.ShadowMode;
		}

		var Items = new List<(mV3.tV3 Pos, tBlock Block)>(Scene.Data.Instances.Count);
		
		var Casters =
		CastShadows && (!Scene.ShowAll || RenderInstances(Scene).Any(a => a.Light != null))
		? new List<(mV3.tV3 Pos, tBlock Block)>(Scene.Data.Instances.Count)
		: null;

		foreach (var Instance in RenderInstances(Scene))
		{
			if (Casters != null && Instance.Light == null && FullAsset(Scene, Instance) is { } Full)
			{
				var Caster = RenderBlock(Full, mVoxelEnvironment.Orientation(Instance));
				
				Casters.Add(
					(
						V3(Instance.Position[0], Instance.Position[1], Instance.Position[2])
						+ Caster.Center
						- Scene.Center,
						WithView(Scene, Instance, Caster.Block)
					)
				);
			}

			if (VisibleAsset(Scene, Instance) is not { } Linked)
			{
				continue;
			}
			
			var Render = RenderBlock(Linked, mVoxelEnvironment.Orientation(Instance));
			
			var Pos =
			V3(Instance.Position[0], Instance.Position[1], Instance.Position[2]) + Render.Center - Scene.Center;
			
			var Block = Render.Block;
			Block.CustomColors = mVoxelEnvironment.Colors(Instance, Linked.Voxels);
			Items.Add((Pos, WithView(Scene, Instance, Block)));
		}

		Editor.RenderEnv._DrawScene(Editor.Canvas, Editor.Shadow, Items, Casters);
	}

	internal static void DrawOverlays(tWindowState aState)
	{
		var Scene = aState.Scene!;

		if (aState.Editor.DebugRenderMode is tDebugRenderMode.None or tDebugRenderMode.Lightmap)
		{
			if (aState.Editor.RenderEnv.PointLighting != null)
			{
				GroundLights(aState);
			}
			else if (Scene.ShadowMode != tShadowMode.Off)
			{
				GroundShadows(aState);
			}
		}

		var Step = Scene.Metrics.Meter;
		var Min = Scene.Center - V3(3 * Step);
		var Max = Scene.Center + V3(3 * Step);
		var Z = Scene.BaseHeight;
		
		for (var X = (tInt32)Math.Floor(Min.X / (tReal64)Step) * Step; X <= Max.X; X += Step)
		{
			Line(Project(V3(X, Min.Y, Z)), Project(V3(X, Max.Y, Z)), mVoxelLightingUI.Packed(aState.Settings.GridColor), true);
		}
		
		for (var Y = (tInt32)Math.Floor(Min.Y / (tReal64)Step) * Step; Y <= Max.Y; Y += Step)
		{
			Line(Project(V3(Min.X, Y, Z)), Project(V3(Max.X, Y, Z)), mVoxelLightingUI.Packed(aState.Settings.GridColor), true);
		}

		foreach (var Box in SelectionBoxes(Scene))
		{
			var D = Box.Max - Box.Min;

			foreach (var Axis in new[] { V3(D.X, 0, 0), V3(0, D.Y, 0), V3(0, 0, D.Z) })
			{
				foreach (
					var Corner in new[]
					{
						V3(),
						V3(D.X, 0, 0),
						V3(0, D.Y, 0),
						V3(0, 0, D.Z),
						V3(D.X, D.Y, 0),
						V3(D.X, 0, D.Z),
						V3(0, D.Y, D.Z),
						D,
					}.Where(a => (a * Axis).Sum() == 0)
				)
				{
					Line(
						Project(Box.Min + Corner),
						Project(Box.Min + Corner + Axis),
						unchecked((tInt32)0xffe5b83c),
						false
					);
				}
			}
		}

		tV2 Project(mV3.tV3 aPosition) =>
		ProjectionToScreen(
			aState.Editor.RenderEnv.Camera,
			aState.Editor.Canvas.Size,
			((aPosition - Scene.Center) * aState.Editor.RenderEnv.Camera.M).XY()
		);

		void Line(tV2 aFrom, tV2 aTo, tInt32 aColor, tBool aBehind)
		{
			var Size = aState.Editor.Canvas.Size;
			var D = aTo - aFrom;
			var Count = Math.Max(Math.Abs(D.X), Math.Abs(D.Y));

			for (var I = 0; I <= Count; I += 1)
			{
				var P = aFrom + D * I / Math.Max(1, Count);
				
				if (P.IsInRange(V2(), Size - V2(1)) && (!aBehind || aState.Editor.Canvas.Color[P.X, P.Y].Value == 0))
				{
					aState.Pixels[P.Y * Size.X + P.X] = aColor;
				}
			}
		}
	}

	private static void GroundShadows(tWindowState aState)
	{
		var Strength = aState.Editor.RenderEnv.LightColors.Directional.Max();

		if (Strength == 0 || aState.Editor.Shadow.Size == V2())
		{
			return;
		}
		
		var Size = aState.Editor.Canvas.Size;
		var Light = aState.Editor.RenderEnv.LightDirection;
		
		if (Light.Z == 0)
		{
			return;
		}
		
		var Box = Bounds(aState.Scene!, false);
		var Min = Size;
		var Max = V2(-1);
		var Margin = V2(3);

		if (aState.Scene!.ShadowMode == tShadowMode.Soft)
		{
			// Include the tangent footprint and shadow-texel projection on the ground,
			// also for shallow light angles and zoomed camera patterns.
			var M = aState.Editor.RenderEnv.Camera.M;
			var Radius = 2 + (Light.Abs().Max() + Math.Abs(Light.Z) - 1) / Math.Abs(Light.Z);
			Margin += V2(Math.Abs(M.X.X) + Math.Abs(M.X.Y), Math.Abs(M.Y.X) + Math.Abs(M.Y.Y)) * Radius;
		}

		foreach (var X in new[] { Box.Min.X, Box.Max.X })
		{
			foreach (var Y in new[] { Box.Min.Y, Box.Max.Y })
			{
				foreach (var Z in new[] { Box.Min.Z, Box.Max.Z })
				{
					var Ground = V3(X + Light.X * Z / Light.Z, Y + Light.Y * Z / Light.Z, 0);
					
					var Pixel = ProjectionToScreen(
						aState.Editor.RenderEnv.Camera,
						Size,
						((Ground - aState.Scene!.Center) * aState.Editor.RenderEnv.Camera.M).XY()
					);
					
					Min = mV2.Min(Min, Pixel - Margin);
					Max = mV2.Max(Max, Pixel + Margin);
				}
			}
		}

		Min = mV2.Max(V2(), Min);
		Max = mV2.Min(Size - V2(1), Max);

		void Row(tInt32 Y)
		{
			var Last = V3(tInt32.MaxValue);
			var Coverage = 0;

			for (var X = Min.X; X <= Max.X; X += 1)
			{
				if (
					aState.Editor.Canvas.Color[X, Y].Value != 0
					|| !LocalPlane(aState, V2(X, Y), -aState.Scene!.Center.Z, out var Point)
				)
				{
					continue;
				}

				if (Last != Point)
				{
					Coverage = aState.Scene.ShadowMode == tShadowMode.Soft
					? SurfaceShadowOcclusion(aState.Editor.Shadow, Light, Point, V3(0, 0, 1), -1)
					: ShadowDistance(aState.Editor.Shadow, Light, Point) < -1 ? 9 : 0;

					Last = Point;
				}

				if (Coverage == 0) { continue; }
				const tInt32 MaximumOpacity = 9 * 255;
				var Opacity = Coverage * Strength;
				var I = Y * Size.X + X;
				var Background = aState.Pixels[I];
				var Base = V3((Background >> 16) & 255, (Background >> 8) & 255, Background & 255);
				var RGB = (Base * (MaximumOpacity - Opacity) + V3(196, 204, 211) * Opacity) / MaximumOpacity;
				aState.Pixels[I] = unchecked((tInt32)0xff000000) | (RGB.X << 16) | (RGB.Y << 8) | RGB.Z;
			}
		}

		if (aState.Editor.RenderEnv.ParallelSoftware)
		{
			Parallel.For(Min.Y, Math.Max(Min.Y, Max.Y + 1), Row);
		}
		else
		{
			for (var Y = Min.Y; Y <= Max.Y; Y += 1)
			{
				Row(Y);
			}
		}
	}

	internal static tInt32 Pick(tWindowState aState, tV2 aPixel)
	{
		var Missing = mVoxelMissingAssets.HitPixel(aState, aPixel);
		if (Missing >= 0) { return Missing; }
		
		if (aState.Editor.RenderEnv.Renderer is { } Native)
		{
			return Native.ReadPixel(aPixel).Instance;
		}
		
		var Canvas = aState.Editor.Canvas;
		if (!aPixel.IsInRange(V2(), Canvas.Size - V2(1))) { return -1; }
		aPixel = OccupiedSample(aState.Editor.RenderEnv.Camera, Canvas, aPixel);
		if (Canvas.Deep[aPixel.X, aPixel.Y] == tInt16.MaxValue) { return -1; }
		
		var Scene = aState.Scene!;
		if (Scene.Data.Instances.Any(I => I.Yaw != 0)) { return PickRotatedScene(aState, aPixel); }
		var Pos = aState.Editor.RenderEnv.To3D(aState.Editor.Canvas, aPixel) + Scene.Center;

		var Instances = RenderInstances(Scene);
		
		for (var I = Instances.Count - 1; I >= 0; I -= 1)
		{
			var Instance = Instances[I];
			
			if (VisibleAsset(Scene, Instance) is not { } Linked)
			{
				continue;
			}
			
			var P = Pos - V3(Instance.Position[0], Instance.Position[1], Instance.Position[2]);
			var N = Linked.Voxels.GetLength(0);
			
			if (
				P.IsInRange(V3(), V3(N - 1))
				&& Block(Linked, mVoxelEnvironment.Orientation(Instance)).Colors[P.X, P.Y, P.Z].Value != 0
			)
			{
				return Scene.ExpandedOwners?[I] ?? I;
			}
		}

		return -1;
	}

	private static tBool LocalPlane(tWindowState aState, tV2 aPixel, tInt32 aZ, out mV3.tV3 aPosition)
	{
		var M = aState.Editor.RenderEnv.Camera.M;
		var Pixel = ScreenToProjection(aState.Editor.RenderEnv.Camera, aState.Editor.Canvas.Size, aPixel);
		var U = Pixel.X - (tReal64)M.X.Z * aZ;
		var V = Pixel.Y - (tReal64)M.Y.Z * aZ;
		var Determinant = (tReal64)M.X.X * M.Y.Y - (tReal64)M.X.Y * M.Y.X;
		
		if (Determinant == 0)
		{
			aPosition = default;
			return false;
		}
		
		// Solve before rounding: the engine's integer ray origin can otherwise
		// shift a drag by a voxel when crossing a division boundary.
		// A fixed half-voxel rule commutes with integer view translations.
		// Round-to-even alternated the ground-shadow edge with the pan offset.
		aPosition = V3(
			(tInt32)Math.Floor((U * M.Y.Y - V * M.X.Y) / Determinant + .5),
			(tInt32)Math.Floor((V * M.X.X - U * M.Y.X) / Determinant + .5),
			aZ
		);
		
		return true;
	}

	private static tBool Plane(tWindowState aState, tV2 aPixel, tInt32 aZ, out mV3.tV3 aPosition)
	{
		var Scene = aState.Scene!;

		if (LocalPlane(aState, aPixel, aZ - Scene.Center.Z, out aPosition))
		{
			aPosition += Scene.Center;
			return true;
		}

		return false;
	}

	internal static void Select(tWindowState aState, tInt32 aIndex, tBool aReveal = true, tBool aKeepSelection = false, tBool aKeepPlacement = false)
	{
		var Scene = aState.Scene!;
		if (Scene.Selected != aIndex || !aKeepSelection && Scene.Selection.Count > 1) { aState.MouseTools.HeightWheelRemainder = 0; }
		Scene.Selected = aIndex;
		
		if (!aKeepSelection)
		{
			Scene.Selection.Clear();
		}
		
		if (aIndex >= 0)
		{
			Scene.Selection.Add(aIndex);
		}
		
		if (aReveal && aIndex >= 0)
		{
			aState.Dock.Inspector = true;
			mVoxelPanels.Select(aState, mVoxelPanels.tPanel.Properties, false);
		}
		
		if (aKeepPlacement || aIndex < 0 || aIndex >= Scene.Data.Instances.Count)
		{
			return;
		}
		
		var Instance = Scene.Data.Instances[aIndex];
		Scene.AssetId = Instance.Light != null ? "" : Scene.Data.Assets[Instance.AssetIndex];
		
		if (Instance.Light != null)
		{
			SelectLight(Scene, Instance.Light);
		}
		
		var Shift = Scene.Linked.TryGetValue(Scene.AssetId, out var Linked)
		? ModuleShift(Linked, Instance.Rotation, Instance.MirrorX, Instance.MirrorY, Instance.Tilt)
		: V3();
		
		Scene.X = (Instance.Position[0] + Shift.X).ToString();
		Scene.Y = (Instance.Position[1] + Shift.Y).ToString();
		Scene.Z = (Instance.Position[2] + Shift.Z).ToString();
		Scene.Rotation = Instance.Rotation;
		Scene.Tilt = Instance.Tilt;
		Scene.MirrorX = Instance.MirrorX;
		Scene.MirrorY = Instance.MirrorY;
	}

	internal static void Drag(tWindowState aState)
	{
		var Scene = aState.Scene!;
		
		if (!Scene.Dragging || Scene.DragStart is not { } Start || aState.Pointer.Kind != mVoxelPointer.tKind.MoveObjects || !aState.Pointer.Moved)
		{
			return;
		}

		if (Plane(aState, aState.Editor.MousePos, Scene.DragOrigin.Z, out var Pos))
		{
			var Delta = Snap(aState, Pos - Start) + V3(0, 0, Scene.DragHeight);
			
			if (
				Scene.DragItems.Any(
					a =>
					(V3(a.Value.Position[0], a.Value.Position[1], a.Value.Position[2]) + Delta).Abs().Max() > 1000000
				)
			)
			{
				return;
			}
			
			foreach (var (I, Item) in Scene.DragItems)
			{
				var P = Item.Position;
				Scene.Data.Instances[I].Position = [P[0] + Delta.X, P[1] + Delta.Y, P[2] + Delta.Z];
			}
			
			Select(aState, Scene.Selected, false, true);
		}
	}

	internal static void CancelDrag(tWindowState aState)
	{
		var Scene = aState.Scene!;

		if (Scene.Dragging)
		{
			foreach (var (I, Item) in Scene.DragItems)
			{
				Scene.Data.Instances[I] = Item.Copy();
			}
			
			aState.Editor.Revision = Scene.DragRevision;
			Select(aState, Scene.DragSource, false, true);
			mVoxelHistory.Discard(aState);
		}

		Scene.DragItems.Clear();
		Scene.Dragging = Scene.Panning = false;
		Scene.DragHeight = 0;
	}

	internal static tBool Drop(tWindowState aState, tText aId, tBool aStayInPlaceMode = false)
	{
		var Scene = aState.Scene!;
		Scene.AssetId = aId;
		Scene.Tilt = 0;
		Reload(aState);
		var Pixel = aState.Editor.MousePos;
		
		if (!Pixel.IsInRange(V2(), aState.Editor.Canvas.Size - V2(1)))
		{
			return false;
		}
		
		var Z = tInt32.TryParse(Scene.Z, out var Height) ? Height : Scene.BaseHeight;
		var Asset = Scene.Linked.TryGetValue(aId, out var Linked) ? Linked : null;
		
		if (Asset == null)
		{
			return false;
		}
		
		var Surface = aState.Editor.RenderEnv.GetPixel(aState.Editor.Canvas, Pixel);
		var Layout = Asset.Asset.Placement;
		var Hit = !Surface.Color.IsEmpty() && Surface.Depth != tInt16.MaxValue;

		if (Layout?.Kind == "wall" && Hit)
		{
			var Normal = GetNormal3D(Surface.Normal, aState.Editor.RenderEnv.Camera).Sign();

			if (Normal.X != 0 || Normal.Y != 0)
			{
				Scene.Rotation =
				Normal.X > 0 ? 1
				: Normal.X < 0 ? 3
				: Normal.Y > 0 ? 2
				: 0;
				
				if (Scene.MirrorY)
				{
					Scene.Rotation = (Scene.Rotation + 2) % 4;
				}
				
				var N = Asset.Voxels.GetLength(0);
				var A = V3(Layout.Anchor[0], Layout.Anchor[1], Layout.Anchor[2]);
				
				if (Scene.MirrorX)
				{
					A = V3(N - 1 - A.X, A.Y, A.Z);
				}
				
				if (Scene.MirrorY)
				{
					A = V3(A.X, N - 1 - A.Y, A.Z);
				}
				
				for (var R = 0; R < Scene.Rotation; R++)
				{
					A = V3(N - 1 - A.Y, A.X, A.Z);
				}
				
				var P = aState.Editor.RenderEnv.To3D(aState.Editor.Canvas, Pixel) + Scene.Center + Normal - A;
				var Snapped = Snap(aState, P);
				P = Normal.X != 0 ? V3(P.X, Snapped.Y, Snapped.Z) : V3(Snapped.X, P.Y, Snapped.Z);
				P += ModuleShift(Asset, Scene.Rotation, Scene.MirrorX, Scene.MirrorY);
				Scene.X = P.X.ToString();
				Scene.Y = P.Y.ToString();
				Scene.Z = P.Z.ToString();
				Place(aState);
				Scene.PlaceMode = aStayInPlaceMode;
				return true;
			}
		}

		if (
			(Layout?.Kind == "surface" || Layout == null && Asset.Asset.Edge == Scene.Metrics.Substep)
			&& Hit
			&& GetNormal3D(Surface.Normal, aState.Editor.RenderEnv.Camera).Z != 0
		)
		{
			Z = aState.Editor.RenderEnv.To3D(aState.Editor.Canvas, Pixel).Z + Scene.Center.Z + 1;
		}
		
		if (!Plane(aState, Pixel, Z, out var Pos))
		{
			Scene.Error = "The view is parallel to the placement plane.";
			return false;
		}
		
		var XY = Snap(aState, Pos);
		Pos = V3(XY.X, XY.Y, Z);

		if (Layout == null)
		{
			var Local = AssetBounds(Asset, Scene.Rotation | (Scene.MirrorX ? 4 : 0) | (Scene.MirrorY ? 8 : 0)).Min;
			var BaseStep = Asset.Asset.Edge == Scene.Metrics.Substep ? Scene.Metrics.Substep : Scene.Metrics.Meter;
			
			Pos -= V3(
				(tInt32)Math.Round(Local.X / (tReal64)BaseStep) * BaseStep,
				(tInt32)Math.Round(Local.Y / (tReal64)BaseStep) * BaseStep,
				0
			);
		}

		if (Asset.Asset.Tags.Contains("boden", StringComparer.OrdinalIgnoreCase))
		{
			Pos -= V3(0, 0, Scene.Metrics.Meter);
		}
		
		Scene.X = Pos.X.ToString();
		Scene.Y = Pos.Y.ToString();
		Scene.Z = Pos.Z.ToString();
		Place(aState);
		Scene.PlaceMode = aStayInPlaceMode;
		return true;
	}

	private static tBool Position(tWindowState aState, out tInt32[] aPosition)
	{
		var Scene = aState.Scene!;
		aPosition = [];
		
		if (
			!tInt32.TryParse(Scene.X, out var X)
			|| !tInt32.TryParse(Scene.Y, out var Y)
			|| !tInt32.TryParse(Scene.Z, out var Z)
			|| new[] { X, Y, Z }.Any(a => a is < -1000000 or > 1000000)
		)
		{
			Scene.Error = "XYZ must be integers between -1000000 and 1000000.";
			return false;
		}
		
		var Snapped = V3(X, Y, Z);
		aPosition = [Snapped.X, Snapped.Y, Snapped.Z];
		Scene.X = Snapped.X.ToString();
		Scene.Y = Snapped.Y.ToString();
		Scene.Z = Snapped.Z.ToString();
		return true;
	}

	internal static void Place(tWindowState aState, tBool aReplace = false, tBool aCopyColors = false)
	{
		var Scene = aState.Scene!;
		
		if (aReplace && (Scene.Selected < 0 || Scene.Selected >= Scene.Data.Instances.Count))
		{
			Scene.Error = "Select an instance first.";
			return;
		}
		
		if (!Position(aState, out var Pos))
		{
			return;
		}

		if (aReplace && Scene.Data.Instances[Scene.Selected].Light != null)
		{
			var Own = mVoxelHistory.Begin(aState);
			Scene.Data.Instances[Scene.Selected].Position = Pos;
			
			if (Own)
			{
				mVoxelHistory.Commit(aState);
			}
			
			return;
		}

		if (!Scene.Linked.ContainsKey(Scene.AssetId))
		{
			Scene.Error = "Select an available asset first.";
			return;
		}
		
		var Shift = ModuleShift(Scene.Linked[Scene.AssetId], Scene.Rotation, Scene.MirrorX, Scene.MirrorY, Scene.Tilt);
		Pos[0] -= Shift.X;
		Pos[1] -= Shift.Y;
		Pos[2] -= Shift.Z;
		var Index = Scene.Data.Assets.FindIndex(a => a.Equals(Scene.AssetId, StringComparison.OrdinalIgnoreCase));
		var Record = mVoxelHistory.Begin(aState);
		
		if (Index < 0)
		{
			Index = Scene.Data.Assets.Count;
			Scene.Data.Assets.Add(Scene.AssetId);
		}
		
		var Instance = new mVoxelEnvironment.tInstance
		{
			AssetIndex = Index,
			Position = Pos,
			Rotation = Scene.Rotation,
			Tilt = Scene.Tilt,
			MirrorX = Scene.MirrorX,
			MirrorY = Scene.MirrorY,
		};

		if ((aReplace || aCopyColors) && Scene.Selected >= 0 && Scene.Selected < Scene.Data.Instances.Count)
		{
			var Previous = Scene.Data.Instances[Scene.Selected];
			Instance.Yaw = Previous.Yaw;
			Instance.CustomColor1 = Previous.CustomColor1;
			Instance.CustomColor2 = Previous.CustomColor2;
			Instance.PartColors = Previous.PartColors == null ? null : new(Previous.PartColors, StringComparer.Ordinal);
		}

		if (aReplace && Scene.Selected >= 0)
		{
			Scene.Data.Instances[Scene.Selected] = Instance;
		}
		else
		{
			Scene.Data.Instances.Add(Instance);
			Scene.Selected = Scene.Data.Instances.Count - 1;
		}

		aState.Editor.Revision += 1;
		Scene.Error = "";
		
		if (Record)
		{
			mVoxelHistory.Commit(aState);
		}
	}

	internal static void Remove(tWindowState aState)
	{
		var Scene = aState.Scene!;
		var Indices = SelectedIndices(Scene);
		
		if (Indices.Length == 0)
		{
			return;
		}

		// Removing instances invalidates the hit and drag indices held until button-up.
		if (aState.Pointer.Kind != mVoxelPointer.tKind.None) { mVoxelPointer.Finish(aState); }
		var Record = mVoxelHistory.Begin(aState);
		
		foreach (var I in Indices.Reverse())
		{
			Scene.Data.Instances.RemoveAt(I);
		}
		
		Select(aState, -1);
		
		if (Record)
		{
			mVoxelHistory.Commit(aState);
		}
	}

	internal static void RotateSelected(tWindowState aState, tInt32 aTurns)
	{
		if (aState.Scene!.Tilt != 0 || SelectedIndices(aState.Scene).Length > 1)
		{
			TurnSelection(aState, 2, aTurns);
		}
		else
		{
			ChangeTransform(aState, aTurns, null);
		}
	}

	internal static void MirrorSelected(tWindowState aState, tBool aWorldX)
	{
		if (aState.Scene!.Tilt != 0 || SelectedIndices(aState.Scene).Length > 1)
		{
			ReflectSelection(aState, aWorldX);
		}
		else
		{
			ChangeTransform(aState, 0, aWorldX);
		}
	}

	internal static void Mirror(tWindowState aState, tBool aWorldX)
	{
		var Scene = aState.Scene!;
		
		if (Scene.Selected >= 0 && !Scene.PlaceMode)
		{
			MirrorSelected(aState, aWorldX);
			return;
		}
		
		if (Scene.Tilt != 0)
		{
			SetPlacementOrientation(Scene, mVoxelOrientation.Mirror(PlacementOrientation(Scene), aWorldX));
			return;
		}

		if (aWorldX != ((Scene.Rotation & 1) != 0))
		{
			Scene.MirrorX = !Scene.MirrorX;
		}
		else
		{
			Scene.MirrorY = !Scene.MirrorY;
		}
	}

	private static void ChangeTransform(tWindowState aState, tInt32 aTurns, tBool? aMirrorX)
	{
		var Scene = aState.Scene!;
		
		if (Scene.Selected < 0 || Scene.Selected >= Scene.Data.Instances.Count)
		{
			return;
		}
		
		if (!Position(aState, out var Pending))
		{
			return;
		}
		
		var Record = mVoxelHistory.Begin(aState);
		var Instance = Scene.Data.Instances[Scene.Selected];
		var Linked = FullAsset(Scene, Instance);
		
		var OldShift =
		Linked == null
		? V3()
		: ModuleShift(Linked, Instance.Rotation, Instance.MirrorX, Instance.MirrorY, Instance.Tilt);
		
		Instance.Position = [Pending[0] - OldShift.X, Pending[1] - OldShift.Y, Pending[2] - OldShift.Z];
		Instance.Rotation = (Instance.Rotation + aTurns + 4) % 4;

		if (aMirrorX.HasValue)
		{
			if (aMirrorX.Value != ((Instance.Rotation & 1) != 0))
			{
				Instance.MirrorX = !Instance.MirrorX;
			}
			else
			{
				Instance.MirrorY = !Instance.MirrorY;
			}
		}

		var NewShift =
		Linked == null
		? V3()
		: ModuleShift(Linked, Instance.Rotation, Instance.MirrorX, Instance.MirrorY, Instance.Tilt);
		
		Instance.Position[0] += OldShift.X - NewShift.X;
		Instance.Position[1] += OldShift.Y - NewShift.Y;
		Instance.Position[2] += OldShift.Z - NewShift.Z;
		Scene.Rotation = Instance.Rotation;
		Scene.Tilt = Instance.Tilt;
		Select(aState, Scene.Selected);
		aState.Editor.Revision += 1;
		
		if (Record)
		{
			mVoxelHistory.Commit(aState);
		}
	}

	internal static void DrawSidebar(mRef.tRef<tUIPanel> aP, tWindowState aState)
	{
		var Scene = aState.Scene!;
		aP.AddText($"{Scene.Data.Instances.Count} instances | {Scene.Data.Assets.Count} Links");
		DrawFloors(aP, aState);

		aP.AddListH(
			a => a with { MinSpacing = 4 },
			aRow =>
			{
				if (mVoxelChrome.Button(aRow, aState, "scene-light-add", mVoxelIcons.tIcon.LightAdd, "Add light", "Add point light to the scene", aCaption: "Add light"))
				{
					AddLight(aState);
				}
			}
		);

		aP.AddText("GRID", a => a with { Color = new(160, 190, 211) });

		aP.AddListH(
			a => a with { MinSpacing = 4 },
			aRow =>
			{
				foreach (
					var (Step, Label) in new[]
					{
						(Scene.Metrics.Meter, $"1 m / {Scene.Metrics.Meter}"),
						(
							Scene.Metrics.Substep,
							$"1/{Scene.Metrics.Meter / Scene.Metrics.Substep} m / {Scene.Metrics.Substep}"
						),
					}
				)
				{
					if (
						aRow.AddButton(
							new($"scene-grid-{Step}"),
							Label,
							a =>
							a with
							{
								MinWidth = 132,
								BackgroundStyle = a.BackgroundStyle with
								{
									Color = Grid(aState) == Step ? new(30, 131, 188) : new(35, 50, 63),
								},
							}
						)
					)
					{
						Scene.GridStep = Step;
					}
				}
			}
		);

		if (mVoxelChrome.Button(aP, aState, "scene-grid-1", mVoxelIcons.tIcon.Grid, "One voxel grid", "Snap positions and height to one voxel", Grid(aState) == 1, aCaption: "1 voxel")) { Scene.GridStep = 1; }

		if (Scene.SourceError.Length > 0)
		{
			for (var Start = 0; Start < Math.Min(204, Scene.SourceError.Length); Start += 34)
			{
				aP.AddText(
					Scene.SourceError.Substring(Start, Math.Min(34, Scene.SourceError.Length - Start)),
					a =>
					a with
					{
						Color = new(255, 128, 128),
					}
				);
			}
		}

		aState.ShowObjects = mVoxelEditorUI.Section(aP, "objects", "Object list", aState.ShowObjects);

		if (aState.ShowObjects)
		{
			Scene.InstancePage = Math.Clamp(Scene.InstancePage, 0, Math.Max(0, (Scene.Data.Instances.Count - 1) / 8));

			for (
				var I = Scene.InstancePage * 8;
				I < Math.Min(Scene.Data.Instances.Count, (Scene.InstancePage + 1) * 8);
				I += 1
			)
			{
				var Instance = Scene.Data.Instances[I];
				var Id = Instance.Light != null ? "Light source" : Scene.Data.Assets[Instance.AssetIndex];
				var Name = FullAsset(Scene, Instance)?.Asset.Name ?? Id + " missing";
				
				var Label =
				$"{I + 1} {(Name.Length > 14 ? Name[..11] + "..." : Name)} ({Instance.Position[0]},{Instance.Position[1]},{Instance.Position[2]})";
				
				if (
					aP.AddButton(
						new($"scene-instance-{I}"),
						Label,
						a =>
						a with
						{
							BackgroundStyle = a.BackgroundStyle with
							{
								Color = I == Scene.Selected ? new(30, 131, 188) : new(35, 50, 63),
							},
						}
					)
				)
				{
					Select(aState, I);
				}
			}

			aP.AddListH(
				a => a with { MinSpacing = 4 },
				aRow =>
				{
					if (mVoxelChrome.Button(aRow, aState, "scene-list-prev", mVoxelIcons.tIcon.Left, "Previous objects", "Previous objects"))
					{
						Scene.InstancePage = Math.Max(0, Scene.InstancePage - 1);
					}
					
					aRow.AddText($"{Scene.InstancePage + 1} / {Math.Max(1, (Scene.Data.Instances.Count + 7) / 8)}");
					
					if (mVoxelChrome.Button(aRow, aState, "scene-list-next", mVoxelIcons.tIcon.Right, "Next objects", "Next objects"))
					{
						Scene.InstancePage = Math.Min(
							Math.Max(0, (Scene.Data.Instances.Count - 1) / 8),
							Scene.InstancePage + 1
						);
					}
				}
			);
		}
	}
}