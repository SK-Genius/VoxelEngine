using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Threading;
using static mVoxelRenderer;

public static partial class mMeshImport
{
	public static (Vector3 Min, Vector3 Max) Bounds(tMesh Mesh, Matrix4x4 Matrix)
	{
		var Min = new Vector3(float.PositiveInfinity);
		var Max = -Min;
		
		foreach (var T in Mesh.Triangles)
		{
			var A = Vector3.Transform(T.A, Matrix);
			var B = Vector3.Transform(T.B, Matrix);
			var C = Vector3.Transform(T.C, Matrix);
			Min = Vector3.Min(Min, Vector3.Min(A, Vector3.Min(B, C)));
			Max = Vector3.Max(Max, Vector3.Max(A, Vector3.Max(B, C)));
		}
		
		return (Min, Max);
	}
	public static tBool Fits(tMesh Mesh, Matrix4x4 Matrix, tInt32 Edge)
	{
		var B = Bounds(Mesh, Matrix);
		return Finite(B.Min) && Finite(B.Max) && B.Min.X >= -Edge / 2f - .5f && B.Min.Y >= -Edge / 2f - .5f && B.Min.Z >= -Edge / 2f - .5f && B.Max.X <= Edge / 2f - .5f && B.Max.Y <= Edge / 2f - .5f && B.Max.Z <= Edge / 2f - .5f;
	}
	public static tColor[,,] Voxelize(tMesh Mesh, Matrix4x4 Matrix, tInt32 Edge, tBool Fill = true, CancellationToken Cancel = default, Action<tReal32>? Progress = null)
	{
		if (!mVoxelSprite.IsEdge(Edge) || !Fits(Mesh, Matrix, Edge)) { throw new ArgumentException("The complete mesh must fit inside the voxel grid. Fit it or increase the grid size."); }
		var Grid = mVoxelSprite.Create(Edge);
		var Half = new Vector3(Edge / 2);
		var Occupied = 0;
		
		for (var I = 0; I < Mesh.Triangles.Length; I++)
		{
			Cancel.ThrowIfCancellationRequested();
			var T = Mesh.Triangles[I];
			if (T.Color.W <= .001f) { continue; }
			var Color = RGBA(Channel(T.Color.X), Channel(T.Color.Y), Channel(T.Color.Z), T.Color.W < .99f);
			var A = Vector3.Transform(T.A, Matrix) + Half;
			var B = Vector3.Transform(T.B, Matrix) + Half;
			var C = Vector3.Transform(T.C, Matrix) + Half;
			if (Vector3.Cross(B - A, C - A).LengthSquared() < 1e-14f) { continue; }
			var Min = Vector3.Max(Vector3.Zero, Vector3.Min(A, Vector3.Min(B, C)) - new Vector3(.5f));
			var Max = Vector3.Min(new Vector3(Edge - 1), Vector3.Max(A, Vector3.Max(B, C)) + new Vector3(.5f));
			
			for (var Z = (tInt32)MathF.Ceiling(Min.Z); Z <= (tInt32)MathF.Floor(Max.Z); Z++)
			for (var Y = (tInt32)MathF.Ceiling(Min.Y); Y <= (tInt32)MathF.Floor(Max.Y); Y++)
			{
				Cancel.ThrowIfCancellationRequested();
				
				for (var X = (tInt32)MathF.Ceiling(Min.X); X <= (tInt32)MathF.Floor(Max.X); X++)
				{
					var Center = new Vector3(X, Y, Z);
					if (!TriangleCell(A - Center, B - Center, C - Center)) { continue; }
					if (Grid[X, Y, Z].IsEmpty()) { Occupied++; }
					Grid[X, Y, Z] = Color;
				}
			}
			
			if (I % 256 == 0) { Progress?.Invoke(.7f * I / Mesh.Triangles.Length); }
		}
		
		if (Occupied == 0) { throw new InvalidDataException("The mesh did not produce any surface voxels."); }
		
		if (Fill)
		{
			var Outside = new bool[Grid.Length];
			var Queue = new Queue<tInt32>();
			
			void Visit(tInt32 X, tInt32 Y, tInt32 Z)
			{
				if (X < 0 || Y < 0 || Z < 0 || X >= Edge || Y >= Edge || Z >= Edge) { return; }
				var Index = (Z * Edge + Y) * Edge + X;
				if (Outside[Index] || !Grid[X, Y, Z].IsEmpty()) { return; }
				Outside[Index] = true;
				Queue.Enqueue(Index);
			}
			
			for (var I = 0; I < Edge; I++)
			for (var J = 0; J < Edge; J++) { Visit(0, I, J); Visit(Edge - 1, I, J); Visit(I, 0, J); Visit(I, Edge - 1, J); Visit(I, J, 0); Visit(I, J, Edge - 1); }
			
			var Steps = 0;
			
			while (Queue.TryDequeue(out var Index))
			{
				if (++Steps % 8192 == 0) { Cancel.ThrowIfCancellationRequested(); Progress?.Invoke(.7f + .15f * Steps / Grid.Length); }
				var X = Index % Edge;
				var Y = Index / Edge % Edge;
				var Z = Index / (Edge * Edge);
				Visit(X - 1, Y, Z);
				Visit(X + 1, Y, Z);
				Visit(X, Y - 1, Z);
				Visit(X, Y + 1, Z);
				Visit(X, Y, Z - 1);
				Visit(X, Y, Z + 1);
			}
			
			// Spread actual surface material into enclosed cells, leaving open space empty.
			for (var Z = 0; Z < Edge; Z++)
			for (var Y = 0; Y < Edge; Y++)
			for (var X = 0; X < Edge; X++) { if (!Grid[X, Y, Z].IsEmpty()) { Queue.Enqueue((Z * Edge + Y) * Edge + X); } }
			
			void FillCell(tInt32 X, tInt32 Y, tInt32 Z, tColor Color)
			{
				if (X < 0 || Y < 0 || Z < 0 || X >= Edge || Y >= Edge || Z >= Edge || Outside[(Z * Edge + Y) * Edge + X] || !Grid[X, Y, Z].IsEmpty()) { return; }
				Grid[X, Y, Z] = Color;
				Queue.Enqueue((Z * Edge + Y) * Edge + X);
			}
			
			while (Queue.TryDequeue(out var Index))
			{
				if (++Steps % 8192 == 0) { Cancel.ThrowIfCancellationRequested(); }
				var X = Index % Edge;
				var Y = Index / Edge % Edge;
				var Z = Index / (Edge * Edge);
				var Color = Grid[X, Y, Z];
				FillCell(X - 1, Y, Z, Color);
				FillCell(X + 1, Y, Z, Color);
				FillCell(X, Y - 1, Z, Color);
				FillCell(X, Y + 1, Z, Color);
				FillCell(X, Y, Z - 1, Color);
				FillCell(X, Y, Z + 1, Color);
			}
		}
		
		Cancel.ThrowIfCancellationRequested();
		Progress?.Invoke(1);
		return Grid;
	}
	private static tNat8 Channel(tReal32 Value) => (tNat8)Math.Clamp((tInt32)MathF.Round(Value * 4), 0, 4);
	private static tBool TriangleCell(Vector3 A, Vector3 B, Vector3 C)
	{
		tBool Separated(Vector3 Axis)
		{
			var P = Vector3.Dot(A, Axis);
			var Q = Vector3.Dot(B, Axis);
			var R = Vector3.Dot(C, Axis);
			var Radius = .500001f * (MathF.Abs(Axis.X) + MathF.Abs(Axis.Y) + MathF.Abs(Axis.Z));
			return MathF.Min(P, MathF.Min(Q, R)) > Radius || MathF.Max(P, MathF.Max(Q, R)) < -Radius;
		}
		
		if (Separated(Vector3.UnitX) || Separated(Vector3.UnitY) || Separated(Vector3.UnitZ) || Separated(Vector3.Cross(B - A, C - A))) { return false; }
		
		tBool EdgeSeparated(Vector3 Edge) => Separated(Vector3.Cross(Edge, Vector3.UnitX)) || Separated(Vector3.Cross(Edge, Vector3.UnitY)) || Separated(Vector3.Cross(Edge, Vector3.UnitZ));
		return !EdgeSeparated(B - A) && !EdgeSeparated(C - B) && !EdgeSeparated(A - C);
	}
}