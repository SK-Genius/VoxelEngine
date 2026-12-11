using static mV2;
using static mV3;
using static mVoxelRenderer;

internal static class Preview
{
	internal const int Background = unchecked((int)0xff20262e);
	private sealed record Part(mVoxelEnvironment.tInstance Item, tColor[,,] Voxels);
	private sealed record Prepared(tV3 Position, tBlock Block, tV3 Min, tV3 Max, float Yaw);

	internal static int[] Render(string aPath, int aSize, bool aOutlines = true)
	{
		if (aSize < 1 || aSize > 1024) { throw new ArgumentOutOfRangeException(nameof(aSize)); }
		CheckFile(aPath);
		var Env = CreateEnv();
		Env.Dir = Env.Matrixes.GetLength(0) / 2;
		Env.Angle = (Env.Matrixes.GetLength(1) - 1) / 3;
		Env._SetLightDirection(V3(5, -3, -9))._Update();
		var Parts = Load(aPath, Env);
		var Cache = new Dictionary<(tColor[,,], int), (tBlock Block, tV3 Center, tV3 Min, tV3 Max)>();
		var Items = new List<Prepared>();
		
		foreach (var Part in Parts)
		{
			var Orientation = mVoxelEnvironment.Orientation(Part.Item);
			
			if (!Cache.TryGetValue((Part.Voxels, Orientation), out var Source))
			{
				var Voxels = Orientation == 0 ? Part.Voxels : mVoxelEnvironment.Transform(Part.Voxels, Orientation);
				var RawBounds = Bounds(Voxels);
				if (RawBounds.Min == RawBounds.Max) { continue; }
				var Span = RawBounds.Max - RawBounds.Min;
				var Size = Span + V3(1 - Span.X % 2, 1 - Span.Y % 2, 1 - Span.Z % 2);
				var Cropped = new tColor[Size.X, Size.Y, Size.Z];
				ShareCustomColors(Voxels, Cropped);
				
				for (var Z = 0; Z < Span.Z; Z++)
				for (var Y = 0; Y < Span.Y; Y++)
				for (var X = 0; X < Span.X; X++) { Cropped[X, Y, Z] = Voxels[X + RawBounds.Min.X, Y + RawBounds.Min.Y, Z + RawBounds.Min.Z]; }
				
				Source = (CreateBlock(Cropped), RawBounds.Min + Size / 2, RawBounds.Min, RawBounds.Max);
				Cache.Add((Part.Voxels, Orientation), Source);
			}
			
			var Block = Source.Block;
			Block.CustomColors = mVoxelEnvironment.Colors(Part.Item, Part.Voxels);
			Block.View = ObjectView(Env, Part.Item.Yaw);
			var Center = Source.Center;
			var Box = Block.View?.Bounds(Source.Min, Source.Max, Center) ?? (Source.Min, Source.Max);
			var Position = V3(Part.Item.Position[0], Part.Item.Position[1], Part.Item.Position[2]);
			Items.Add(new(Position + Center, Block, Position + Box.Item1, Position + Box.Item2, Part.Item.Yaw));
		}
		
		var Pixels = Enumerable.Repeat(Background, aSize * aSize).ToArray();
		if (Items.Count == 0) { return Pixels; }
		var Min = Items.Select(I => I.Min).Aggregate(mV3.Min);
		var Max = Items.Select(I => I.Max).Aggregate(mV3.Max);
		var CenterAll = (Min + Max) / 2;
		// Fit on a coarse projection grid: neither scattered scenes nor distant
		// objects allocate an image proportional to their world-space extent.
		var Extent = GetSpriteSize(Max - Min + V3(2), Env.Camera.M).Max();
		var Available = Math.Max(1, aSize - Math.Min(32, aSize / 8));
		var Camera = Env.Camera;
		Camera.PixelStep = Math.Max(1, (Extent + Available - 1) / Available);
		Env.Camera = Camera;
		Env.DepthOutlineThreshold = aOutlines ? mDepthOutlines.Threshold(Camera) : 0;
		Env.DepthOutlineRadius256 = mDepthOutlines.Radius256(1, Camera.Step);
		var RenderSize = Math.Min(aSize, (Extent + Camera.Step - 1) / Camera.Step);
		var PixelScale = Math.Max(1, Available / RenderSize);
		var SourcePixels = Enumerable.Repeat(Background, RenderSize * RenderSize).ToArray();
		
		var Draw = Items.Select(
			I =>
			{
				var Block = I.Block;
				// Views use the same unscaled voxel projection as the source image.
				Block.View = ObjectView(Env, I.Yaw);
				return (Pos: I.Position - CenterAll, Block);
			}
		).ToArray();
		
		var Canvas = CreateSprite(V2(RenderSize))._Clear();
		var Shadow = CreateShadow(V2(), V2(), tShadowMode.Off);
		
		try
		{
			Env._DrawScene(Canvas, Shadow, Draw);
			
			unsafe
			{
				fixed (int* Buffer = SourcePixels) { Env._RenderToBuffer(Canvas, Shadow, (IntPtr)Buffer, V2(RenderSize), tDebugRenderMode.None); }
			}
		}
		finally
		{
			Env.SpriteBuffer.Clear();
			Env.SpriteClips.Clear();
			Env.ShadowBuffer.Clear();
		}
		
		// Enlarge finished pixels by an integer factor, including their outlines.
		// Projection +Z points up; DIB and Explorer coordinates point down.
		var DrawSize = RenderSize * PixelScale;
		var Offset = (aSize - DrawSize) / 2;
		
		for (var Y = 0; Y < DrawSize; Y++)
		for (var X = 0; X < DrawSize; X++)
		{
			Pixels[(Y + Offset) * aSize + X + Offset] = SourcePixels[(RenderSize - 1 - Y / PixelScale) * RenderSize + X / PixelScale];
		}
		
		return Pixels;
	}

