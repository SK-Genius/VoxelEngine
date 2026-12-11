void main() {
	ivec2 uv = ivec2(gl_GlobalInvocationID.xy);
	if (!inside(uv, smoothSize.xy)) return;
	int i = uv.x * smoothSize.y + uv.y;
	int count = 0, depth = 0;
	ivec3 normal = ivec3(0);
	for (int y = 0; y < smoothingScale; y++) for (int x = 0; x < smoothingScale; x++) {
		ivec2 p = uv * smoothingScale + ivec2(x, y);
		ivec4 sampleValue = atlas[p.x * spriteSize.y + p.y];
		if (sampleValue.x == 0) continue;
		count++; depth += sampleValue.y;
		normal += normalOf(sampleValue.z);
	}
	frame[i] = ivec4(0, EMPTY, 0, 0);
	if (count * 2 <= smoothingScale * smoothingScale) return;
	int d = clamp(int(roundEven((double(depth) / double(count) - double(depthOffset)) / double(smoothingScale) + double(depthOffset))), -32768, 32766);
	ivec3 pixel = ivec3(uv * pixelStep + spriteClip.xy - spriteFullSize.xy / 2, d - depthOffset);
	ivec3 p = divide(ivec3(inverseX.x * pixel.x + inverseX.y * pixel.y + inverseX.z * pixel.z,
		inverseY.x * pixel.x + inverseY.y * pixel.y + inverseY.z * pixel.z,
		inverseZ.x * pixel.x + inverseZ.y * pixel.y + inverseZ.z * pixel.z), determinant);
	ivec3 nearest = p;
	int distance = 2147483647;
	int color = 0;
	// References come only from covered subpixels; ties retain raster order.
	for (int y = 0; y < smoothingScale; y++) for (int x = 0; x < smoothingScale; x++) {
		ivec2 uvHigh = uv * smoothingScale + ivec2(x, y);
		ivec4 value = atlas[uvHigh.x * spriteSize.y + uvHigh.y];
		if (value.x == 0) continue;
		int reference = value.w;
		ivec3 candidate = ivec3(reference % smoothDimensions.x, (reference / smoothDimensions.x) % smoothDimensions.y, reference / (smoothDimensions.x * smoothDimensions.y)) - smoothDimensions / 2;
		ivec3 delta = candidate - p;
		int d2 = delta.x * delta.x + delta.y * delta.y + delta.z * delta.z;
		if (d2 < distance) { distance = d2; nearest = candidate; color = value.x; }
	}
	frame[i] = ivec4(color, d, encodeNormal(normal), bits(nearest));
}
