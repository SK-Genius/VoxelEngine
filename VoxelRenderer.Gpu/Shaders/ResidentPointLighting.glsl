layout(std430, binding = 13) readonly buffer PointLights { ivec4 pointLights[]; };
layout(std430, binding = 14) readonly buffer LightVoxels { int lightVoxels[]; };
layout(std430, binding = 15) buffer LightMap { vec4 lightMap[]; };
uniform int pointLightCount, lightVoxelMask, showLightMap, hasLightMap;

bool occupiedLightVoxel(ivec3 p) {
	ivec3 key = p >> 3;
	uint hash = uint(key.x) * 73856093u ^ uint(key.y) * 19349663u ^ uint(key.z) * 83492791u;
	int slot = int(hash & uint(lightVoxelMask));
	for (int probe = 0; probe <= lightVoxelMask; probe++) {
		int at = slot * 4;
		int offset = lightVoxels[at + 3];
		if (offset == 0) return false;
		if (all(equal(ivec3(lightVoxels[at], lightVoxels[at + 1], lightVoxels[at + 2]), key))) {
			int bit = ((p.x & 7) * 8 + (p.y & 7)) * 8 + (p.z & 7);
			return (uint(lightVoxels[offset + (bit >> 5)]) & (1u << uint(bit & 31))) != 0u;
		}
		slot = (slot + 1) & lightVoxelMask;
	}
	return false;
}
bool voxelLightBlocked(vec3 start, vec3 end, ivec3 receiver) {
	vec3 d = end - start;
	ivec3 p = ivec3(floor(start + 0.5)), target = ivec3(floor(end + 0.5));
	ivec3 step = ivec3(sign(d));
	vec3 t, dt;
	for (int axis = 0; axis < 3; axis++) {
		t[axis] = step[axis] == 0 ? 1e30 : (float(p[axis]) + float(step[axis]) * 0.5 - start[axis]) / d[axis];
		dt[axis] = step[axis] == 0 ? 1e30 : abs(1.0 / d[axis]);
	}
	while (any(notEqual(p, target))) {
		if (any(notEqual(p, receiver)) && occupiedLightVoxel(p + sceneCenter)) return true;
		float next = min(t.x, min(t.y, t.z));
		if (next >= 1.0) break;
		for (int axis = 0; axis < 3; axis++) {
			if (t[axis] <= next + 1e-6) { p[axis] += step[axis]; t[axis] += dt[axis]; }
		}
	}
	return false;
}
vec2 lightProject(vec3 p) {
	return (vec2(dot(p, vec3(matrixX)), dot(p, vec3(matrixY))) + vec2(projectionCenter())) * (float(pixelSamples) / float(pixelStep));
}
bool screenLightBlocked(vec3 start, vec3 end, ivec3 receiver) {
	vec2 from = lightProject(start), d = lightProject(end) - from;
	float endT = 1.0;
	for (int axis = 0; axis < 2; axis++) {
		if (d[axis] > 0.0) endT = min(endT, (float(canvasSize[axis] - 1) - from[axis]) / d[axis]);
		else if (d[axis] < 0.0) endT = min(endT, -from[axis] / d[axis]);
	}
	if (endT <= 0.0) return false;
	int steps = max(1, int(ceil(max(abs(d.x), abs(d.y)) * max(0.0, endT))));
	for (int i = 1; i <= steps; i++) {
		float t = endT * float(i) / float(steps);
		if (t >= 1.0) break;
		ivec2 uv = ivec2(floor(from + d * t + 0.5));
		if (!inside(uv, canvasSize.xy)) continue;
		ivec4 value = frame[uv.x * canvasSize.y + uv.y];
		if (value.x == 0 || (value.x & 128) != 0) continue;
		ivec3 p = positionOf(uv, value);
		if (all(equal(p, receiver)) || all(equal(p, ivec3(floor(end + 0.5))))) continue;
		vec3 delta = abs(vec3(p) - mix(start, end, t));
		if (max(delta.x, max(delta.y, delta.z)) <= 0.75) return true;
	}
	return false;
}
vec3 pointIrradiance(ivec3 position, ivec3 normal) {
	vec3 result = vec3(0), n = normalize(vec3(normal));
	for (int i = 0; i < pointLightCount; i++) {
		ivec4 source = pointLights[i * 3], color = pointLights[i * 3 + 1], settings = pointLights[i * 3 + 2];
		float brightness = intBitsToFloat(color.w), radius = intBitsToFloat(settings.x);
		vec3 d = vec3(source.xyz - sceneCenter - position);
		float distance2 = dot(d, d);
		if (brightness <= 0.0 || radius <= 0.0 || distance2 >= radius * radius || distance2 < 1e-6) continue;
		float distance = sqrt(distance2), facing = dot(n, d) / distance;
		if (facing <= 0.0) continue;
		vec3 start = vec3(position) + sign(vec3(normal)) * 0.501;
		vec3 end = vec3(source.xyz - sceneCenter);
		if (settings.y == 2 && voxelLightBlocked(start, end, position)) continue;
		if (settings.y == 1 && screenLightBlocked(start, end, position)) continue;
		float falloff = 1.0 - distance / radius;
		result += vec3(color.xyz) / 255.0 * (brightness * facing * falloff * falloff);
	}
	return result;
}
bool pointEmitter(ivec3 p, out ivec3 color) {
	for (int i = 0; i < pointLightCount; i++) {
		if (all(equal(pointLights[i * 3].xyz - sceneCenter, p))) { color = pointLights[i * 3 + 1].xyz; return true; }
	}
	return false;
}
