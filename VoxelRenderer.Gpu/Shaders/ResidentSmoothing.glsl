uniform ivec3 smoothDimensions, smoothSize, smoothOutputSize, smoothOutputOffset;
uniform int smoothingMode, smoothingScale;
uniform int strictSampleCount, strictPatternCount;
uniform int smoothSubcellCount, smoothCornerCount, smoothStayCount;

// Read the oriented, odd-sized source window directly from the original voxels.
int sourceCell(ivec3 local) {
	if (any(lessThan(local, ivec3(0))) || any(greaterThanEqual(local, smoothDimensions))) return 0;
	ivec3 p = local + cropCenter - smoothDimensions / 2;
	p = unrotated(p);
	if (any(lessThan(p, ivec3(0))) || any(greaterThanEqual(p, blockSize))) return 0;
	return voxel(p);
}
bool sourceFilled(ivec3 p) { return (sourceCell(p) & 127) != 0; }

// Virtual Scale3Smooth: no 27-times-larger voxel buffer is allocated or copied.
int shrinkColor(ivec3 q, ivec3 delta, out ivec3 source) {
	source = q;
	int c = sourceCell(q);
	bool empty = (c & 127) == 0;
	if (empty && any(equal(delta, ivec3(0)))) return 0;
	bool x = delta.x == 0 || sourceFilled(q + ivec3(delta.x, 0, 0));
	bool y = delta.y == 0 || sourceFilled(q + ivec3(0, delta.y, 0));
	bool z = delta.z == 0 || sourceFilled(q + ivec3(0, 0, delta.z));
	if (empty) {
		if (!x || !y || !z) return 0;
		int a = sourceCell(q + ivec3(delta.x, 0, 0));
		int b = sourceCell(q + ivec3(0, delta.y, 0));
		int d = sourceCell(q + ivec3(0, 0, delta.z));
		if (a == b || a == d) { source = q + ivec3(delta.x, 0, 0); return a; }
		if (b == d) { source = q + ivec3(0, delta.y, 0); return b; }
		return 0;
	}
	if (x && y && z) return c;
	int axes = int(delta.x != 0) + int(delta.y != 0) + int(delta.z != 0);
	if (axes >= 2 && sourceFilled(q + delta)) return c;
	if (axes == 3 && ((z && sourceFilled(q + ivec3(delta.xy, 0)))
		|| (y && sourceFilled(q + ivec3(delta.x, 0, delta.z)))
		|| (x && sourceFilled(q + ivec3(0, delta.yz))))) return c;
	return 0;
}

int smoothColor(ivec3 q, ivec3 delta, ivec4 clip, out ivec3 source) {
	source = q;
	int plane = delta.x + clip.x * delta.y + clip.y * delta.z;
	bool allowed = clip.x == 0 || (plane >= clip.z && plane <= clip.w);
	if (smoothingMode == 1) {
		if (phase == 2) return sourceCell(q);
		return sourceFilled(q) && allowed ? shrinkColor(q, delta, source) : 0;
	}
	int center = sourceCell(q);
	if (smoothingMode == 3) {
		ivec3 bestSource;
		int best = shrinkColor(q, delta, bestSource);
		for (int neighborIndex = 0; neighborIndex < smoothStayCount; neighborIndex++) {
			int axis = neighborIndex / 2, sign = (neighborIndex & 1) == 0 ? -1 : 1;
			ivec3 d = delta;
			d[axis] += sign;
			ivec3 shift = ivec3(d.x < -1 ? -1 : d.x > 1 ? 1 : 0, d.y < -1 ? -1 : d.y > 1 ? 1 : 0, d.z < -1 ? -1 : d.z > 1 ? 1 : 0);
			ivec3 neighborSource;
			int c = shrinkColor(q + shift, d - shift * 3, neighborSource);
			if ((c & 127) != 0 && ((best & 127) == 0 || c < best)) { best = c; bestSource = neighborSource; }
		}
		if ((center & 127) == 0) source = bestSource;
		return (best & 127) == 0 ? 0 : (center & 127) != 0 ? center : best;
	}
	if (smoothingMode == 5) {
		if ((center & 127) != 0) return center;
		bool x = delta.x == 0 || !sourceFilled(q + ivec3(delta.x, 0, 0));
		bool y = delta.y == 0 || !sourceFilled(q + ivec3(0, delta.y, 0));
		bool z = delta.z == 0 || !sourceFilled(q + ivec3(0, 0, delta.z));
		int axes = int(delta.x != 0) + int(delta.y != 0) + int(delta.z != 0);
		bool removed = (x && y && z) || (axes >= 2 && !sourceFilled(q + delta))
			|| (axes == 3 && ((z && !sourceFilled(q + ivec3(delta.xy, 0)))
				|| (y && !sourceFilled(q + ivec3(delta.x, 0, delta.z))) || (x && !sourceFilled(q + ivec3(0, delta.yz)))));
		if (phase != 2 && removed && allowed) return 0;
	}
	int colors[8];
	int mask = 0;
	for (int i = 0; i < smoothCornerCount; i++) {
		ivec3 p = ivec3((i & 1) == 0 ? 0 : delta.x, (i & 2) == 0 ? 0 : delta.y, (i & 4) == 0 ? 0 : delta.z);
		colors[i] = sourceCell(q + p);
		if ((colors[i] & 127) != 0) mask |= 1 << i;
	}
	if (smoothingMode == 2 || smoothingMode == 4) {
		int test = smoothingMode == 4 ? mask ^ 255 : mask;
		bool hull = (test & 129) == 129 || (test & 66) == 66 || (test & 36) == 36 || (test & 24) == 24
			|| (test & 105) == 105 || (test & 150) == 150;
		if (hull == (smoothingMode == 4)) return 0;
	}
	int best = 0, bestWeight = 0;
	for (int i = 0; i < smoothCornerCount; i++) {
		if ((colors[i] & 127) == 0) continue;
		int total = 0;
		for (int j = 0; j < smoothCornerCount; j++) if (colors[i] == colors[j]) total++;
		if (total > bestWeight || (total == bestWeight && colors[i] < best)) {
			best = colors[i]; bestWeight = total;
			source = q + ivec3((i & 1) == 0 ? 0 : delta.x, (i & 2) == 0 ? 0 : delta.y, (i & 4) == 0 ? 0 : delta.z);
		}
	}
	if ((best & 127) == 0 && smoothingMode == 5) {
		int distance = 2147483647;
		for (int sampleIndex = 0; sampleIndex < strictSampleCount; sampleIndex++) {
			int x = sampleIndex % 3 - 1, y = (sampleIndex / 3) % 3 - 1, z = sampleIndex / 9 - 1;
			int c = sourceCell(q + ivec3(x,y,z));
			int d = x*x + y*y + z*z;
			if ((c & 127) != 0 && (d < distance || (d == distance && c < best))) { best = c; distance = d; source = q + ivec3(x,y,z); }
		}
	}
	return best;
}

ivec3 smoothVoxelSize() {
	return smoothingScale == 2 ? (smoothDimensions - ivec3(1)) * 2 + ivec3(1) : smoothDimensions * 3;
}

int encodeNormal(ivec3 n) {
	dvec3 v = dvec3(n);
	double length = sqrt(dot(v, v));
	if (length == 0.0) return 0;
	int x = int(roundEven(v.x * 127.0 / length));
	int y = int(roundEven(-v.y * 127.0 / length));
	return (x & 255) | ((y & 255) << 8);
}
