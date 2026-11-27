using System;
using static mV3;

// Bits 0/1: yaw, 2/3: local reflections, 4..6: which face points up.
// The original sixteen orientations retain their exact meaning.
public static class mVoxelOrientation
{
	public static tV3 Direction(tV3 aPoint, tInt32 aOrientation)
	{
		var P = aPoint;
		
		if ((aOrientation & 4) != 0)
		{
			P = V3(-P.X, P.Y, P.Z);
		}
		
		if ((aOrientation & 8) != 0)
		{
			P = V3(P.X, -P.Y, P.Z);
		}

		P = (aOrientation >> 4) switch
		{
			1 => V3(P.X, -P.Z, P.Y),
			2 => V3(P.X, -P.Y, -P.Z),
			3 => V3(P.X, P.Z, -P.Y),
			4 => V3(P.Z, P.Y, -P.X),
			5 => V3(-P.Z, P.Y, P.X),
			_ => P,
		};

		for (var R = 0; R < (aOrientation & 3); R++)
		{
			P = V3(-P.Y, P.X, P.Z);
		}
		
		return P;
	}

	public static tV3 Point(tV3 aPoint, tInt32 aOrientation, tV3 aSize)
	{
		var P = Direction(aPoint, aOrientation);
		var Offset = Direction(aSize - V3(1), aOrientation);
		return P - mV3.Min(V3(), Offset);
	}

	public static (tV3 Min, tV3 Max) Bounds(tV3 aMin, tV3 aMax, tV3 aSize, tInt32 aOrientation)
	{
		var A = Point(aMin, aOrientation, aSize);
		var B = Point(aMax - V3(1), aOrientation, aSize);
		return (mV3.Min(A, B), mV3.Max(A, B) + V3(1));
	}

	public static tInt32 Turn(tInt32 aOrientation, tInt32 aAxis, tInt32 aTurns)
	{
		tV3 Rotate(tV3 P)
		{
			for (var R = 0; R < (aTurns % 4 + 4) % 4; R++)
			{
				P = aAxis switch
				{
					0 => V3(P.X, -P.Z, P.Y),
					1 => V3(P.Z, P.Y, -P.X),
					_ => V3(-P.Y, P.X, P.Z),
				};
			}
			
			return P;
		}

		var X = Rotate(Direction(V3(1, 0, 0), aOrientation & ~12));
		var Y = Rotate(Direction(V3(0, 1, 0), aOrientation & ~12));

		for (var Face = 0; Face < 6; Face++)
		{
			for (var Yaw = 0; Yaw < 4; Yaw++)
			{
				var O = Face * 16 + Yaw;
				
				if (Direction(V3(1, 0, 0), O) == X && Direction(V3(0, 1, 0), O) == Y)
				{
					return O | (aOrientation & 12);
				}
			}
		}

		throw new InvalidOperationException("Invalid voxel orientation.");
	}

	public static tInt32 Mirror(tInt32 aOrientation, tBool aWorldX) => Mirror(aOrientation, aWorldX ? 0 : 1);

	public static tInt32 Mirror(tInt32 aOrientation, tInt32 aAxis)
	{
		tV3 Reflect(tV3 P) => aAxis switch
		{
			0 => V3(-P.X, P.Y, P.Z),
			1 => V3(P.X, -P.Y, P.Z),
			2 => V3(P.X, P.Y, -P.Z),
			_ => throw new ArgumentOutOfRangeException(nameof(aAxis)),
		};
		
		var X = Reflect(Direction(V3(1, 0, 0), aOrientation));
		var Y = Reflect(Direction(V3(0, 1, 0), aOrientation));
		var Z = Reflect(Direction(V3(0, 0, 1), aOrientation));

		for (var O = 0; O < 96; O++)
		{
			if (Direction(V3(1, 0, 0), O) == X && Direction(V3(0, 1, 0), O) == Y && Direction(V3(0, 0, 1), O) == Z)
			{
				return O;
			}
		}

		throw new InvalidOperationException("Invalid voxel reflection.");
	}
}