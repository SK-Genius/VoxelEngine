using System;
using System.Collections.Generic;
using static mVoxelRenderer;

// Persistent voxel snapshots. Branches and uniform leaves never change; edits
// replace only the ancestors of changed octants. No dense array is retained.
public static class mVoxelOctree
{
	private sealed class tNode
	{
		internal readonly tNat8 Value;
		internal readonly tNode[]? Children;
		internal tNode(tNat8 aValue) => Value = aValue;
		internal tNode(tNode[] aChildren) => Children = aChildren;
	}

	private static readonly tNode[] cLeaves = CreateLeaves();
	private static tNode[] CreateLeaves()
	{
		var Result = new tNode[256];
		for (var I = 0; I < Result.Length; I++) { Result[I] = new((tNat8)I); }
		return Result;
	}

	public sealed class tTree
	{
		private readonly tNode Root;
		public tInt32 Edge { get; }
		public tNat8 First { get; }
		public tNat8 Second { get; }
		public tBool Smoothing => SmoothMode != tSmoothingMode.Off;
		public tSmoothingMode SmoothMode { get; }

		private tTree(tInt32 aEdge, tNode aRoot, tNat8 aFirst, tNat8 aSecond, tSmoothingMode aSmoothing)
		{
			Edge = aEdge;
			Root = aRoot;
			First = aFirst;
			Second = aSecond;
			SmoothMode = aSmoothing;
		}

		public static tTree Capture(tColor[,,] aVoxels, tTree? aPrevious = null)
		{
			mVoxelSprite.ValidateSize(aVoxels.GetSize());
			var N = aVoxels.GetLength(0);
			var Previous = aPrevious?.Edge == N ? aPrevious.Root : null;
			var Root = Build(Previous, 0, 0, 0, N);
			var Colors = CustomColors(aVoxels);
			if (aPrevious?.Edge == N && ReferenceEquals(Root, aPrevious.Root) && aPrevious.First == Colors.First.Value && aPrevious.Second == Colors.Second.Value && aPrevious.SmoothMode == Colors.SmoothMode) { return aPrevious; }
			return new(N, Root, Colors.First.Value, Colors.Second.Value, Colors.SmoothMode);

			tNode Build(tNode? Old, tInt32 X, tInt32 Y, tInt32 Z, tInt32 Size)
			{
				if (Size == 1) { return cLeaves[aVoxels[X, Y, Z].Value]; }
				
				if (Old?.Children == null)
				{
					var Value = aVoxels[X, Y, Z].Value;
					var Uniform = true;
					
					for (var DX = X; DX < X + Size && Uniform; DX++)
					for (var DY = Y; DY < Y + Size && Uniform; DY++)
					for (var DZ = Z; DZ < Z + Size; DZ++) { if (aVoxels[DX, DY, DZ].Value != Value) { Uniform = false; break; } }
					
					if (Uniform) { return cLeaves[Value]; }
				}
				
				var Half = Size / 2;
				tNode Child(tInt32 I) => Build(Old?.Children?[I] ?? Old, X + ((I & 1) == 0 ? 0 : Half), Y + ((I & 2) == 0 ? 0 : Half), Z + ((I & 4) == 0 ? 0 : Half), Half);
				var C0 = Child(0);
				var C1 = Child(1);
				var C2 = Child(2);
				var C3 = Child(3);
				var C4 = Child(4);
				var C5 = Child(5);
				var C6 = Child(6);
				var C7 = Child(7);
				if (C0.Children == null && ReferenceEquals(C0, C1) && ReferenceEquals(C0, C2) && ReferenceEquals(C0, C3) && ReferenceEquals(C0, C4) && ReferenceEquals(C0, C5) && ReferenceEquals(C0, C6) && ReferenceEquals(C0, C7)) { return C0; }
				if (Old?.Children is { } P && ReferenceEquals(P[0], C0) && ReferenceEquals(P[1], C1) && ReferenceEquals(P[2], C2) && ReferenceEquals(P[3], C3) && ReferenceEquals(P[4], C4) && ReferenceEquals(P[5], C5) && ReferenceEquals(P[6], C6) && ReferenceEquals(P[7], C7)) { return Old; }
				return new([C0, C1, C2, C3, C4, C5, C6, C7]);
			}
		}

		public tNat8 Get(tInt32 aX, tInt32 aY, tInt32 aZ)
		{
			if ((uint)aX >= Edge || (uint)aY >= Edge || (uint)aZ >= Edge) { throw new ArgumentOutOfRangeException(nameof(aX)); }
			var Node = Root;
			
			for (var Half = Edge / 2; Node.Children != null; Half /= 2)
			{
				var Child = (aX & Half) == 0 ? 0 : 1;
				if ((aY & Half) != 0) { Child |= 2; }
				if ((aZ & Half) != 0) { Child |= 4; }
				Node = Node.Children[Child];
			}
			
			return Node.Value;
		}

		public tColor[,,] ToArray()
		{
			var Result = mVoxelSprite.Create(Edge);
			Fill(Root, 0, 0, 0, Edge);
			CustomColors(Result).First = new() { Value = First };
			CustomColors(Result).Second = new() { Value = Second };
			CustomColors(Result).SmoothMode = SmoothMode;
			return Result;
			
			void Fill(tNode Node, tInt32 X, tInt32 Y, tInt32 Z, tInt32 Size)
			{
				if (Node.Children == null)
				{
					if (Node.Value == 0) { return; }
					
					for (var DX = X; DX < X + Size; DX++)
					for (var DY = Y; DY < Y + Size; DY++)
					for (var DZ = Z; DZ < Z + Size; DZ++) { Result[DX, DY, DZ].Value = Node.Value; }
					
					return;
				}
				
				var Half = Size / 2;
				for (var I = 0; I < 8; I++) { Fill(Node.Children[I], X + ((I & 1) == 0 ? 0 : Half), Y + ((I & 2) == 0 ? 0 : Half), Z + ((I & 4) == 0 ? 0 : Half), Half); }
			}
		}

		public tBool Same(tTree aOther)
		{
			return Edge == aOther.Edge && First == aOther.First && Second == aOther.Second && SmoothMode == aOther.SmoothMode && Equal(Root, aOther.Root);
			
			static tBool Equal(tNode A, tNode B)
			{
				if (ReferenceEquals(A, B)) { return true; }
				if (A.Children == null || B.Children == null) { return false; }
				for (var I = 0; I < 8; I++) { if (!Equal(A.Children[I], B.Children[I])) { return false; } }
				return true;
			}
		}

		// Count the physical union, not every snapshot's logical cube size.
		public static tInt64 SharedBytes(IEnumerable<tTree> aTrees)
		{
			var Seen = new HashSet<tNode>();
			var Roots = new HashSet<tTree>();
			foreach (var Tree in aTrees) { if (Roots.Add(Tree)) { Visit(Tree.Root); } }
			return Seen.Count * 128L + Roots.Count * 56L;
			
			void Visit(tNode Node)
			{
				if (Node.Children == null || !Seen.Add(Node)) { return; }
				foreach (var Child in Node.Children) { Visit(Child); }
			}
		}
	}
}