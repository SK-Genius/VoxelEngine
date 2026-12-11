uniform ivec3 shadowVoxelMin, shadowVoxelSize;
void main() {
	ivec3 q;
	if (!voxelWorkPosition(shadowVoxelMin, shadowVoxelSize, q))
		return;
	int c = voxel(q);
	if (c == 0 || (c & 128) != 0)
		return;
	ivec3 p = rotated(q);
	if (objectView != 0) p = objectWorld(p);
	ivec3 uv = shadowUV(p + baseWorld) - shadowUV(baseWorld);
	uv.xy += shadowSize.xy >> 1;
	if (inside(uv.xy, shadowSize.xy))
		atomicMin(shadowAtlas[shadowAddress(shadowBase + uv.x * shadowSize.y + uv.y)], uv.z);
}
