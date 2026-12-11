using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using static mV3;
using static mVoxelRenderer;

public static partial class mVoxelEditing
{
	public sealed partial class tDocument
	{
		// Integer row/column translations are permutations of the voxel lattice.
		// Negative rotations reverse the operations, including the quarter turn.
		public tResult RotateShears(tAxis aAxis, tReal32 aDegrees, Vector3? aPivot = null)
		{
			var (U, V) = aAxis switch
			{
				tAxis.X => (1, 2),
				tAxis.Y => (2, 0),
				tAxis.Z => (0, 1),
				_ => throw new ArgumentException("Choose one rotation axis."),
			};
			
			if (!float.IsFinite(aDegrees)) { throw new ArgumentException("The angle must be finite."); }
			var Centre = LatticePivot(aPivot ?? Pivot);
			var Angle = aDegrees % 360;
			var Sign = Math.Sign(Angle);
			var Quarter = (tInt32)MathF.Floor((MathF.Abs(Angle) + 45) / 90);
			var Rest = (MathF.Abs(Angle) - Quarter * 90) * Math.PI / 180;
			var A = -Math.Tan(Rest / 2);
			var B = Math.Sin(Rest);
			
			return RemapSelection(
				P =>
				{
					var Values = new[] { P.X, P.Y, P.Z };
					var X = Values[U] - Centre[U];
					var Y = Values[V] - Centre[V];
					
					void Turn(tInt32 Direction)
					{
						for (var I = 0; I < Quarter; I++) { (X, Y) = (-Direction * Y, Direction * X); }
					}
					
					if (Sign >= 0) { Turn(1); }
					X += RoundShift(Sign * A * Y);
					Y += RoundShift(Sign * B * X);
					X += RoundShift(Sign * A * Y);
					if (Sign < 0) { Turn(-1); }
					Values[U] = checked((tInt32)(X + Centre[U]));
					Values[V] = checked((tInt32)(Y + Centre[V]));
					return V3(Values[0], Values[1], Values[2]);
				},
				Centre
			);
		}

		public tResult ShearVoxels(tInt32 aTarget, tInt32 aSource, tReal32 aFactor, Vector3? aPivot = null)
		{
			if (aTarget < 0 || aTarget > 2 || aSource < 0 || aSource > 2 || aTarget == aSource || !float.IsFinite(aFactor) || MathF.Abs(aFactor) > 1024)
			{ throw new ArgumentException("Choose different shear axes and a finite factor between -1024 and 1024."); }
			
			var Centre = aPivot ?? Pivot;
			if (!float.IsFinite(Centre.X + Centre.Y + Centre.Z) || Vector3.Abs(Centre).Length() > 10000) { throw new ArgumentException("The pivot is outside the supported coordinate range."); }
			
			return RemapSelection(
				P =>
				{
					var Values = new[] { P.X, P.Y, P.Z };
					Values[aTarget] += RoundShift(aFactor * (Values[aSource] - Centre[aSource]));
					return V3(Values[0], Values[1], Values[2]);
				},
				Pivot + AxisVector(aTarget, RoundShift(aFactor * (Pivot[aSource] - Centre[aSource])))
			);
		}

		private static Vector3 AxisVector(tInt32 Axis, tReal32 Value)
		{
			var Result = Vector3.Zero;
			Result[Axis] = Value;
			return Result;
		}
		private static tInt32 RoundShift(tReal64 Value) => checked((tInt32)Math.Round(Value, MidpointRounding.AwayFromZero));
		private static Vector3 LatticePivot(Vector3 Value)
		{
			if (!float.IsFinite(Value.X + Value.Y + Value.Z) || Vector3.Abs(Value).Length() > 10000) { throw new ArgumentException("The pivot is outside the supported coordinate range."); }
			return new(RoundShift(Value.X), RoundShift(Value.Y), RoundShift(Value.Z));
		}

		private tResult RemapSelection(Func<tV3, tV3> Map, Vector3 NewPivot)
		{
			if (SelectedCount == 0) { return Result(tChange.None); }
			var Mapped = new Dictionary<tV3, tColor>();
			var NewEdge = Edge;
			var Changed = false;
			
			foreach (var P in Occupied(true))
			{
				var Q = Map(P);
				var Required = mV3.Max(-Q * 2, Q * 2 + V3(1)).Max();
				if (Required > mVoxelSprite.cMaxEdge) { throw new ArgumentException($"The transformation requires more than {mVoxelSprite.cMaxEdge} voxels per edge. No voxels were clipped."); }
				NewEdge = Math.Max(NewEdge, Required);
				var I = Index(P);
				if (!Mapped.TryAdd(Q, Selected[I.X, I.Y, I.Z])) { throw new ArgumentException("The transformation would merge selected voxels."); }
				Changed |= P != Q;
			}
			
			if (!Changed) { return Result(tChange.None); }
			NewEdge = mVoxelSprite.CubeEdge(NewEdge);
			var NewSelected = mVoxelSprite.Create(NewEdge);
			ShareCustomColors(Original, NewSelected);
			
			foreach (var Pair in Mapped)
			{
				var I = Pair.Key + V3(NewEdge / 2);
				NewSelected[I.X, I.Y, I.Z] = Pair.Value;
			}
			
			if (NewEdge != Edge)
			{
				var Expanded = mVoxelSprite.Create(NewEdge);
				ShareCustomColors(Original, Expanded);
				var Offset = V3(NewEdge / 2) - Size / 2;
				
				for (var Z = 0; Z < Size.Z; Z++)
				for (var Y = 0; Y < Size.Y; Y++)
				for (var X = 0; X < Size.X; X++) { Expanded[X + Offset.X, Y + Offset.Y, Z + Offset.Z] = Original[X, Y, Z]; }
				
				Original = Expanded;
			}
			
			Selected = NewSelected;
			Pivot = NewPivot;
			return Refresh();
		}
	}
}