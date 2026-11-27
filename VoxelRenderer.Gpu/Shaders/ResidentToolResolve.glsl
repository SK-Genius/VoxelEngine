void main() {
	ivec2 uv = ivec2(gl_GlobalInvocationID.xy);
	if (!inside(uv, canvasSize.xy))
		return;
	int i = uv.x * canvasSize.y + uv.y;
	int index = toolFrame[i].w - 1;
	if (index >= 0) {
		ivec3 p;
		if (tool[0] == 1) {
			p = ivec3(tool[12], tool[13], tool[14]);
			p[index / 45] += index % 45 - 22;
		} else
			p = ivec3(index % blockSize.x, (index / blockSize.x) % blockSize.y, index / (blockSize.x * blockSize.y)) -
				(blockSize >> 1) - sceneCenter;
		ivec2 patUV = uv - project(p).xy - ((canvasSize.xy - patternSize.xy) >> 1);
		ivec4 pattern = patterns[patUV.x * patternSize.y + patUV.y];
		int encoded = (pattern.z & 255) | ((pattern.w & 255) << 8);
		ivec3 normal = normalOf(encoded);
		int s = normal.x * light.x + normal.y * light.y - normal.z * light.z;
		int h = shadowDistance(p + sign(normal)) < 0 || s <= 0 ? 50 : 50 + s / 9;
		uint color = rgb(clamp((ivec3(252) * h) >> 8, ivec3(0), ivec3(255)));
		if (mode == 6) color = rgb(ivec3(clamp(float(h) / 256.0 * 255.0, 0.0, 255.0)));
		if (mode == 1)
			color = rgb(ivec3(128) + normal);
		if (mode == 2)
			color = 0xff000000u | uint(toolFrame[i].y << 4);
		if (mode == 3)
			color = 0xff000000u | (uint(p.x & 7) << 20) | (uint(p.y & 7) << 12) | (uint(p.z & 7) << 4);
		if (mode == 4)
			color = 0xff000000u | (uint(bits(p) & 48) << 17) | (uint(bits(p) & 12) << 11) | (uint(bits(p) & 3) << 5);
		if (mode == 5) {
			int d = ((toolFrame[i].y & 7) << 5) | 31;
			color = 0xff000000u | uint(normal.x == 0 && normal.y == 0 ? d << 16 : (normal.y == 0 ? d << 8 : d));
		}
		imageStore(outputImage, uv, rgba(color));
	}
	if (cursorPosition.x >= 5 && cursorPosition.y >= 5 && cursorPosition.x < canvasSize.x - 5 &&
		cursorPosition.y < canvasSize.y - 5 &&
		((uv.x == cursorPosition.x && abs(uv.y - cursorPosition.y) <= 5) ||
		 (uv.y == cursorPosition.y && abs(uv.x - cursorPosition.x) <= 5)))
		imageStore(outputImage, uv, rgba(0xfffc00fcu));
}
