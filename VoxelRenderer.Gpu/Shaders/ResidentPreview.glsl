void main() {
	ivec2 p = ivec2(gl_GlobalInvocationID.xy);
	if (!inside(p, previewSize.xy))
		return;
	ivec2 lo = ivec2(scratchMetadata[0], scratchMetadata[1]), hi = ivec2(scratchMetadata[2], scratchMetadata[3]);
	vec4 color = rgba(uint(background));
	if (all(greaterThanEqual(hi, lo))) {
		ivec2 span = hi - lo + ivec2(1);
		float scale = previewFit != 0 ? min(float(previewSize.x - 16) / span.x, float(previewSize.y - 16) / span.y) : 1.0;
		ivec2 draw = max(ivec2(1), ivec2(vec2(span) * scale));
		ivec2 off = (previewSize.xy - draw) / 2;
		ivec2 q = p - off;
		if (inside(q, draw)) {
			ivec2 src = ivec2(lo.x + q.x * span.x / draw.x, hi.y - q.y * span.y / draw.y);
			color = imageLoad(sourceImage, src);
		}
	}
	imageStore(outputImage, p, color);
}
