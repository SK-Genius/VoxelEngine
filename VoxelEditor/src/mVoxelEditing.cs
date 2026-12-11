using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using static mV3;
using static mVoxelRenderer;

// Document operations, deliberately independent of SDL, windows and input devices.
// Coordinates are voxel centres relative to floor(edge / 2), shared by both grids.
public static partial class mVoxelEditing
{
	public enum tCombine { Add, Replace, Intersect, Subtract }
	public enum tPlane { XY, XZ, YZ }
	public enum tShape { Rectangle, Ellipse, Brush }
	public enum tDepth { Column, Front }
	public enum tChange { None, Selection, Geometry }
	public readonly record struct tResult(tChange Change, tInt32 SelectedCount, tInt32 Edge, tInt64 Version);
	public sealed record tSnapshot(mVoxelOctree.tTree Original, mVoxelOctree.tTree Selected, Vector3 Pivot)
	{
		public tSnapshot(tColor[,,] aOriginal, tColor[,,] aSelected, Vector3 aPivot)
		: this(mVoxelOctree.tTree.Capture(aOriginal), mVoxelOctree.tTree.Capture(aSelected), aPivot) { }
	}
	public sealed record tRegion(tPlane Plane, tShape Shape, Vector2 Start, Vector2 End, tReal32 Radius = 1, tDepth Depth = tDepth.Column, tBool Reverse = false);

	public sealed partial class tDocument
	{
		public tColor[,,] Original { get; private set; }
		public tColor[,,] Selected { get; private set; }
		public tV3 Size => Original.GetSize();
		public tInt32 Edge => Size.Max();
		public tInt32 SelectedCount { get; private set; }
		public tInt64 Version { get; private set; }
		public Vector3 Pivot { get; set; }
		private tInt64 BoundsVersion = -1;
		private (tV3 Min, tV3 Max)? CachedBounds;
		private tSnapshot? LastCapture;

		public tDocument(tColor[,,] aOriginal)
		{
			var Size = aOriginal.GetSize();
			mVoxelSprite.ValidateSize(Size);
			Original = aOriginal;
			Selected = mVoxelSprite.Create(Size);
			ShareCustomColors(Original, Selected);
		}

		public tDocument(tSnapshot aSnapshot)
		{
			Original = null!;
			Selected = null!;
			Restore(aSnapshot);
		}
		public tSnapshot Capture(tSnapshot? aPrevious = null)
		{
			var Previous = aPrevious ?? LastCapture;
			return LastCapture = new(mVoxelOctree.tTree.Capture(Original, Previous?.Original), mVoxelOctree.tTree.Capture(Selected, Previous?.Selected), Pivot);
		}
		public void Restore(tSnapshot aSnapshot)
		{
			if (aSnapshot.Original.Edge != aSnapshot.Selected.Edge) { throw new ArgumentException("The two grids must have matching dimensions."); }
			Original = aSnapshot.Original.ToArray();
			Selected = aSnapshot.Selected.ToArray();
			ShareCustomColors(Original, Selected);
			Pivot = aSnapshot.Pivot;
			LastCapture = aSnapshot;
			Refresh();
		}

		public tResult Refresh(tChange aChange = tChange.Geometry)
		{
			SelectedCount = Selected.Cast<tColor>().Count(C => !C.IsEmpty());
			Version++;
			return Result(aChange);
		}

		private tResult Result(tChange aChange) => new(aChange, SelectedCount, Edge, Version);
		private tBool Inside(tV3 aPosition) => aPosition.IsInRange(V3(), Size - V3(1));
		private tV3 Index(tV3 aWorld) => aWorld + Size / 2;
		private tV3 World(tInt32 aX, tInt32 aY, tInt32 aZ) => V3(aX, aY, aZ) - Size / 2;

		public (tV3 Min, tV3 Max)? Bounds()
		{
			if (BoundsVersion == Version) { return CachedBounds; }
			var Min = V3(Edge);
			var Max = V3(-Edge);
			foreach (var P in Occupied(true)) { Min = mV3.Min(Min, P); Max = mV3.Max(Max, P); }
			CachedBounds = SelectedCount == 0 ? null : (Min, Max);
			BoundsVersion = Version;
			return CachedBounds;
		}

		public IEnumerable<tV3> Occupied(tBool aSelectedOnly = false)
		{
			for (var Z = 0; Z < Size.Z; Z++)
			for (var Y = 0; Y < Size.Y; Y++)
			for (var X = 0; X < Size.X; X++)
			{
				if (!Selected[X, Y, Z].IsEmpty() || !aSelectedOnly && !Original[X, Y, Z].IsEmpty()) { yield return World(X, Y, Z); }
			}
		}

