uniform int pixelFilter;

ivec4 pixelBytes(ivec2 p) {
	return ivec4(round(imageLoad(sourceImage, p) * 255.0));
}

bool usePixelFilter(ivec2 span, ivec2 draw) {
	return pixelFilter != 0 && any(notEqual(span, draw)) && all(greaterThanEqual(draw, span));
}

ivec2 filterCoordinate(int pixel, int source, int target) {
	int numerator = (2 * pixel + 1) * source;
	int denominator = 2 * target;
	int fixedPart = numerator % denominator * 256 / denominator - 128;
	return ivec2(numerator / denominator + (fixedPart >> 8), fixedPart & 255);
}

int cubicOuter(int t) { return -(t * (256 - t) * (256 - t) + 65536) / 131072; }
int cubicInner(int t) { return 256 - ((1280 - 3 * t) * t * t + 65536) / 131072; }

ivec4 filterWeights(int t, bool cubic) {
	if (!cubic) return ivec4(256 - t, t, 0, 0);
	int first = cubicOuter(t);
	int third = cubicInner(256 - t);
	int last = cubicOuter(256 - t);
	return ivec4(first, 256 - first - third - last, third, last);
}

ivec4 interpolatePixel(ivec2 origin, ivec2 span, ivec2 draw, ivec2 p, bool cubic) {
	ivec2 x = filterCoordinate(p.x, span.x, draw.x);
	ivec2 y = filterCoordinate(p.y, span.y, draw.y);
	ivec4 horizontal = filterWeights(x.y, cubic);
	ivec4 vertical = filterWeights(y.y, cubic);
	ivec4 sum = ivec4(0);
	int taps = cubic ? 4 : 2;
	ivec2 offset = ivec2(x.x, y.x) - (cubic ? 1 : 0);
	for (int j = 0; j < taps; j++) {
		for (int i = 0; i < taps; i++) {
			ivec2 samplePoint = origin + clamp(offset + ivec2(i, j), ivec2(0), span - 1);
			sum += pixelBytes(samplePoint) * horizontal[i] * vertical[j];
		}
	}
	return clamp((sum + 32768) / 65536, 0, 255);
}

ivec2 areaRange(int pixel, int source, int target) {
	if (source <= target) return ivec2((2 * pixel + 1) * source / (2 * target));
	return ivec2(pixel * source / target, ((pixel + 1) * source - 1) / target);
}

int areaWeight(int point, int pixel, int source, int target, ivec2 range) {
	if (range.x == range.y) return 256;
	int start = pixel * source;
	int previous = max(0, point * target - start);
	int next = min(source, (point + 1) * target - start);
	return next * 256 / source - previous * 256 / source;
}

ivec4 areaPixel(ivec2 span, ivec2 draw, ivec2 p) {
	ivec2 x = areaRange(p.x, span.x, draw.x);
	ivec2 y = areaRange(p.y, span.y, draw.y);
	if (x.x == x.y && y.x == y.y) return pixelBytes(ivec2(x.x, y.x));
	ivec4 sum = ivec4(0);
	for (int j = y.x; j <= y.y; j++) {
		int w = areaWeight(j, p.y, span.y, draw.y, y);
		for (int i = x.x; i <= x.y; i++)
			sum += pixelBytes(ivec2(i, j)) * w * areaWeight(i, p.x, span.x, draw.x, x);
	}
	return (sum + 32768) / 65536;
}

ivec2 previewDrawSize(ivec2 span) {
	float scale = previewFit != 0 ? min(float(previewSize.x - 16) / span.x, float(previewSize.y - 16) / span.y) : 1.0;
	return max(ivec2(1), ivec2(vec2(span) * scale));
}
