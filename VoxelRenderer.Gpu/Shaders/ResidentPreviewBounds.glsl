void main() {
	if (phase == 0) {
		if (any(notEqual(gl_GlobalInvocationID, uvec3(0))))
			return;
		scratchMetadata[0] = canvasSize.x;
		scratchMetadata[1] = canvasSize.y;
		scratchMetadata[2] = scratchMetadata[3] = -1;
		return;
	}
	ivec2 p = ivec2(gl_GlobalInvocationID.xy);
	if (!inside(p, canvasSize.xy) || frame[p.x * canvasSize.y + p.y].x == 0)
		return;
	atomicMin(scratchMetadata[0], p.x);
	atomicMin(scratchMetadata[1], p.y);
	atomicMax(scratchMetadata[2], p.x);
	atomicMax(scratchMetadata[3], p.y);
}
