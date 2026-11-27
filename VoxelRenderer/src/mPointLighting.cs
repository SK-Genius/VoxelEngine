using System;
using System.Collections.Generic;
using System.Numerics;
using static mV2;
using static mV3;
using static mVoxelRenderer;

public static class mPointLighting
{
	public enum tShadowMode
	{
		None,
		ScreenSpace,
		VoxelSpace,
	}

	public readonly record struct tLight(
		tV3 Position,
		tV3 Color,
		tReal32 Brightness,
		tReal32 Radius,
		tShadowMode Shadows,
		tInt32 Instance = -1
	);

	public static Vector3 Vector(tV3 aP) => new(aP.X, aP.Y, aP.Z);

	public static tV3 Cell(Vector3 aP) =>
	V3((tInt32)MathF.Floor(aP.X + .5f), (tInt32)MathF.Floor(aP.Y + .5f), (tInt32)MathF.Floor(aP.Z + .5f));

	// Sparse 8^3-voxel chunks. The same open-addressed table is uploaded to the GPU.
	public sealed class tVoxelField
	{
		private readonly Dictionary<tV3, tInt32[]> Chunks = new();
		private tInt32[]? Packed;
		public tInt32 TableSize { get; private set; }
		public tInt32 Count { get; private set; }

		public static tNat32 Hash(tV3 aP) =>
		unchecked((tNat32)aP.X * 73856093u ^ (tNat32)aP.Y * 19349663u ^ (tNat32)aP.Z * 83492791u);

		public void Add(tV3 aP)
		{
			var Key = V3(aP.X >> 3, aP.Y >> 3, aP.Z >> 3);
			
			if (!Chunks.TryGetValue(Key, out var Bits))
			{
				Bits = new tInt32[16];
				Chunks.Add(Key, Bits);
			}
			
			var Index = ((aP.X & 7) * 8 + (aP.Y & 7)) * 8 + (aP.Z & 7);
			var Mask = 1 << (Index & 31);
			
			if ((Bits[Index >> 5] & Mask) == 0)
			{
				Bits[Index >> 5] |= Mask;
				Count++;
				Packed = null;
			}
		}

		public tBool Contains(tV3 aP)
		{
			var Index = ((aP.X & 7) * 8 + (aP.Y & 7)) * 8 + (aP.Z & 7);
			
			return Chunks.TryGetValue(V3(aP.X >> 3, aP.Y >> 3, aP.Z >> 3), out var Bits)
			&& (Bits[Index >> 5] & (1 << (Index & 31))) != 0;
		}

		public void UnionWith(tVoxelField aOther)
		{
			foreach (var (Key, Source) in aOther.Chunks)
			{
				if (!this.Chunks.TryGetValue(Key, out var Target))
				{
					Target = new tInt32[16];
					this.Chunks.Add(Key, Target);
				}

				for (var I = 0; I < Target.Length; I++)
				{
					var Added = Source[I] & ~Target[I];
					Target[I] |= Added;
					this.Count += BitOperations.PopCount(unchecked((tNat32)Added));
				}
			}

			this.Packed = null;
		}

		public tBool SameOccupancy(tVoxelField aOther)
		{
			if (this.Count != aOther.Count || this.Chunks.Count != aOther.Chunks.Count) { return false; }

			foreach (var (Key, Bits) in this.Chunks)
			{
				if (!aOther.Chunks.TryGetValue(Key, out var Other) || !Bits.AsSpan().SequenceEqual(Other)) { return false; }
			}

			return true;
		}

		public tInt32[] Pack()
		{
			if (Packed != null)
			{
				return Packed;
			}
			
			TableSize = 1;
			
			while (TableSize < Chunks.Count * 2)
			{
				TableSize *= 2;
			}
			
			Packed = new tInt32[TableSize * 4 + Chunks.Count * 16];
			var Offset = TableSize * 4;

			foreach (var (Key, Bits) in Chunks)
			{
				var Slot = (tInt32)(Hash(Key) & (tNat32)(TableSize - 1));
				
				while (Packed[Slot * 4 + 3] != 0)
				{
					Slot = (Slot + 1) & (TableSize - 1);
				}
				
				Packed[Slot * 4] = Key.X;
				Packed[Slot * 4 + 1] = Key.Y;
				Packed[Slot * 4 + 2] = Key.Z;
				Packed[Slot * 4 + 3] = Offset;
				Bits.CopyTo(Packed, Offset);
				Offset += 16;
			}

			return Packed;
		}

