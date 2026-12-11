uniform ivec3 ambientColor, directionalColor;

void main() {
	ivec2 p = ivec2(gl_GlobalInvocationID.xy);
	if (!inside(p, previewSize.xy))
		return;
	vec4 color = rgba(uint(background));
	float scale = min(float(previewSize.x - 16) / canvasSize.x, float(previewSize.y - 16) / canvasSize.y);
	ivec2 draw = max(ivec2(1), ivec2(vec2(canvasSize.xy) * scale));
	ivec2 q = p - (previewSize.xy - draw) / 2;
	if (inside(q, draw)) {
		ivec2 samplePoint = ivec2(floor(vec2(q) * vec2(canvasSize.xy) / vec2(draw)));
		samplePoint.y = canvasSize.y - 1 - samplePoint.y;
		int depth = 2147483647;
		bool transparentWinner = false;
		for (int n = 0; n < instanceCount; n++) {
			Instance a = instances[n];
			ivec3 screen = project(a.world.xyz);
			ivec2 uv = spriteSample(a, samplePoint);
			if (!inside(uv, a.sprite.yz))
				continue;
			for (int layer = 0; layer < 2; layer++) {
				if ((a.material.z & (1 << layer)) == 0 || (layer == 1 && ((p.x + p.y) & 1) != 0)) continue;
				ivec4 value = atlas[spriteAddress((layer == 0 ? a.sprite.x : a.material.y) + uv.x * a.sprite.z + uv.y)];
				int d = value.y + screen.z;
				if (value.x == 0 || d > depth || (d == depth && transparentWinner && layer == 0)) continue;
				depth = d; transparentWinner = layer == 1;
				ivec3 normal = normalOf(value.z);
				int direct = max(0, normal.x * light.x + normal.y * light.y - normal.z * light.z) / 9;
				ivec3 irradiance = ambientColor * 255 + directionalColor * direct;
				color = rgba(rgb(clamp(colorRgb(materialColor(value.x, a.material.x)) * irradiance / (255 * 256), ivec3(0), ivec3(255))));
			}
		}
	}
	imageStore(outputImage, p, color);
}