		public tColor[,,] Merge()
		{
			var Merged = CloneVoxels(Original);
			foreach (var P in Occupied(true).Select(Index)) { Merged[P.X, P.Y, P.Z] = Selected[P.X, P.Y, P.Z]; }
			return Merged;
		}

		public tResult Select(IEnumerable<tV3> aPositions, tCombine aCombine = tCombine.Add)
		{
			if (!Enum.IsDefined(aCombine)) { throw new ArgumentException("Unknown selection combination.", nameof(aCombine)); }
			var Positions = aPositions.ToHashSet();
			var Changed = false;
			
			if (aCombine is tCombine.Replace or tCombine.Intersect or tCombine.Subtract)
			{
				foreach (var W in Occupied(true).ToArray())
				{
					if (aCombine == tCombine.Subtract ? !Positions.Contains(W) : Positions.Contains(W)) { continue; }
					var P = Index(W);
					Original[P.X, P.Y, P.Z] = Selected[P.X, P.Y, P.Z];
					Selected[P.X, P.Y, P.Z] = default;
					Changed = true;
				}
			}
			
			if (aCombine is tCombine.Add or tCombine.Replace)
			{
				foreach (var W in Positions)
				{
					var P = Index(W);
					if (!Inside(P) || Original[P.X, P.Y, P.Z].IsEmpty() || !Selected[P.X, P.Y, P.Z].IsEmpty()) { continue; }
					Selected[P.X, P.Y, P.Z] = Original[P.X, P.Y, P.Z];
					Original[P.X, P.Y, P.Z] = default;
					Changed = true;
				}
			}
			
			if (!Changed) { return Result(tChange.None); }
			var ResultValue = Refresh(tChange.Selection);
			
			if (Bounds() is not { } Box) { Pivot = Vector3.Zero; }
			else
			{
				var Centre = (Vector(Box.Min) + Vector(Box.Max)) / 2;
				Pivot = new(MathF.Floor(Centre.X), MathF.Floor(Centre.Y), MathF.Floor(Centre.Z));
			}
			
			return ResultValue;
		}

		public tResult SelectAll() => Select(Occupied().ToArray());
		public tResult DeselectAll() => Select([], tCombine.Replace);
		public tResult Stamp()
		{
			var Changed = false;
			
			foreach (var P in Occupied(true).Select(Index))
			{
				Changed |= Original[P.X, P.Y, P.Z] != Selected[P.X, P.Y, P.Z];
				Original[P.X, P.Y, P.Z] = Selected[P.X, P.Y, P.Z];
			}
			
			return Changed ? Refresh() : Result(tChange.None);
		}

		public tResult DeleteSelection()
		{
			if (SelectedCount == 0) { return Result(tChange.None); }
			Array.Clear(Selected);
			Pivot = Vector3.Zero;
			return Refresh();
		}

		public tResult Paint(IEnumerable<tV3> aPositions, tColor aColor, tBool aFillEmpty = false)
		{
			var Grid = SelectedCount > 0 ? Selected : Original;
			var Changed = false;
			
			foreach (var P in aPositions.Select(Index))
			{
				if (!Inside(P) || !aFillEmpty && Grid[P.X, P.Y, P.Z].IsEmpty()) { continue; }
				Changed |= Grid[P.X, P.Y, P.Z] != aColor;
				Grid[P.X, P.Y, P.Z] = aColor;
			}
			
			if (!Changed)
			{
				return Result(tChange.None);
			}

			if (aFillEmpty || aColor.IsEmpty())
			{
				return Refresh();
			}

			Version++;
			return Result(tChange.Geometry);
		}

		public HashSet<tV3> Query(tRegion aRegion)
		{
			if (!Enum.IsDefined(aRegion.Plane) || !Enum.IsDefined(aRegion.Shape) || !Enum.IsDefined(aRegion.Depth)) { throw new ArgumentException("Unknown selection region kind.", nameof(aRegion)); }
			if (!float.IsFinite(aRegion.Radius) || aRegion.Radius <= 0 || !Finite(aRegion.Start) || !Finite(aRegion.End)) { throw new ArgumentException("Selection coordinates and radius must be finite and the radius positive."); }
			var Columns = new Dictionary<(tInt32 U, tInt32 V), (tV3 Point, tInt32 Depth)>();
			var Found = new HashSet<tV3>();
			
			foreach (var P in Occupied())
			{
				var UV = Coordinates(P, aRegion.Plane);
				if (!Contains(aRegion, UV)) { continue; }
				if (aRegion.Depth == tDepth.Column) { Found.Add(P); continue; }
				var D = aRegion.Plane switch { tPlane.XY => -P.Z, tPlane.XZ => P.Y, _ => -P.X };
				if (aRegion.Reverse) { D = -D; }
				var Key = ((tInt32)UV.X, (tInt32)UV.Y);
				if (!Columns.TryGetValue(Key, out var Previous) || D < Previous.Depth) { Columns[Key] = (P, D); }
			}
			
			Found.UnionWith(Columns.Values.Select(V => V.Point));
			return Found;
		}

