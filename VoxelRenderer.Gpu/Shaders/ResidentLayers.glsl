layout(std430, binding = 13) readonly buffer LayerSelection { uint layerSelection[]; };
uniform ivec3 layerCenter, layerOrigin, layerOutput, layerView;
uniform int layerAxis, layerCoordinate, layerSelected, layerColors, layerSelectionSparse;
uniform int layerZoomBits, layerBackground;
int component(ivec3 p, int a) { return a == 0 ? p.x : a == 1 ? p.y : p.z; }
int rowAxis(ivec3 p) { return p.x != 0 ? 0 : p.y != 0 ? 1 : 2; }
ivec3 layerCell(vec2 pixel) {
	int u = rowAxis(matrixX), v = rowAxis(matrixY);
	ivec3 p = layerCenter;
	p[u] = int(floor((pixel.x * pixelStep - ((canvasSize.x * pixelStep) / 2)) / float(matrixX[u]) + .5)) + layerCenter[u];
	p[v] = int(floor((pixel.y * pixelStep - ((canvasSize.y * pixelStep) / 2)) / float(matrixY[v]) + .5)) + layerCenter[v];
	p[layerAxis] = layerCoordinate;
	return p;
}
int layerSample(ivec3 p) {
	p += blockSize / 2;
	if (any(lessThan(p, ivec3(0))) || any(greaterThanEqual(p, blockSize))) return 0;
	if (layerSelected != 0) {
		bool sparse = layerSelectionSparse != 0;
		int base = sparse ? int(layerSelection[voxelBrickIndex(p)]) : 0;
		if (!sparse || base != 0) {
			int i = voxelIndex(p, base, sparse);
			int selected = voxelByte(layerSelection[i >> 2], i);
			if ((selected & 127) != 0) return selected;
		}
	}
	return voxel(p);
}
void main() {
	ivec2 uv = ivec2(gl_GlobalInvocationID.xy);
	if (inside(uv, canvasSize.xy)) {
		ivec3 p = layerCell(vec2(uv));
		int value = layerSample(p);
		int i = uv.x * canvasSize.y + uv.y;
		frame[i] = (value & 127) == 0 ? ivec4(0, EMPTY, 0, 0) : ivec4(materialColor(value, layerColors), project(p - layerCenter).z + depthOffset, 0, bits(p - layerCenter));
		winners[i] = 0;
	}
	if (!inside(uv, layerOutput.xy)) return;
	float layerZoom = intBitsToFloat(layerZoomBits);
	vec2 pixel = ((vec2(uv) + .5) * vec2(layerView.xy) / vec2(layerOutput.xy) - (vec2(layerView.xy) - vec2(canvasSize.xy) * layerZoom) / 2) / layerZoom - .5;
	ivec3 p = layerCell(pixel);
	int u = rowAxis(matrixX), v = rowAxis(matrixY);
	if (p[u] < -blockSize[u] / 2 || p[u] >= blockSize[u] - blockSize[u] / 2 || p[v] < -blockSize[v] / 2 || p[v] >= blockSize[v] - blockSize[v] / 2) { imageStore(outputImage, uv, rgba(uint(layerBackground))); return; }
	int value = layerSample(p);
	ivec2 screen = layerOrigin.xy + ivec2(uv.x, layerOutput.y - 1 - uv.y);
	if ((value & 127) == 0 && (screen.x & 1) == 1 && (screen.y & 1) == 0) {
		for (int n = 0; n < blockSize[layerAxis]; n++) {
			int d = matrixZ[layerAxis] < 0 ? blockSize[layerAxis] - 1 - n : n;
			if (d - blockSize[layerAxis] / 2 == layerCoordinate) continue;
			ivec3 q = p; q[layerAxis] = d - blockSize[layerAxis] / 2;
			value = layerSample(q);
			if ((value & 127) != 0) break;
		}
	}
	uint color = (value & 127) == 0 ? uint(layerBackground) : rgb(colorRgb(materialColor(value, layerColors)));
	imageStore(outputImage, uv, rgba(color));
}
