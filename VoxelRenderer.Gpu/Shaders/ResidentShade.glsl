uniform ivec3 ambientColor, directionalColor, gridColor;

const int IRRADIANCE_SCALE = 255 * 256;
ivec3 scaledIrradiance(int direct) { return ambientColor * 255 + directionalColor * direct; }

int depthCoverage(ivec2 uv, int depth, int normal) {
	int radius = clamp(depthOutlineRadius256, 256, 2048);
	int limit = (radius + 255) / 256;
	int coverage = 0;
	ivec3 surface = ivec3(0);
	int normalX = (normal << 24) >> 24, normalY = (normal << 16) >> 24;
	if (abs(normalX) == 127 && normalY == 0) surface = inverseX;
	else if (normalX == 0 && abs(normalY) == 127) surface = inverseY;
	else if (normalX == 0 && normalY == 0) surface = inverseZ;
	if (surface.z < 0) surface = -surface;
	ivec2 projected = sampleOffset(uv);
	for (int y = -limit; y <= limit; y++) {
		for (int x = -limit; x <= limit; x++) {
			// Rotate the sampling grid onto the center pixel's checkerboard parity.
			int distance = int(sqrt(float((x * x + y * y) * 65536)));
			ivec2 neighbor = uv + ivec2(x + y, x - y);
			if (distance == 0 || distance >= radius + 256 || !inside(neighbor, canvasSize.xy)) continue;
			ivec4 other = frame[neighbor.x * canvasSize.y + neighbor.y];
			int strength = 256;
			if (other.x != 0 && other.y != EMPTY) {
				int delta = other.y - depth;
				if (surface.z != 0 && normal == other.z) {
					ivec2 offset = sampleOffset(neighbor) - projected;
					int slope = surface.x * offset.x + surface.y * offset.y;
					delta += (slope + sign(slope) * (surface.z / 2)) / surface.z;
				}
				int tolerance = abs(x) + abs(y) == 1 ? depthOutlineThreshold : depthOutlineThreshold * 2;
				strength = clamp((delta * 2 - tolerance) * 256 / (tolerance * 3), 0, 256);
			}
			int width = radius * strength / 256;
			coverage = max(coverage, strength * clamp(width + 256 - distance, 0, 256) / 256);
			if (coverage == 256) return coverage;
		}
	}
	return coverage;
}
void main() {
	ivec2 uv = ivec2(gl_GlobalInvocationID.xy);
	if (!inside(uv, canvasSize.xy))
		return;
	int i = uv.x * canvasSize.y + uv.y;
	ivec4 value = frame[i];
	uint result = uint(background);
	if (hasLightMap != 0) lightMap[i] = vec4(0);
	if (value.x != 0) {
		ivec3 normal = normalOf(value.z);
		ivec3 world = positionOf(uv, value);
		int s = normal.x * light.x + normal.y * light.y - normal.z * light.z;
		int direct;
		if (shadowMode == 2 && (mode == 0 || mode == 6)) {
			int coverage = s > 0 ? surfaceShadowOcclusion(world + sign(normal), normal, 0) : 9;
			direct = (max(0, s) / 9) * (9 - coverage) / 9;
		} else {
			int distance = shadowDistance(world + sign(normal));
			direct = distance < 0 ? 0 : max(0, s) / 9;
		}
		ivec3 baseColor = colorRgb(value.x);
		ivec3 irradiance = scaledIrradiance(direct);
		result = rgb(clamp(baseColor * irradiance / IRRADIANCE_SCALE, ivec3(0), ivec3(255)));
		if (mode == 6) result = rgb(clamp(irradiance * 255 / IRRADIANCE_SCALE, ivec3(0), ivec3(255)));
		if (hasLightMap != 0 && (mode == 0 || mode == 6)) {
			vec3 illumination = vec3(irradiance) / float(IRRADIANCE_SCALE) + pointIrradiance(world, normal);
			lightMap[i] = vec4(illumination, 1);
			ivec3 emission;
			if (mode == 6 || showLightMap != 0) result = rgb(ivec3(clamp(illumination * 255.0, vec3(0), vec3(255))));
			else if (pointEmitter(world, emission)) result = rgb(emission);
			else result = rgb(ivec3(clamp(vec3(baseColor) * illumination, vec3(0), vec3(255))));
		}
		if (mode == 1)
			result = rgb(ivec3(128) + normal);
		if (mode == 2)
			result = 0xff000000u | uint(value.y << 4);
		if (mode == 3)
			result = 0xff000000u | (uint(world.x & 7) << 20) | (uint(world.y & 7) << 12) | (uint(world.z & 7) << 4);
		if (mode == 4)
			result = 0xff000000u | (uint(value.w & 48) << 17) | (uint(value.w & 12) << 11) | (uint(value.w & 3) << 5);
		if (mode == 5) {
			int d = ((value.y & 7) << 5) | 31;
			int nx = (value.z << 24) >> 24;
			int ny = (value.z << 16) >> 24;
			result = 0xff000000u | uint(nx == 0 && ny == 0 ? d << 16 : (ny == 0 ? d << 8 : d));
		}
	} else if (sceneMode != 0) {
		ivec3 p;
		if (hasLightMap != 0 && (mode == 0 || mode == 6) && plane(uv, -sceneCenter.z, p)) {
			int coverage = shadowMode == 2 ? surfaceShadowOcclusion(p, ivec3(0, 0, 1), -1) : shadowDistance(p) < -1 ? 9 : 0;
			int direct = (max(0, -127 * light.z) / 9) * (9 - coverage) / 9;
			vec3 illumination = vec3(scaledIrradiance(direct)) / float(IRRADIANCE_SCALE) + pointIrradiance(p, ivec3(0, 0, 127));
			lightMap[i] = vec4(illumination, 1);
			result = rgb(ivec3(clamp(illumination * 255.0, vec3(0), vec3(255))));
		} else
		if (showGround != 0 && mode == 0 && plane(uv, -sceneCenter.z, p)) {
			int strength = max(directionalColor.x, max(directionalColor.y, directionalColor.z));
			int coverage = shadowMode == 2 ? surfaceShadowOcclusion(p, ivec3(0, 0, 1), -1) : shadowDistance(p) < -1 ? 9 : 0;
			int opacity = coverage * strength;
			ivec3 base = ivec3((result >> 16) & 255u, (result >> 8) & 255u, result & 255u);
			result = rgb((base * (9 * 255 - opacity) + ivec3(196, 204, 211) * opacity) / (9 * 255));
		}
		if (showGrid != 0 && plane(uv, gridZ - sceneCenter.z, p)) {
			p += sceneCenter;
			if (abs(p.x - sceneCenter.x) <= 3 * gridStep && abs(p.y - sceneCenter.y) <= 3 * gridStep &&
				((p.x % gridStep) == 0 || (p.y % gridStep) == 0))
				result = rgb(gridColor);
		}
	}
	if (mode == 2 && inside(uv, shadowSize.xy)) {
		int d = shadowFrame[uv.x * shadowSize.y + uv.y];
		result = d == EMPTY ? 0xffff00ffu : rgb(ivec3((d << 4) & 255));
	}
	if (depthOutlineThreshold > 0 && mode == 0 && showLightMap == 0 &&
		value.x != 0 && value.y != EMPTY) {
		ivec3 c = ivec3((result >> 16) & 255u, (result >> 8) & 255u, result & 255u);
		int factor = 256 - 160 * depthCoverage(uv, value.y, value.z) / 256;
		result = rgb((c * factor) >> 8);
	}
	if (selectedInstance >= 0 && value.x != 0 && mode == 0) {
		int n = winners[i] - 1;
		ivec3 c = ivec3((result >> 16) & 255u, (result >> 8) & 255u, result & 255u);
		result = rgb(n >= 0 && instances[n].world.w == selectedInstance ? (c * 3 + ivec3(64, 200, 255)) / 4 : (c + ivec3(765)) / 4);
	}
	if (sceneMode == 0 && inside(cursorPosition.xy, canvasSize.xy) && cursorPosition.x >= 5 && cursorPosition.y >= 5 &&
		cursorPosition.x < canvasSize.x - 5 && cursorPosition.y < canvasSize.y - 5 &&
		((uv.x == cursorPosition.x && abs(uv.y - cursorPosition.y) <= 5) ||
		 (uv.y == cursorPosition.y && abs(uv.x - cursorPosition.x) <= 5)))
		result = 0xfffc00fcu;
	imageStore(outputImage, uv, rgba(result));
}