		public HashSet<tV3> Query(IEnumerable<tRegion> aRegions, tBool aIntersection)
		{
			HashSet<tV3>? Result = null;
			
			foreach (var Region in aRegions)
			{
				var Found = Query(Region);
				
				if (Result == null) { Result = Found; }
				else if (aIntersection) { Result.IntersectWith(Found); }
				else { Result.UnionWith(Found); }
			}
			
			return Result ?? [];
		}

		public tResult Translate(tV3 aDelta) => Transform(Matrix4x4.Identity, new(aDelta.X, aDelta.Y, aDelta.Z));
		public tResult Mirror(tAxis aAxis) => Scale(new((aAxis & tAxis.X) != 0 ? -1 : 1, (aAxis & tAxis.Y) != 0 ? -1 : 1, (aAxis & tAxis.Z) != 0 ? -1 : 1));
		public tResult Scale(Vector3 aFactors) => Transform(Matrix4x4.CreateScale(aFactors), Vector3.Zero);
		public tResult Shear(tReal32 aXY, tReal32 aXZ, tReal32 aYX, tReal32 aYZ, tReal32 aZX, tReal32 aZY) =>
		Transform(new(1, aYX, aZX, 0, aXY, 1, aZY, 0, aXZ, aYZ, 1, 0, 0, 0, 0, 1), Vector3.Zero);

		public tResult Rotate90(tAxis aAxis, tInt32 aTurns = 1)
		{
			var Quarter = aAxis switch
			{
				tAxis.X => new Matrix4x4(1, 0, 0, 0, 0, 0, 1, 0, 0, -1, 0, 0, 0, 0, 0, 1),
				tAxis.Y => new Matrix4x4(0, 0, -1, 0, 0, 1, 0, 0, 1, 0, 0, 0, 0, 0, 0, 1),
				tAxis.Z => new Matrix4x4(0, 1, 0, 0, -1, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1),
				_ => throw new ArgumentException("Choose one rotation axis.", nameof(aAxis)),
			};
			
			var Matrix = Matrix4x4.Identity;
			for (var I = 0; I < (aTurns % 4 + 4) % 4; I++) { Matrix *= Quarter; }
			return Transform(Matrix, Vector3.Zero);
		}

