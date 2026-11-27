void main() {
	if (any(notEqual(gl_GlobalInvocationID, uvec3(0))))
		return;
	tool[0] = 0;
	tool[1] = toolKeys;
	ivec2 uv = cursorPosition.xy;
	if (!inside(uv, canvasSize.xy))
		return;
	ivec4 value = frame[uv.x * canvasSize.y + uv.y];
	if ((toolKeys & 24) == 0) {
		if (value.x == 0)
			return;
		ivec3 p = positionOf(uv, value);
		tool[0] = 1;
		tool[2] = value.z == 0 ? 2 : (((value.z >> 8) & 255) == 0 ? 0 : 1);
		tool[12] = p.x;
		tool[13] = p.y;
		tool[14] = p.z;
		return;
	}
	int fixedAxis = toolAxis == 1 ? 0 : toolAxis == 2 ? 1 : toolAxis == 4 ? 2 : -1;
	if (fixedAxis < 0)
		return;
	int a = (fixedAxis + 1) % 3, b = (fixedAxis + 2) % 3;
	ivec3 start = toolStart, end = toolEnd;
	if ((toolKeys & 1) != 0) {
		ivec3 d = end - start;
		end = start + sign(d) * min(abs(d[a]), abs(d[b]));
	}
	if ((toolKeys & 2) != 0)
		start -= end - start;
	ivec3 lo = min(start, end), hi = max(start, end);
	tool[0] = 2;
	tool[4] = lo.x;
	tool[5] = lo.y;
	tool[6] = lo.z;
	tool[8] = hi.x;
	tool[9] = hi.y;
	tool[10] = hi.z;
}
