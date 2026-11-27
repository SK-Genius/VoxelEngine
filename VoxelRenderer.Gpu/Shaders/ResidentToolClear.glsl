void main() {
	ivec2 uv = ivec2(gl_GlobalInvocationID.xy);
	if (inside(uv, canvasSize.xy))
		toolFrame[uv.x * canvasSize.y + uv.y] = ivec4(0, EMPTY, 0, 0);
}
