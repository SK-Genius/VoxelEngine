using System;
using System.Buffers;
using System.Collections.Generic;
using static mV3;
using static mVoxelRenderer;

public static partial class mGpuResidentRenderer
{
	private const tInt32 cBrickEdge = 64;

	private readonly record struct tVoxelBrick(tInt32 Index, tV3 Origin, tV3 Size);

	public sealed partial class tRenderer
	{
		private static unsafe (tInt32[] Table, List<tVoxelBrick> Bricks, tInt32 Bytes) InspectVoxels(
			tColor[,,] aSource,
			tAsset aAsset
		)
		{
			var Size = aAsset.Size;
			var Grid = (Size + V3(cBrickEdge - 1)) / cBrickEdge;
			var Sparse = Size.Abs().Max() > cBrickEdge;
			var Table = Sparse ? new tInt32[Grid.X * Grid.Y * Grid.Z * 2] : [];
			var Bricks = new List<tVoxelBrick>();
			var Min = Size;
			var Max = V3(-1);
			var Materials = 0;
			var Bytes = Table.Length * sizeof(tInt32);

			fixed (tColor* Source = aSource)
			{
				for (var BX = 0; BX < Grid.X; BX++)
				for (var BY = 0; BY < Grid.Y; BY++)
				for (var BZ = 0; BZ < Grid.Z; BZ++)
				{
					var Origin = V3(BX, BY, BZ) * cBrickEdge;
					var End = mV3.Min(Size, Origin + V3(cBrickEdge));
					var Occupied = false;

					for (var X = Origin.X; X < End.X; X++)
					for (var Y = Origin.Y; Y < End.Y; Y++)
					{
						var Row = Source + (X * Size.Y + Y) * Size.Z;

						for (var Z = Origin.Z; Z < End.Z; Z++)
						{
							var Color = Row[Z];
							if (Color.IsEmpty()) { continue; }
							Occupied = true;
							Materials |= Color.IsTransparent() ? 2 : 1;
							if ((Color.Value & 127) >= cCustomColor1) { Materials |= 4; }
							var P = V3(X, Y, Z);
							Min = mV3.Min(Min, P);
							Max = mV3.Max(Max, P + V3(1));
						}
					}

					if (Sparse && Occupied)
					{
						var Index = (BX * Grid.Y + BY) * Grid.Z + BZ;
						var Dimensions = End - Origin;
						Table[Index] = Bytes;
						Table[Table.Length / 2 + Bricks.Count] = Index;
						Bricks.Add(new(Index, Origin, Dimensions));
						Bytes += (Dimensions.X * Dimensions.Y * Dimensions.Z + 3) & ~3;
					}
				}
			}

			aAsset.Empty = Max.X < 0;
			aAsset.Min = aAsset.Empty ? V3() : Min;
			aAsset.Max = aAsset.Empty ? Size : Max;
			aAsset.Materials = (tNat8)Materials;
			var DenseBytes = (aSource.Length + 3) & ~3;
			aAsset.BrickCount = Sparse && Bytes < DenseBytes ? Bricks.Count : -1;
			return (Table, Bricks, aAsset.BrickCount >= 0 ? Bytes : DenseBytes);
		}

		private unsafe void UploadVoxelSource(
			tAsset aAsset,
			tColor[,,] aSource,
			tInt32[] aTable,
			List<tVoxelBrick> aBricks
		)
		{
			if (aAsset.BrickCount < 0)
			{
				this.GL.UploadVoxels(aAsset.Buffer, aSource);
				this.Statistics.VoxelUploadBytes += aSource.Length;
				return;
			}

			this.GL.Allocate(aAsset.Buffer, (tInt32)aAsset.Bytes);
			this.GL.Update(aAsset.Buffer, aTable);
			this.Statistics.CommandUploadBytes += aTable.Length * sizeof(tInt32);
			if (aBricks.Count == 0) { return; }
			var Scratch = ArrayPool<tNat8>.Shared.Rent(cBrickEdge * cBrickEdge * cBrickEdge);

			try
			{
				fixed (tColor* Source = aSource)
				fixed (tNat8* Target = Scratch)
				{
					foreach (var Brick in aBricks)
					{
						var At = 0;
						var Origin = Brick.Origin;
						var End = Origin + Brick.Size;

						for (var X = Origin.X; X < End.X; X++)
						for (var Y = Origin.Y; Y < End.Y; Y++)
						{
							var Row = Source + (X * aAsset.Size.Y + Y) * aAsset.Size.Z + Origin.Z;
							new ReadOnlySpan<tNat8>(Row, Brick.Size.Z).CopyTo(Scratch.AsSpan(At));
							At += Brick.Size.Z;
						}

						this.GL.Update(aAsset.Buffer, (IntPtr)Target, At, aTable[Brick.Index]);
						this.Statistics.VoxelUploadBytes += At;
					}
				}
			}
			finally { ArrayPool<tNat8>.Shared.Return(Scratch); }
		}

		private void DispatchSourceVoxels(tAsset aAsset, tV3 aDenseSize)
		{
			if (aAsset.BrickCount < 0) { this.GL.Dispatch(aDenseSize.X, aDenseSize.Y * aDenseSize.Z); }
			else { this.GL.Dispatch(cBrickEdge, cBrickEdge * cBrickEdge, aAsset.BrickCount); }
		}
	}
}