void main() {
	ivec2 p = ivec2(gl_GlobalInvocationID.xy);
	if (!inside(p, canvasSize.xy))
		return;
	int i = p.x * canvasSize.y + p.y;
	bool transparent = frame[i].z > 0;
	int n = (transparent ? frame[i].z : winners[i]) - 1;
	if (n < 0) { frame[i] = ivec4(0, EMPTY, 0, 0); return; }
	if (selectedInstance >= 0 && instances[n].world.w == selectedInstance) frame[i].y = frame[i].x;
	Instance a = instances[n];
	ivec2 uv = spriteSample(a, p);
	ivec4 value = atlas[spriteAddress((transparent ? a.material.y : a.sprite.x) + uv.x * a.sprite.z + uv.y)];
	ivec3 b = ivec3((value.w >> 4) & 3, (value.w >> 2) & 3, value.w & 3);
	winners[i] = n + 1;
	frame[i] = ivec4(materialColor(value.x, a.material.x), frame[i].y, value.z, bits(b + a.world.xyz));
}
