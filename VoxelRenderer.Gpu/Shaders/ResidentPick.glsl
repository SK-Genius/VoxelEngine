void main() {
	if (any(notEqual(gl_GlobalInvocationID, uvec3(0))))
		return;
	ivec2 uv = pickPosition.xy;
	if (!inside(uv, canvasSize.xy)) {
		pick[0] = 0;
		pick[1] = EMPTY;
		pick[2] = 0;
		pick[3] = -1;
		pick[4] = pick[5] = pick[6] = 0;
		return;
	}
	int i = uv.x * canvasSize.y + uv.y;
	if (pixelSamples == 2 && winners[i] == 0) {
		for (int j = 1; j < 4; j++) {
			ivec2 other = uv ^ ivec2(j & 1, j >> 1);
			if (!inside(other, canvasSize.xy)) continue;
			int at = other.x * canvasSize.y + other.y;
			if (winners[at] == 0) continue;
			uv = other;
			i = at;
			break;
		}
	}
	ivec4 value = frame[i];
	ivec3 p = value.x == 0 ? ivec3(0) : positionOf(uv, value);
	pick[0] = value.x;
	pick[1] = value.y;
	pick[2] = value.z;
	int n = winners[i] - 1;
	pick[3] = n < 0 ? -1 : instances[n].world.w;
	pick[4] = p.x;
	pick[5] = p.y;
	pick[6] = p.z;
}
