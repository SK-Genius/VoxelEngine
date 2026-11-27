void main() {
	ivec2 uv = ivec2(gl_GlobalInvocationID.xy);
	if (!inside(uv, spriteSize.xy)) return;
	ivec2 p = uv + ivec2(1);
	ivec4 value = frame[p.x * smoothSize.y + p.y];
	if (value.x != 0) {
		ivec3 normal = ivec3(0);
		bool uniformNormal = true;
		for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++) {
			ivec2 q = p + ivec2(x, y);
			ivec4 sampleValue = frame[q.x * smoothSize.y + q.y];
			if (sampleValue.x == 0) continue;
			int weight = (x == 0 ? 2 : 1) * (y == 0 ? 2 : 1);
			normal += normalOf(sampleValue.z) * weight;
			uniformNormal = uniformNormal && sampleValue.z == value.z;
		}
		if (!uniformNormal && any(notEqual(normal, ivec3(0)))) value.z = encodeNormal(normal);
	}
	ivec2 outputPoint = uv + smoothOutputOffset.xy;
	atlas[spriteAddress(atlasBase + outputPoint.x * smoothOutputSize.y + outputPoint.y)] = value;
}
