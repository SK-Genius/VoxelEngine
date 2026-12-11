#version 430 core
layout(local_size_x = 8, local_size_y = 8) in;
layout(std430, binding = 0) readonly buffer Voxels { uint voxels[]; };
layout(std430, binding = 1) readonly buffer Patterns { ivec4 patterns[]; };
layout(std430, binding = 2) buffer Atlas { ivec4 atlas[]; };
layout(std430, binding = 3) buffer Frame { ivec4 frame[]; };
layout(std430, binding = 4) buffer ShadowFrame { int shadowFrame[]; };
layout(std430, binding = 5) buffer Winners { int winners[]; };
struct Instance {
	ivec4 world;
	ivec4 sprite;
	ivec4 shade;
	ivec4 material;
};
layout(std430, binding = 6) readonly buffer Instances { Instance instances[]; };
layout(std430, binding = 7) buffer ShadowAtlas { int shadowAtlas[]; };
layout(std430, binding = 8) buffer Pick { int pick[]; };
layout(std430, binding = 9) readonly buffer AtlasPages { int atlasPages[]; };
layout(std430, binding = 10) buffer ToolInfo { int tool[]; };
layout(std430, binding = 11) buffer ToolFrame { ivec4 toolFrame[]; };
layout(std430, binding = 12) buffer ScratchMetadata { int scratchMetadata[]; };
layout(rgba8, binding = 0) uniform writeonly image2D outputImage;
layout(rgba8, binding = 1) uniform readonly image2D sourceImage;
uniform ivec3 blockSize, spriteSize, patternSize, canvasSize, shadowSize, shadowOffset;
uniform ivec3 spriteFullSize, spriteClip;
uniform ivec3 matrixX, matrixY, matrixZ, inverseX, inverseY, inverseZ, light;
uniform ivec3 baseWorld, sceneCenter, shadowOrigin, selectedMin, selectedMax, cursorPosition, cropCenter;
uniform int atlasBase, shadowBase, rotation, phase, instanceCount, determinant, depthOffset, mode, sceneMode, gridZ,
	showGrid, showGround, showSelection, background, shadowMode;
