void main() {
	ivec2 uv = ivec2(gl_GlobalInvocationID.xy);
	if (!inside(uv, spriteSize.xy)) return;
	int address = spriteAddress(atlasBase + uv.x * spriteSize.y + uv.y);
	ivec4 value = atlas[address];
	if (value.x == 0) return;
	ivec3 p = ivec3(uv * pixelStep + spriteClip.xy - spriteFullSize.xy / 2, value.y - objectDepthOffset);
	p = divide(ivec3(objectInverseX.x*p.x + objectInverseX.y*p.y + objectInverseX.z*p.z, objectInverseY.x*p.x + objectInverseY.y*p.y + objectInverseY.z*p.z, objectInverseZ.x*p.x + objectInverseZ.y*p.y + objectInverseZ.z*p.z), objectDeterminant);
	p = ivec3(correctAxis(p.x, (value.w >> 4) & 3), correctAxis(p.y, (value.w >> 2) & 3), correctAxis(p.z, value.w & 3));
	value.w = bits(objectWorld(p));
	// Offset only: do not multiply or normalize the stored depth.
	value.y = clamp(value.y + depthOffset - objectDepthOffset, -32768, EMPTY - 1);
	int x = (value.z << 24) >> 24, y = (value.z << 16) >> 24;
	float z = float(int(sqrt(float(abs(127 * 127 - x * x - y * y)))));
	vec3 n = vec3(x, -y, objectInverseZ.z != 0 && sign(objectInverseZ.z) != sign(objectDeterminant) ? z : -z);
	n = vec3(objectWorld(ivec3(n)));
	n = normalize(n) * 127.0;
	ivec2 encoded = ivec2(roundEven(vec2(n.x, -n.y)));
	value.z = (encoded.x & 255) | ((encoded.y & 255) << 8);
	atlas[address] = value;
}