		public tBool Blocked(Vector3 aStart, Vector3 aEnd, tV3 aReceiver, tV3 aOrigin = default)
		{
			var D = aEnd - aStart;
			var P = Cell(aStart);
			var Target = Cell(aEnd);
			var Step = V3(Math.Sign(D.X), Math.Sign(D.Y), Math.Sign(D.Z));
			
			static tReal32 Next(tReal32 aP, tInt32 aCell, tReal32 aD, tInt32 aStep) =>
			aStep == 0 ? tReal32.PositiveInfinity : (aCell + aStep * .5f - aP) / aD;
			
			var T = new Vector3(
				Next(aStart.X, P.X, D.X, Step.X),
				Next(aStart.Y, P.Y, D.Y, Step.Y),
				Next(aStart.Z, P.Z, D.Z, Step.Z)
			);
			
			var Dt = new Vector3(
				Step.X == 0 ? tReal32.PositiveInfinity : MathF.Abs(1 / D.X),
				Step.Y == 0 ? tReal32.PositiveInfinity : MathF.Abs(1 / D.Y),
				Step.Z == 0 ? tReal32.PositiveInfinity : MathF.Abs(1 / D.Z)
			);

			while (P != Target)
			{
				if (P != aReceiver && Contains(P + aOrigin))
				{
					return true;
				}
				
				var Min = MathF.Min(T.X, MathF.Min(T.Y, T.Z));
				
				if (Min >= 1 || tReal32.IsInfinity(Min))
				{
					break;
				}
				
				// Advance tied axes together, including exact edge/corner crossings.
				var SX = T.X <= Min + 1e-6f;
				var SY = T.Y <= Min + 1e-6f;
				var SZ = T.Z <= Min + 1e-6f;
				P += V3(SX ? Step.X : 0, SY ? Step.Y : 0, SZ ? Step.Z : 0);
				T += new Vector3(SX ? Dt.X : 0, SY ? Dt.Y : 0, SZ ? Dt.Z : 0);
			}

			return false;
		}
	}

	public sealed class tFrame
	{
		public required tLight[] Lights;
		public required tVoxelField Voxels;
		public tV3 Center;
		public tBool ShowMap;
		public Vector3[] Map = [];

		public void PrepareMap(tV2 aSize)
		{
			if (Map.Length != aSize.X * aSize.Y)
			{
				Map = new Vector3[aSize.X * aSize.Y];
			}
			else
			{
				Array.Clear(Map);
			}
		}

		public Vector3 Irradiance(tCamera aCamera, tSprite aCanvas, tV3 aPosition, tV3 aNormal)
		{
			var Result = Vector3.Zero;
			var N = Vector3.Normalize(Vector(aNormal));

			foreach (var Light in Lights)
			{
				var D = Vector(Light.Position - aPosition);
				var Distance2 = D.LengthSquared();
				
				if (
					Light.Brightness <= 0
					|| Light.Radius <= 0
					|| Distance2 >= Light.Radius * Light.Radius
					|| Distance2 < 1e-6f
				)
				{
					continue;
				}
				
				var Distance = MathF.Sqrt(Distance2);
				var Facing = Vector3.Dot(N, D) / Distance;
				
				if (Facing <= 0)
				{
					continue;
				}
				
				// Keep fractional ray coordinates near the view origin, including in
				// large worlds. Only the sparse voxel lookup needs absolute positions.
				var Local = aPosition - Center;
				var End = Vector(Light.Position - Center);
				var Start = Vector(Local) + Vector(aNormal.Sign()) * .501f;
				
				if (Light.Shadows == tShadowMode.VoxelSpace && Voxels.Blocked(Start, End, Local, Center))
				{
					continue;
				}
				
				if (
					Light.Shadows == tShadowMode.ScreenSpace
					&& ScreenBlocked(aCamera, aCanvas, V3(), Start, End, Local)
				)
				{
					continue;
				}
				
				var Falloff = 1 - Distance / Light.Radius;
				Result += Vector(Light.Color) / 255 * (Light.Brightness * Facing * Falloff * Falloff);
			}

			return Result;
		}

