layout(rgba8, binding = 2) uniform readonly image2D previewImage;
uniform int background;

void main() {
	ivec2 p = ivec2(gl_GlobalInvocationID.xy);
	if (!inside(p, previewSize.xy))
		return;
	ivec2 lo = ivec2(scratchMetadata[0], scratchMetadata[1]), hi = ivec2(scratchMetadata[2], scratchMetadata[3]);
	vec4 color = vec4((ivec4(background) >> ivec4(16, 8, 0, 24)) & 255) / 255.0;
	if (all(greaterThanEqual(hi, lo))) {
		ivec2 span = hi - lo + ivec2(1);
		ivec2 draw = previewDrawSize(span);
		ivec2 off = (previewSize.xy - draw) / 2;
		ivec2 q = p - off;
		if (inside(q, draw)) {
			if (usePixelFilter(span, draw)) {
				q.y = draw.y - 1 - q.y;
				color = vec4(pixelFilter == 1 ? areaPixel(span * 3, draw, q)
					: interpolatePixel(lo, span, draw, q, pixelFilter == 3)) / 255.0;
			}
			else {
				ivec2 src = ivec2(lo.x + q.x * span.x / draw.x, hi.y - q.y * span.y / draw.y);
				color = imageLoad(previewImage, src);
			}
		}
	}
	imageStore(outputImage, p, color);
}
