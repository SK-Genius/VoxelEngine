void main() {
	if (phase == 2) {
		ivec2 uv = ivec2(gl_GlobalInvocationID.xy);
		if (!inside(uv, spriteSize.xy))
			return;
		int i = atlasBase + uv.x * spriteSize.y + uv.y;
		int order = atlas[spriteAddress(i)].w - 1;
		if (order < 0)
			return;
		ivec3 q = ivec3(order % blockSize.x, (order / blockSize.x) % blockSize.y, order / (blockSize.x * blockSize.y));
		q = unrotated(q);
		ivec3 p = rotated(q);
		ivec2 patternUV = uv * pixelStep + spriteClip.xy - project(p).xy - ((spriteFullSize.xy - patternSize.xy) >> 1);
		ivec4 pattern = patterns[patternUV.x * patternSize.y + patternUV.y];
		atlas[spriteAddress(i)] = ivec4(voxel(q), atlas[spriteAddress(i)].y, (pattern.z & 255) | ((pattern.w & 255) << 8), bits(p));
		return;
	}
	ivec3 q = ivec3(gl_GlobalInvocationID.x, int(gl_GlobalInvocationID.y) % blockSize.y,
					int(gl_GlobalInvocationID.y) / blockSize.y);
	if (any(greaterThanEqual(q, blockSize)))
		return;
	int c = voxel(q);
	if ((c & 127) == 0 || int((c & 128) != 0) != materialPass)
		return;
	ivec3 p = rotated(q);
	ivec3 b = project(p);
	b.xy += ((spriteFullSize.xy - patternSize.xy) >> 1) - spriteClip.xy;
	ivec3 r = p + cropCenter;
	int order = (r.z * blockSize.y + r.y) * blockSize.x + r.x + 1;
	ivec2 lo = max(ivec2(0), divide(b.xy + ivec2(pixelStep - 1), pixelStep));
	ivec2 hi = min(spriteSize.xy, divide(b.xy + patternSize.xy + ivec2(pixelStep - 1), pixelStep));
	for (int y = lo.y; y < hi.y; y++)
		for (int x = lo.x; x < hi.x; x++) {
			ivec2 uv = ivec2(x, y);
			ivec2 sampleUV = uv * pixelStep - b.xy;
			ivec4 pat = patterns[sampleUV.x * patternSize.y + sampleUV.y];
			if (pat.x == 0)
				continue;
			int i = atlasBase + uv.x * spriteSize.y + uv.y;
			int d = b.z + pat.y;
			if (phase == 0)
				atomicMin(atlas[spriteAddress(i)].y, d);
			else if (d == atlas[spriteAddress(i)].y)
				atomicMax(atlas[spriteAddress(i)].w, order);
		}
}