		// This is a document edit, not render-time scaling. The resulting raw grid
		// is the new voxel source for either renderer and headless clients alike.
		public tResult Transform(Matrix4x4 aLinear, Vector3 aTranslation, Vector3? aPivot = null)
		{
			if (SelectedCount == 0) { return Result(tChange.None); }
			if (aLinear.M14 != 0 || aLinear.M24 != 0 || aLinear.M34 != 0 || aLinear.M44 != 1 || aLinear.M41 != 0 || aLinear.M42 != 0 || aLinear.M43 != 0) { throw new ArgumentException("Use an affine linear transform and a separate translation."); }
			if (aLinear == Matrix4x4.Identity && aTranslation == Vector3.Zero) { return Result(tChange.None); }
			// A voxel-centred default pivot keeps quarter turns and mirrors exact.
			var Centre = aPivot ?? Pivot;
			var Matrix = Matrix4x4.CreateTranslation(-Centre) * aLinear * Matrix4x4.CreateTranslation(Centre + aTranslation);
			if (!Matrix4x4.Invert(Matrix, out var Inverse)) { throw new ArgumentException("The selection transform must be invertible."); }
			var Lo = new Vector3(float.PositiveInfinity);
			var Hi = new Vector3(float.NegativeInfinity);
			
			var Extent = new Vector3(MathF.Abs(aLinear.M11) + MathF.Abs(aLinear.M21) + MathF.Abs(aLinear.M31), MathF.Abs(aLinear.M12) + MathF.Abs(aLinear.M22) + MathF.Abs(aLinear.M32), MathF.Abs(aLinear.M13) + MathF.Abs(aLinear.M23) + MathF.Abs(aLinear.M33)) / 2;
			
			foreach (var P in Occupied(true))
			{
				var CentrePoint = Vector3.Transform(Vector(P), Matrix);
				Lo = Vector3.Min(Lo, CentrePoint - Extent);
				Hi = Vector3.Max(Hi, CentrePoint + Extent);
			}
			
			if (!float.IsFinite(Lo.X + Lo.Y + Lo.Z + Hi.X + Hi.Y + Hi.Z) || Vector3.Max(Vector3.Abs(Lo), Vector3.Abs(Hi)).Length() > 10000) { throw new ArgumentException("The selection transform exceeds the supported coordinate range."); }
			var From = V3((tInt32)MathF.Ceiling(Lo.X), (tInt32)MathF.Ceiling(Lo.Y), (tInt32)MathF.Ceiling(Lo.Z));
			var To = V3((tInt32)MathF.Ceiling(Hi.X) - 1, (tInt32)MathF.Ceiling(Hi.Y) - 1, (tInt32)MathF.Ceiling(Hi.Z) - 1);
			var NewSize = mV3.Max(Size, mV3.Max(-From * 2, To * 2 + V3(1)));
			if (Size.X == Size.Y && Size.Y == Size.Z) { NewSize = V3(NewSize.Max()); }
			if (NewSize.Max() > mVoxelSprite.cMaxEdge) { throw new ArgumentException($"The transformation requires more than {mVoxelSprite.cMaxEdge} voxels per edge. No voxels were clipped."); }
			NewSize = V3(mVoxelSprite.CubeEdge(NewSize.Max()));
			var NewSelected = mVoxelSprite.Create(NewSize);
			ShareCustomColors(Original, NewSelected);
			
			for (var Z = From.Z; Z <= To.Z; Z++)
			for (var Y = From.Y; Y <= To.Y; Y++)
			for (var X = From.X; X <= To.X; X++)
			{
				var Source = Vector3.Transform(new(X, Y, Z), Inverse);
				var P = V3((tInt32)MathF.Floor(Source.X + .5f), (tInt32)MathF.Floor(Source.Y + .5f), (tInt32)MathF.Floor(Source.Z + .5f)) + Size / 2;
				if (Inside(P)) { NewSelected[X + NewSize.X / 2, Y + NewSize.Y / 2, Z + NewSize.Z / 2] = Selected[P.X, P.Y, P.Z]; }
			}
			
			if (NewSize != Size)
			{
				var Expanded = mVoxelSprite.Create(NewSize);
				ShareCustomColors(Original, Expanded);
				var Offset = NewSize / 2 - Size / 2;
				
				for (var Z = 0; Z < Size.Z; Z++)
				for (var Y = 0; Y < Size.Y; Y++)
				for (var X = 0; X < Size.X; X++) { Expanded[X + Offset.X, Y + Offset.Y, Z + Offset.Z] = Original[X, Y, Z]; }
				
				Original = Expanded;
			}
			
			Selected = NewSelected;
			Pivot = Vector3.Transform(Pivot, Matrix);
			return Refresh();
		}
	}

	public static Vector2 Coordinates(tV3 aPoint, tPlane aPlane) => aPlane switch { tPlane.XY => new(aPoint.X, aPoint.Y), tPlane.XZ => new(aPoint.X, aPoint.Z), _ => new(aPoint.Y, aPoint.Z) };
	private static Vector3 Vector(tV3 aPoint) => new(aPoint.X, aPoint.Y, aPoint.Z);
	private static tBool Finite(Vector2 aValue) => float.IsFinite(aValue.X) && float.IsFinite(aValue.Y);
	private static tBool Contains(tRegion aRegion, Vector2 aPoint)
	{
		var Min = Vector2.Min(aRegion.Start, aRegion.End);
		var Max = Vector2.Max(aRegion.Start, aRegion.End);
		
		if (aRegion.Shape == tShape.Brush)
		{
			var D = aRegion.End - aRegion.Start;
			var T = D.LengthSquared() == 0 ? 0 : Math.Clamp(Vector2.Dot(aPoint - aRegion.Start, D) / D.LengthSquared(), 0, 1);
			return Vector2.DistanceSquared(aPoint, aRegion.Start + D * T) <= aRegion.Radius * aRegion.Radius;
		}
		
		if (aRegion.Shape == tShape.Rectangle) { return aPoint.X >= Min.X - .001f && aPoint.Y >= Min.Y - .001f && aPoint.X <= Max.X + .001f && aPoint.Y <= Max.Y + .001f; }
		var Radius = Vector2.Max(new Vector2(.5f), (Max - Min) / 2);
		return ((aPoint - (Min + Max) / 2) / Radius).LengthSquared() <= 1;
	}
}