		public tBool Emitter(tV3 aPosition, out tV3 aColor)
		{
			foreach (var Light in Lights)
			{
				if (Light.Position == aPosition)
				{
					aColor = Light.Color;
					return true;
				}
			}
			
			aColor = V3();
			return false;
		}
	}

	public static tV3 PositionOf(tCamera aCamera, tSprite aCanvas, tV2 aP)
	{
		var P =
		V3(ScreenToProjection(aCamera, aCanvas.Size, aP), aCanvas.Deep[aP.X, aP.Y] - aCamera.DepthOffset)
		* aCamera.InvM
		/ aCamera.Det;
		
		var Bits = aCanvas.PosBits[aP.X, aP.Y];
		
		static tInt32 Correct(tInt32 aP, tInt32 aB) =>
		(aP & 3) == aB ? aP
		: ((aP + 1) & 3) == aB ? aP + 1
		: ((aP - 1) & 3) == aB ? aP - 1 : aP + 2;
		
		return V3(Correct(P.X, (Bits >> 4) & 3), Correct(P.Y, (Bits >> 2) & 3), Correct(P.Z, Bits & 3));
	}

	public static tBool ScreenBlocked(
		tCamera aCamera,
		tSprite aCanvas,
		tV3 aCenter,
		Vector3 aStart,
		Vector3 aEnd,
		tV3 aReceiver
	)
	{
		Vector2 Project(Vector3 aWorld)
		{
			var Local = aWorld - Vector(aCenter);
			var Center = aCamera.SampleOffset(aCanvas.Size) >> 1;

			return new(
				(Vector3.Dot(Local, Vector(aCamera.M.X)) + Center.X) / aCamera.SampleSpacing,
				(Vector3.Dot(Local, Vector(aCamera.M.Y)) + Center.Y) / aCamera.SampleSpacing
			);
		}

		var From = Project(aStart);
		var D = Project(aEnd) - From;
		var EndT = 1f;
		
		if (D.X > 0)
		{
			EndT = MathF.Min(EndT, (aCanvas.Size.X - 1 - From.X) / D.X);
		}
		else if (D.X < 0)
		{
			EndT = MathF.Min(EndT, -From.X / D.X);
		}
		
		if (D.Y > 0)
		{
			EndT = MathF.Min(EndT, (aCanvas.Size.Y - 1 - From.Y) / D.Y);
		}
		else if (D.Y < 0)
		{
			EndT = MathF.Min(EndT, -From.Y / D.Y);
		}
		
		if (EndT <= 0)
		{
			return false;
		}
		
		var Steps = Math.Max(1, (tInt32)MathF.Ceiling(MathF.Max(MathF.Abs(D.X), MathF.Abs(D.Y)) * MathF.Max(0, EndT)));

		for (var I = 1; I <= Steps; I++)
		{
			var T = EndT * I / Steps;
			
			if (T >= 1)
			{
				break;
			}
			
			var At = From + D * T;
			var UV = V2((tInt32)MathF.Floor(At.X + .5f), (tInt32)MathF.Floor(At.Y + .5f));
			
			if (
				!UV.IsInRange(V2(), aCanvas.Size - V2(1))
				|| aCanvas.Color[UV.X, UV.Y].IsEmpty()
				|| aCanvas.Color[UV.X, UV.Y].IsTransparent()
			)
			{
				continue;
			}
			
			var P = PositionOf(aCamera, aCanvas, UV) + aCenter;
			
			if (P == aReceiver || P == Cell(aEnd))
			{
				continue;
			}
			
			var Delta = Vector3.Abs(Vector(P) - Vector3.Lerp(aStart, aEnd, T));
			
			if (MathF.Max(Delta.X, MathF.Max(Delta.Y, Delta.Z)) <= .75f)
			{
				return true;
			}
		}

		return false;
	}

	public static tNat32 Color(tV3 aMaterial, Vector3 aLight)
	{
		var C = Vector3.Clamp(Vector(aMaterial) * aLight, Vector3.Zero, new Vector3(255));
		return 0xff000000u | ((tNat32)C.X << 16) | ((tNat32)C.Y << 8) | (tNat32)C.Z;
	}
}