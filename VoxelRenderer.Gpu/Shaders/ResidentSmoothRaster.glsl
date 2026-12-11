void main() {
	if (phase == 2) {
		ivec2 uv = ivec2(gl_GlobalInvocationID.xy);
		if (!inside(uv, spriteSize.xy)) return;
		int i = uv.x * spriteSize.y + uv.y;
		int order = atlas[i].w - 1;
		if (order < 0) return;
		ivec3 dimensions = smoothVoxelSize();
		ivec3 q = ivec3(order % dimensions.x, (order / dimensions.x) % dimensions.y, order / (dimensions.x * dimensions.y));
		ivec3 p = q - dimensions / 2;
		ivec2 sampleUV = uv * pixelStep + spriteClip.xy - project(p).xy - ((spriteFullSize.xy - patternSize.xy) >> 1);
		ivec4 pat = patterns[sampleUV.x * patternSize.y + sampleUV.y];
		ivec3 source;
		int c = smoothColor(q / smoothingScale, q % smoothingScale - ivec3(smoothingScale == 3 ? 1 : 0), ivec4(0), source);
		int reference = (source.z * smoothDimensions.y + source.y) * smoothDimensions.x + source.x;
		atlas[i] = ivec4(c, atlas[i].y, (pat.z & 255) | ((pat.w & 255) << 8), reference);
		return;
	}
	ivec3 q = ivec3(gl_GlobalInvocationID.x, int(gl_GlobalInvocationID.y) % smoothDimensions.y, int(gl_GlobalInvocationID.y) / smoothDimensions.y);
	if (any(greaterThanEqual(q, smoothDimensions))) return;
	ivec2 center = project((q - smoothDimensions / 2) * smoothingScale).xy + ((spriteFullSize.xy - patternSize.xy) >> 1) - spriteClip.xy;
	ivec2 margin = ivec2(abs(matrixX.x) + abs(matrixX.y) + abs(matrixX.z), abs(matrixY.x) + abs(matrixY.y) + abs(matrixY.z));
	if (any(lessThanEqual(center + margin + patternSize.xy, ivec2(0))) || any(greaterThanEqual(center - margin, spriteSize.xy * pixelStep))) return;
	ivec3 dimensions = smoothVoxelSize();
	ivec4 clip = ivec4(0);
	if ((smoothingMode == 1 && sourceFilled(q)) || (smoothingMode == 5 && !sourceFilled(q))) clip = strictClip(q, smoothingMode == 5);
	int start = smoothingScale == 3 ? -1 : 0;
	for (int subIndex = 0; subIndex < smoothSubcellCount; subIndex++) {
		ivec3 delta = ivec3(subIndex % smoothingScale, (subIndex / smoothingScale) % smoothingScale, subIndex / (smoothingScale * smoothingScale)) + ivec3(start);
		ivec3 source;
		int c = smoothColor(q, delta, clip, source);
		if ((c & 127) == 0 || int((c & 128) != 0) != materialPass) continue;
		ivec3 sub = q * smoothingScale + delta - ivec3(start);
		if (any(greaterThanEqual(sub, dimensions))) continue;
		ivec3 p = sub - dimensions / 2;
		ivec3 b = project(p);
		b.xy += ((spriteFullSize.xy - patternSize.xy) >> 1) - spriteClip.xy;
		int order = (sub.z * dimensions.y + sub.y) * dimensions.x + sub.x + 1;
		ivec2 lo = max(ivec2(0), divide(b.xy + ivec2(pixelStep - 1), pixelStep));
		ivec2 hi = min(spriteSize.xy, divide(b.xy + patternSize.xy + ivec2(pixelStep - 1), pixelStep));
		for (int v = lo.y; v < hi.y; v++) for (int u = lo.x; u < hi.x; u++) {
			ivec2 sampleUV = ivec2(u, v) * pixelStep - b.xy;
			ivec4 pat = patterns[sampleUV.x * patternSize.y + sampleUV.y];
			if (pat.x == 0) continue;
			int i = u * spriteSize.y + v;
			int d = b.z + pat.y;
			if (phase == 0) atomicMin(atlas[i].y, d);
			else if (d == atlas[i].y) atomicMax(atlas[i].w, order);
		}
	}
}
