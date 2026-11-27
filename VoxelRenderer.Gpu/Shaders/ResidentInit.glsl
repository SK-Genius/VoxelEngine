void main() {
	ivec2 uv = ivec2(gl_GlobalInvocationID.xy);
	if (inside(uv, spriteSize.xy))
		atlas[spriteAddress(atlasBase + uv.x * spriteSize.y + uv.y)] = ivec4(0, EMPTY, 0, 0);
	if (inside(uv, shadowSize.xy))
		shadowAtlas[shadowAddress(shadowBase + uv.x * shadowSize.y + uv.y)] = EMPTY;
}