	private static List<Part> Load(string aPath, tRenderEnv aEnv)
	{
		if (mVoxelAnimation.IsFile(aPath)) { return [new(new(), mVoxelAnimation.Load(aPath).Frames[0].Voxels)]; }
		if (!mVoxelEnvironment.IsEnvironment(aPath)) { throw new InvalidDataException("Expected .van, .vgrp or .venv."); }
		var Scene = mVoxelEnvironment.Load(aPath);
		var Index = mVoxelAssets.Index(Path.GetDirectoryName(aPath)!);
		var Checked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (var Id in Scene.Assets) { CheckDependency(Id, 0); }
		
		void CheckDependency(string Id, int Depth)
		{
			if (Depth > 64) { throw new InvalidDataException("Excessively nested voxel group."); }
			if (!Checked.Add(Id)) { return; }
			if (!Index.TryGetValue(Id, out var Asset)) { throw new InvalidDataException("Missing asset: " + Id); }
			CheckFile(Asset.Path);
			if (Asset.IsGroup) { foreach (var Child in mVoxelEnvironment.Load(Asset.Path).Assets) { CheckDependency(Child, Depth + 1); } }
		}
		
		var Library = new mVoxelGroups.tLibrary(Index);
		var Leaves = Library.Expand(Scene);
		var Result = new List<Part>();
		
		foreach (var Leaf in Leaves)
		{
			if (Leaf.Id == null) { continue; }
			var Node = Library.Nodes[Leaf.Id];
			var Clip = Node.Animation!;
			var Frame = Clip.FrameAt(0, Leaf.Item.Frame);
			Result.Add(new(Leaf.Item.Copy(), Clip.Frames[Frame].Voxels));
		}
		
		// The core group expansion handles grid transforms and material overrides.
		// Scene yaw additionally turns all leaves around their shared group pivot.
		foreach (var Owner in Leaves.Select((L, I) => (Leaf: L, Index: I)).Where(P => P.Leaf.Id != null).GroupBy(P => P.Leaf.Owner))
		{
			var Parent = Scene.Instances[Owner.Key];
			if (Parent.Yaw == 0 || Library.Nodes[Scene.Assets[Parent.AssetIndex]].Group == null) { continue; }
			var Members = Leaves.Take(Owner.First().Index).Count(L => L.Id != null);
			var Count = Owner.Count();
			var Min = V3(int.MaxValue);
			var Max = V3(int.MinValue);
			var Centers = new List<tV3>();
			
			for (var I = Members; I < Members + Count; I++)
			{
				var Part = Result[I];
				var Voxels = mVoxelEnvironment.Transform(Part.Voxels, mVoxelEnvironment.Orientation(Part.Item));
				var Box = Bounds(Voxels);
				var Span = Box.Max - Box.Min;
				Centers.Add(Box.Min + (Span + V3(1 - Span.X % 2, 1 - Span.Y % 2, 1 - Span.Z % 2)) / 2);
				var P = V3(Part.Item.Position[0], Part.Item.Position[1], Part.Item.Position[2]);
				Min = mV3.Min(Min, P + Box.Min);
				Max = mV3.Max(Max, P + Box.Max);
			}
			
			var GroupSpan = Max - Min;
			var Pivot = Min + (GroupSpan + V3(1 - GroupSpan.X % 2, 1 - GroupSpan.Y % 2, 1 - GroupSpan.Z % 2)) / 2;
			if (ObjectView(aEnv, Parent.Yaw) is not { } Rotation) { continue; }
			
			for (var I = 0; I < Count; I++)
			{
				var Item = Result[Members + I].Item;
				var P = V3(Item.Position[0], Item.Position[1], Item.Position[2]);
				P = Pivot + Rotation.ToWorld(P + Centers[I] - Pivot) - Centers[I];
				Item.Position = [P.X, P.Y, P.Z];
				Item.Yaw = Parent.Yaw;
			}
		}
		
		return Result;
	}

