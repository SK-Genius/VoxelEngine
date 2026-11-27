void main() {
	ivec2 uv = ivec2(gl_GlobalInvocationID.xy);
	if (!inside(uv, smoothSize.xy)) return;
	int i = uv.x * smoothSize.y + uv.y;
	int count = 0, depth = 0;
	ivec3 color = ivec3(0), normal = ivec3(0);
	for (int y = 0; y < smoothingScale; y++) for (int x = 0; x < smoothingScale; x++) {
		ivec2 p = uv * smoothingScale + ivec2(x, y);
		ivec4 sampleValue = atlas[p.x * spriteSize.y + p.y];
		if (sampleValue.x == 0) continue;
		count++; depth += sampleValue.y;
		color += colorRgb(materialColor(sampleValue.x, smoothingColors));
		normal += normalOf(sampleValue.z);
	}
	frame[i] = ivec4(0, EMPTY, 0, 0);
	if (count * 2 <= smoothingScale * smoothingScale) return;
	color /= count;
	int d = clamp(int(roundEven((double(depth) / double(count) - double(depthOffset)) / double(smoothingScale) + double(depthOffset))), -32768, 32766);
	ivec3 pixel = ivec3(uv * pixelStep + spriteClip.xy - spriteFullSize.xy / 2, d - depthOffset);
	ivec3 p = divide(ivec3(inverseX.x * pixel.x + inverseX.y * pixel.y + inverseX.z * pixel.z,
		inverseY.x * pixel.x + inverseY.y * pixel.y + inverseY.z * pixel.z,
		inverseZ.x * pixel.x + inverseZ.y * pixel.y + inverseZ.z * pixel.z), determinant);
	p = clamp(p, -smoothDimensions / 2, smoothDimensions - ivec3(1) - smoothDimensions / 2);
	ivec3 nearest = p;
	int distance = 2147483647;
	for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) for (int z = -1; z <= 1; z++) {
		ivec3 candidate = p + ivec3(x, y, z);
		if (!sourceFilled(candidate + smoothDimensions / 2)) continue;
		int d2 = x * x + y * y + z * z;
		if (d2 < distance) { distance = d2; nearest = candidate; }
	}
	int rgbValue = 0x1000000 | (color.x << 16) | (color.y << 8) | color.z | (materialPass == 1 ? 0x2000000 : 0);
	frame[i] = ivec4(rgbValue, d, encodeNormal(normal), bits(nearest));
}