uniform int materialPass, pixelStep, gridStep, atlasPaged, depthOutlineThreshold, depthOutlineRadius256;
uniform int pixelSamples;
uniform int selectedInstance;
int spriteAddress(int i) { return atlasPaged != 0 ? atlasPages[i >> 6] * 64 + (i & 63) : i; }
int shadowAddress(int i) { return atlasPages[1048576 + (i >> 6)] * 64 + (i & 63); }
int materialColor(int c, int colors) {
	if ((c & 0x1000000) != 0) return c;
	int index = c & 127;
	if (index == 126) index = colors & 255;
	if (index == 127) index = (colors >> 8) & 255;
	return (c & 128) | index;
}
ivec3 colorRgb(int c) {
	if ((c & 0x1000000) != 0) return ivec3((c >> 16) & 255, (c >> 8) & 255, c & 255);
	int index = (c & 127) - 1;
	return ivec3((index / 25) % 5, (index / 5) % 5, index % 5) * 63;
}
uniform ivec3 pickPosition;
uniform ivec3 toolStart, toolEnd;
uniform int toolKeys, toolAxis, toolWidth;
uniform ivec3 previewSize;
uniform int previewFit;
const int EMPTY = 32767;
bool inside(ivec2 p, ivec2 s) { return all(greaterThanEqual(p, ivec2(0))) && all(lessThan(p, s)); }
int divide(int a, int b) {
	int q = a / b;
	int r = a - q * b;
	return r != 0 && ((r < 0) != (b < 0)) ? q - 1 : q;
}
ivec2 divide(ivec2 a, int b) { return ivec2(divide(a.x, b), divide(a.y, b)); }
ivec3 divide(ivec3 a, int b) { return ivec3(divide(a.x, b), divide(a.y, b), divide(a.z, b)); }
ivec2 spriteOrigin(Instance a) { return ivec2(a.sprite.w, a.shade.w); }
ivec2 sampleOffset(ivec2 uv) { return pixelSamples == 2 ? (uv * pixelStep) >> 1 : uv * pixelStep; }
ivec2 projectionCenter() { return sampleOffset(canvasSize.xy) >> 1; }
ivec2 spriteSample(Instance a, ivec2 target) { return sampleOffset(target) - spriteOrigin(a); }
uniform int voxelSparse;
ivec3 voxelBrickGrid() { return (blockSize + 63) >> 6; }
int voxelBrickIndex(ivec3 p) {
	ivec3 grid = voxelBrickGrid(), b = p >> 6;
	return (b.x * grid.y + b.y) * grid.z + b.z;
}
int voxelIndex(ivec3 p, int base, bool sparse) {
	ivec3 size = blockSize;
	if (sparse) {
		size = min(ivec3(64), blockSize - (p & ~63));
		p &= 63;
	}
	return base + (p.x * size.y + p.y) * size.z + p.z;
}
int voxelByte(uint packedValue, int i) { return int((packedValue >> ((i & 3) * 8)) & 255u); }
int voxel(ivec3 p) {
	bool sparse = voxelSparse != 0;
	int base = sparse ? int(voxels[voxelBrickIndex(p)]) : 0;
	if (sparse && base == 0) return 0;
	int i = voxelIndex(p, base, sparse);
	return voxelByte(voxels[i >> 2], i);
}
bool voxelWorkPosition(ivec3 origin, ivec3 size, out ivec3 p) {
	ivec3 thread = ivec3(gl_GlobalInvocationID);
	if (voxelSparse != 0) {
		ivec3 grid = voxelBrickGrid();
		int b = int(voxels[grid.x * grid.y * grid.z + thread.z]);
		ivec3 brick = ivec3(b / (grid.y * grid.z), (b / grid.z) % grid.y, b % grid.z);
		p = (brick << 6) + ivec3(thread.x, thread.y & 63, thread.y >> 6);
		return all(lessThan(p, blockSize));
	}
	ivec3 local = ivec3(thread.x, thread.y % size.y, thread.y / size.y);
	p = origin + local;
	return all(lessThan(local, size));
}
ivec3 tiltForward(ivec3 p) {
	int face = rotation >> 4;
	if (face == 1) return ivec3(p.x, blockSize.z - 1 - p.z, p.y);
	if (face == 2) return ivec3(p.x, blockSize.y - 1 - p.y, blockSize.z - 1 - p.z);
	if (face == 3) return ivec3(p.x, p.z, blockSize.y - 1 - p.y);
	if (face == 4) return ivec3(p.z, p.y, blockSize.x - 1 - p.x);
	if (face == 5) return ivec3(blockSize.z - 1 - p.z, p.y, p.x);
	return p;
}
ivec3 unrotated(ivec3 p) {
	for (int t = 0; t < (rotation & 3); t++) p.xy = ivec2(p.y, blockSize.x - 1 - p.x);
	int face = rotation >> 4;
	if (face == 1) p = ivec3(p.x, p.z, blockSize.y - 1 - p.y);
	else if (face == 2) p = ivec3(p.x, blockSize.y - 1 - p.y, blockSize.z - 1 - p.z);
	else if (face == 3) p = ivec3(p.x, blockSize.z - 1 - p.z, p.y);
	else if (face == 4) p = ivec3(blockSize.z - 1 - p.z, p.y, p.x);
	else if (face == 5) p = ivec3(p.z, p.y, blockSize.x - 1 - p.x);
	if ((rotation & 4) != 0) p.x = blockSize.x - 1 - p.x;
	if ((rotation & 8) != 0) p.y = blockSize.y - 1 - p.y;
	return p;
}
ivec3 rotated(ivec3 p) {
	if ((rotation & 4) != 0) p.x = blockSize.x - 1 - p.x;
	if ((rotation & 8) != 0) p.y = blockSize.y - 1 - p.y;
	p = tiltForward(p);
	for (int t = 0; t < (rotation & 3); t++) p.xy = ivec2(blockSize.y - 1 - p.y, p.x);
	return p - cropCenter;
}
ivec3 project(ivec3 p) {
	return ivec3(matrixX.x * p.x + matrixX.y * p.y + matrixX.z * p.z,
				 matrixY.x * p.x + matrixY.y * p.y + matrixY.z * p.z,
				 matrixZ.x * p.x + matrixZ.y * p.y + matrixZ.z * p.z);
}
int bits(ivec3 p) { return ((p.x & 3) << 4) | ((p.y & 3) << 2) | (p.z & 3); }
int correctAxis(int p, int b) { return (p & 3) == b ? p : (((p + 1) & 3) == b ? p + 1 : (((p - 1) & 3) == b ? p - 1 : p + 2)); }
ivec3 positionOf(ivec2 uv, ivec4 value) {
	ivec3 p = ivec3(sampleOffset(uv) - projectionCenter(), value.y - depthOffset);
	p = divide(ivec3(inverseX.x * p.x + inverseX.y * p.y + inverseX.z * p.z,
					 inverseY.x * p.x + inverseY.y * p.y + inverseY.z * p.z,
					 inverseZ.x * p.x + inverseZ.y * p.y + inverseZ.z * p.z),
			   determinant);
	return ivec3(correctAxis(p.x, (value.w >> 4) & 3), correctAxis(p.y, (value.w >> 2) & 3),
				 correctAxis(p.z, value.w & 3));
}
ivec3 normalOf(int n) {
	int x = (n << 24) >> 24;
	int y = (n << 16) >> 24;
	int z = int(sqrt(float(abs(127 * 127 - x * x - y * y))));
	return ivec3(x, -y, inverseZ.z != 0 && sign(inverseZ.z) != sign(determinant) ? z : -z);
}
ivec3 shadowUV(ivec3 p) {
	ivec3 a = abs(light);
	if (a.z >= a.x && a.z >= a.y) {
		int s = sign(light.z);
		return ivec3((p.xy + divide(light.xy * p.z, light.z)) * ivec2(-1, s), s * p.z);
	}
	if (a.y >= a.x) {
		int s = sign(light.y);
		return ivec3((ivec2(-p.x, p.z) + divide(light.xz * p.y, light.y)) * ivec2(-1, s), -s * p.y);
	}
	int s = sign(light.x);
	return ivec3((ivec2(p.z, -p.y) + divide(light.zy * p.x, light.x)) * ivec2(-s, 1), -s * p.x);
}
int shadowDistance(ivec3 p) {
	if (shadowMode != 0 && any(notEqual(light, ivec3(0))) && all(greaterThan(shadowSize.xy, ivec2(0)))) {
		ivec3 uv = shadowUV(p + shadowOrigin);
		uv.xy += (shadowSize.xy >> 1) + shadowOffset.xy;
		if (inside(uv.xy, shadowSize.xy)) {
			int d = shadowFrame[uv.x * shadowSize.y + uv.y];
			if (d != EMPTY)
				return d - uv.z;
		}
	}
	return EMPTY;
}
int surfaceShadowFloor(float p) {
	float nearest = floor(p + 0.5);
	return int(abs(p - nearest) < 1e-5 ? nearest : floor(p));
}
int surfaceShadowSample(ivec3 p, vec3 delta, int threshold) {
	ivec3 a = abs(light);
	ivec3 base = shadowUV(p);
	ivec2 numerator, whole, flip;
	vec2 local;
	float depthOffset;
	int divisor;
	if (a.z >= a.x && a.z >= a.y) {
		int s = sign(light.z);
		divisor = light.z;
		numerator = light.xy * p.z;
		local = delta.xy + vec2(light.xy) * delta.z / float(divisor);
		flip = ivec2(-1, s);
		depthOffset = float(s) * delta.z;
	} else if (a.y >= a.x) {
		int s = sign(light.y);
		divisor = light.y;
		numerator = light.xz * p.y;
		local = vec2(-delta.x, delta.z) + vec2(light.xz) * delta.y / float(divisor);
		flip = ivec2(-1, s);
		depthOffset = -float(s) * delta.y;
	} else {
		int s = sign(light.x);
		divisor = light.x;
		numerator = light.zy * p.x;
		local = vec2(delta.z, -delta.y) + vec2(light.zy) * delta.x / float(divisor);
		flip = ivec2(-s, 1);
		depthOffset = -float(s) * delta.x;
	}
	// Project the integer origin exactly; only the small tangent displacement
	// and the remaining light phase use floats, preserving large-world precision.
	whole = divide(numerator, divisor);
	local += vec2(numerator - whole * divisor) / float(divisor);
	ivec2 uv = base.xy + ivec2(surfaceShadowFloor(local.x), surfaceShadowFloor(local.y)) * flip;
	uv += (shadowSize.xy >> 1) + shadowOffset.xy;
	if (!inside(uv, shadowSize.xy))
		return 0;
	int d = shadowFrame[uv.x * shadowSize.y + uv.y];
	return d != EMPTY && float(d - base.z) - depthOffset < float(threshold) - 1e-5 ? 1 : 0;
}
int surfaceShadowOcclusion(ivec3 p, ivec3 normal, int threshold) {
	if (shadowMode == 0 || all(equal(light, ivec3(0))) || any(lessThanEqual(shadowSize.xy, ivec2(0))))
		return 0;
	int axes = int(normal.x != 0) + int(normal.y != 0) + int(normal.z != 0);
	int count = 0;
	if (axes <= 1) {
		ivec3 u = normal.x != 0 ? ivec3(0, 1, 0) : ivec3(1, 0, 0);
		ivec3 v = normal.z != 0 ? ivec3(0, 1, 0) : ivec3(0, 0, 1);
		for (int y = -1; y <= 1; y++)
			for (int x = -1; x <= 1; x++)
				count += int(shadowDistance(p + u * x + v * y) < threshold);
		return count;
	}
	// General receiver planes retain the decoded normal; no main-axis approximation.
	vec3 n = normalize(vec3(normal));
	vec3 reference = abs(n.z) < 0.9 ? vec3(0, 0, 1) : vec3(0, 1, 0);
	vec3 u = cross(reference, n);
	u /= sqrt(dot(u, u));
	vec3 v = cross(n, u);
	v /= sqrt(dot(v, v));
	ivec3 origin = p + shadowOrigin;
	for (int y = -1; y <= 1; y++)
		for (int x = -1; x <= 1; x++)
			count += surfaceShadowSample(origin, u * float(x) + v * float(y), threshold);
	return count;
}
vec4 rgba(uint c) {
	return vec4(float((c >> 16) & 255u), float((c >> 8) & 255u), float(c & 255u), float((c >> 24) & 255u)) / 255.0;
}
uint rgb(ivec3 c) { return 0xff000000u | (uint(c.x & 255) << 16) | (uint(c.y & 255) << 8) | uint(c.z & 255); }
bool plane(ivec2 uv, int z, out ivec3 p) {
	ivec2 q = sampleOffset(uv) - projectionCenter();
	int u = q.x - matrixX.z * z, v = q.y - matrixY.z * z;
	int det = matrixX.x * matrixY.y - matrixX.y * matrixY.x;
	if (det == 0)
		return false;
	ivec2 n = ivec2(u * matrixY.y - v * matrixX.y, v * matrixX.x - u * matrixY.x);
	ivec2 base = divide(n, det);
	// Exact nearest-voxel rounding with a fixed tie direction. A floating
	// reciprocal can straddle a half voxel differently after an integer pan.
	ivec2 remainder = abs(n - base * det);
	p = ivec3(base + ivec2(greaterThanEqual(remainder * 2, ivec2(abs(det)))), z);
	return true;
}
uniform int objectView, objectDeterminant, objectDepthOffset, objectCosine, objectSine;
uniform ivec3 objectInverseX, objectInverseY, objectInverseZ;
ivec3 objectWorld(ivec3 p) {
    return ivec3(divide(objectCosine * p.x - objectSine * p.y, 16384),
                  divide(objectSine * p.x + objectCosine * p.y, 16384), p.z);
}
