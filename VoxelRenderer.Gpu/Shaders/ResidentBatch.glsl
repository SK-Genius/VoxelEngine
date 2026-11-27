// This program shares the scratch slot with preview-only bounds kernels.
uniform int batchTableOffset, batchCount, batchGroupCount;
void main() {
	int work = int(gl_WorkGroupID.y) * 65535 + int(gl_WorkGroupID.x);
	if (work >= batchGroupCount) return;
	// One dispatch covers every size bucket. Search a tiny CPU command table
	// per workgroup; its original instance index retains exact tie ordering.
	int lo = 0, hi = batchCount - 1;
	while (lo < hi) {
		int mid = (lo + hi) / 2;
		if (scratchMetadata[batchTableOffset + mid * 4] <= work) lo = mid + 1;
		else hi = mid;
	}
	int at = batchTableOffset + lo * 4;
	int first = lo == 0 ? 0 : scratchMetadata[at - 4];
	int width = scratchMetadata[at + 2], height = scratchMetadata[at + 3];
	int tile = work - first;
	int n = scratchMetadata[scratchMetadata[at + 1] + tile / (width * height)];
	tile %= width * height;
	Instance a = instances[n];
	ivec2 uv = ivec2(tile % width, tile / width) * 8 + ivec2(gl_LocalInvocationID.xy);
	if (phase == 2) {
		if (!inside(uv, a.shade.yz))
			return;
		int d = shadowAtlas[shadowAddress(a.shade.x + uv.x * a.shade.z + uv.y)];
		if (d == EMPTY)
			return;
		ivec3 off = shadowUV(a.world.xyz + shadowOrigin);
		ivec2 dest = uv + off.xy + (shadowSize.xy >> 1) + shadowOffset.xy - (a.shade.yz >> 1);
		if (inside(dest, shadowSize.xy))
			atomicMin(shadowFrame[dest.x * shadowSize.y + dest.y], d + off.z);
		return;
	}
	bool transparent = phase >= 3;
	if ((a.material.z & (transparent ? 2 : 1)) == 0) return;
	ivec3 screen = project(a.world.xyz);
	ivec2 dest = uv + max(ivec2(0), divide(spriteOrigin(a) * pixelSamples + ivec2(pixelStep - 1), pixelStep));
	uv = spriteSample(a, dest);
	if (!inside(uv, a.sprite.yz) || !inside(dest, canvasSize.xy)) return;
	if (transparent && ((dest.x + dest.y) & 1) != 0) return;
	ivec4 value = atlas[spriteAddress((transparent ? a.material.y : a.sprite.x) + uv.x * a.sprite.z + uv.y)];
	if (value.x == 0)
		return;
	int i = dest.x * canvasSize.y + dest.y;
	int d = value.y + screen.z;
	bool selected = selectedInstance >= 0 && a.world.w == selectedInstance;
	if (selectedInstance >= 0) {
		if (phase == 0 || phase == 3) {
			if (selected) atomicMin(frame[i].x, d);
			else atomicMin(frame[i].y, d);
		} else if (selected ? d == frame[i].x : frame[i].x == EMPTY && d == frame[i].y) {
			if (transparent) atomicMax(frame[i].z, n + 1);
			else atomicMax(winners[i], n + 1);
		}
		return;
	}
	if (phase == 0 || phase == 3)
		atomicMin(frame[i].y, d);
	else if (d == frame[i].y) {
		if (transparent) atomicMax(frame[i].z, n + 1);
		else atomicMax(winners[i], n + 1);
	}
}
