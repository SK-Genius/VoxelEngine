void main() {
	int edge = int(gl_GlobalInvocationID.x);
	int step = int(gl_GlobalInvocationID.y);
	if (edge >= 12)
		return;
	int axis = edge / 4;
	int corner = edge % 4;
	ivec3 p = selectedMin;
	int a = (axis + 1) % 3, b = (axis + 2) % 3;
	if ((corner & 1) != 0)
		p[a] = selectedMax[a];
	if ((corner & 2) != 0)
		p[b] = selectedMax[b];
	ivec3 q = p;
	q[axis] = selectedMax[axis];
	ivec2 from = divide((projectionCenter() + project(p).xy) * pixelSamples + ivec2(pixelStep / 2), pixelStep);
	ivec2 to = divide((projectionCenter() + project(q).xy) * pixelSamples + ivec2(pixelStep / 2), pixelStep);
	ivec2 d = to - from;
	int count = max(abs(d.x), abs(d.y));
	if (step > count)
		return;
	ivec2 uv = from + divide(d * step, max(1, count));
	if (inside(uv, canvasSize.xy))
		imageStore(outputImage, uv, rgba(0xffe5b83cu));
}
