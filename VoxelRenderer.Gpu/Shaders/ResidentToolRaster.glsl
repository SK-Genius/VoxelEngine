bool candidate(int index, out ivec3 p) {
	if (tool[0] == 0)
		return false;
	if (tool[0] == 1) {
		if (index >= 135 || index / 45 == tool[2])
			return false;
		p = ivec3(tool[12], tool[13], tool[14]);
		p[index / 45] += index % 45 - 22;
		return true;
	}
	p = ivec3(index % blockSize.x, (index / blockSize.x) % blockSize.y, index / (blockSize.x * blockSize.y)) -
		(blockSize >> 1) - sceneCenter;
	if (index >= blockSize.x * blockSize.y * blockSize.z)
		return false;
	ivec3 lo = ivec3(tool[4], tool[5], tool[6]), hi = ivec3(tool[8], tool[9], tool[10]);
	if (any(lessThan(p, lo)) || any(greaterThan(p, hi)))
		return false;
	if ((tool[1] & 4) != 0) {
		ivec3 center = (hi + lo) >> 1, r = max((hi - lo) >> 1, ivec3(1));
		ivec3 q = divide(100 * abs(p - center), 1);
		q = ivec3(divide(q.x, r.x), divide(q.y, r.y), divide(q.z, r.z));
		if (q.x * q.x + q.y * q.y + q.z * q.z > 10000)
			return false;
	}
	return true;
}
void main() {
	if (int(gl_GlobalInvocationID.x) >= toolWidth)
		return;
	int index = int(gl_GlobalInvocationID.y) * toolWidth + int(gl_GlobalInvocationID.x);
	ivec3 p;
	if (!candidate(index, p))
		return;
	ivec3 base = project(p);
	base.xy += (canvasSize.xy - patternSize.xy) >> 1;
	for (int y = 0; y < patternSize.y; y++)
		for (int x = 0; x < patternSize.x; x++) {
			ivec2 uv = base.xy + ivec2(x, y);
			ivec4 pattern = patterns[x * patternSize.y + y];
			if (pattern.x == 0 || !inside(uv, canvasSize.xy) || ((uv.x ^ uv.y) & 1) == 0)
				continue;
			int i = uv.x * canvasSize.y + uv.y;
			int d = base.z + pattern.y;
			if (d > frame[i].y)
				continue;
			if (phase == 0)
				atomicMin(toolFrame[i].y, d);
			else if (d == toolFrame[i].y)
				atomicMax(toolFrame[i].w, index + 1);
		}
}
