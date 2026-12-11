layout(std430, binding = 8) readonly buffer HqRules { int hqWeights[]; };
uniform int filterPreview;

const int orders[36] = int[36](
	0, 1, 2, 3, 4, 5, 6, 7, 8,
	2, 5, 8, 1, 4, 7, 0, 3, 6,
	8, 7, 6, 5, 4, 3, 2, 1, 0,
	6, 3, 0, 7, 4, 1, 8, 5, 2
);

ivec3 yuv(ivec4 color) {
	int red = color.r - color.g, blue = color.b - color.g;
	return ivec3(
		(1000 * color.g + 299 * red + 114 * blue) / 1000,
		(-169 * red + 500 * blue) / 1000 + 128,
		(500 * red - 81 * blue) / 1000 + 128
	);
}

bool different(ivec3 a, ivec3 b) {
	return any(greaterThan(abs(a - b), ivec3(48, 7, 6)));
}

ivec4 blendHq(ivec4 center, ivec4 diagonal, ivec4 left, ivec4 above, int weights) {
	ivec4 w = (ivec4(weights) >> ivec4(0, 8, 16, 24)) & 255;
	return (center * w.x + diagonal * w.y + left * w.z + above * w.w) >> 4;
}

void storeHq(ivec2 p, int index, ivec4 color) {
	imageStore(outputImage, p * 3 + ivec2(index % 3, index / 3), vec4(color) / 255.0);
}

void main() {
	ivec2 p = ivec2(gl_GlobalInvocationID.xy);
	ivec2 origin = ivec2(0), span = canvasSize.xy;
	if (filterPreview != 0) {
		origin = ivec2(scratchMetadata[0], scratchMetadata[1]);
		span = ivec2(scratchMetadata[2], scratchMetadata[3]) - origin + 1;
		if (!inside(p, span) || !usePixelFilter(span, previewDrawSize(span))) return;
	}
	else if (!inside(p, span)) return;

	ivec4 pixels[9];
	ivec3 colors[9];
	bool uniformColor = true;
	pixels[4] = pixelBytes(origin + p);
	colors[4] = yuv(pixels[4]);
	int pattern = 0;
	for (int i = 0; i < 9; i++) {
		if (i == 4) continue;
		pixels[i] = pixelBytes(origin + clamp(p + ivec2(i % 3, i / 3) - 1, ivec2(0), span - 1));
		colors[i] = yuv(pixels[i]);
		uniformColor = uniformColor && all(equal(pixels[i], pixels[4]));
		if (different(colors[i], colors[4])) pattern |= 1 << i;
	}
	if (uniformColor) {
		for (int i = 0; i < 9; i++) storeHq(p, i, pixels[4]);
		return;
	}

	storeHq(p, 4, pixels[4]);
	for (int rotation = 0; rotation < 36; rotation += 9) {
		int mask = 0;
		for (int i = 0; i < 9; i++) mask |= ((pattern >> orders[rotation + i]) & 1) << (i > 4 ? i - 1 : i);
		int diagonal = orders[rotation], above = orders[rotation + 1], left = orders[rotation + 3];
		int neighbours = int(different(colors[above], colors[orders[rotation + 5]]))
			| int(different(colors[orders[rotation + 7]], colors[left])) << 1
			| int(different(colors[left], colors[above])) << 2;
		int index = (neighbours * 256 + mask) * 2;
		storeHq(p, diagonal, blendHq(pixels[4], pixels[diagonal], pixels[left], pixels[above], hqWeights[index]));
		storeHq(p, above, blendHq(pixels[4], pixels[diagonal], pixels[left], pixels[above], hqWeights[index + 1]));
	}
}
