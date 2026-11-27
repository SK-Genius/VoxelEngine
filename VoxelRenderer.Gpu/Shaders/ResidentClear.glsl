void main() {
	ivec2 uv = ivec2(gl_GlobalInvocationID.xy);
	if (inside(uv, canvasSize.xy)) {
		int i = uv.x * canvasSize.y + uv.y;
		frame[i] = ivec4(selectedInstance >= 0 ? EMPTY : 0, EMPTY, 0, 0);
		winners[i] = 0;
	}
	if (inside(uv, shadowSize.xy))
		shadowFrame[uv.x * shadowSize.y + uv.y] = EMPTY;
}