	private static (tV3 Min, tV3 Max) Bounds(tColor[,,] aVoxels)
	{
		var Min = aVoxels.GetSize();
		var Max = V3();
		
		for (var Z = 0; Z < aVoxels.GetLength(2); Z++)
		for (var Y = 0; Y < aVoxels.GetLength(1); Y++)
		for (var X = 0; X < aVoxels.GetLength(0); X++)
		{
			if (aVoxels[X, Y, Z].IsEmpty()) { continue; }
			Min = mV3.Min(Min, V3(X, Y, Z));
			Max = mV3.Max(Max, V3(X + 1, Y + 1, Z + 1));
		}
		
		return Max == V3() ? (V3(), V3()) : (Min, Max);
	}

	private static void CheckFile(string aPath)
	{
		using var Stream = File.Open(aPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
		if (Stream.Length > 64 * 1024 * 1024) { throw new InvalidDataException("Preview input exceeds 64 MiB."); }
		if (!mVoxelAnimation.IsFile(aPath)) { return; }
		var Header = mVoxelAnimation.ReadHeader(Stream);
		var (X, Y, Z) = Header.Size;
		if ((long)X * Y * Z * Header.FrameCount > 128 * 1024 * 1024) { throw new InvalidDataException("Animation exceeds the preview memory budget."); }
	}

	internal static void WriteBitmap(string aPath, int[] aPixels, int aSize)
	{
		using var Output = File.Create(aPath);
		using var Writer = new BinaryWriter(Output);
		Writer.Write((ushort)0x4d42);
		Writer.Write(54 + aPixels.Length * 4);
		Writer.Write(0);
		Writer.Write(54);
		Writer.Write(40);
		Writer.Write(aSize);
		Writer.Write(-aSize); // top-down, as returned by the renderer
		Writer.Write((ushort)1);
		Writer.Write((ushort)32);
		Writer.Write(0);
		Writer.Write(aPixels.Length * 4);
		Writer.Write(0);
		Writer.Write(0);
		Writer.Write(0);
		Writer.Write(0);
		foreach (var Pixel in aPixels) { Writer.Write(Pixel); }
	}
}