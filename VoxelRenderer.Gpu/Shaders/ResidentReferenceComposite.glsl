// Binding 12 contains reference depth/color pairs during this pass.
uniform int referenceCount, referenceTool;
void main() {
	ivec2 uv = ivec2(gl_GlobalInvocationID.xy);
	if (!inside(uv, canvasSize.xy)) return;
	int i = uv.x * canvasSize.y + uv.y;
	int stride = canvasSize.x * canvasSize.y;
	ivec3 model = ivec3(imageLoad(sourceImage, uv).rgb * 255.0 + 0.5);
	int modelDepth = referenceTool != 0 && toolFrame[i].w > 0 ? toolFrame[i].y : frame[i].x == 0 ? EMPTY : frame[i].y;
	int modelAlpha = 4;
	int winner = winners[i] - 1;
	if (selectedInstance >= 0 && winner >= 0 && instances[winner].world.w != selectedInstance) {
		modelAlpha = 1;
		model = clamp(model * 4 - ivec3(765), ivec3(0), ivec3(255));
	}
	ivec3 color = ivec3(255);
	int previousDepth = 2147483647;
	int previousIndex = -1;
	for (int step = 0; step <= referenceCount; step++) {
		int bestDepth = -2147483647;
		int best = -1;
		ivec3 bestColor = ivec3(0);
		int bestAlpha = 0;
		for (int n = 0; n <= referenceCount; n++) {
			int source = 2 * (n * stride + i);
			ivec2 layer = n == referenceCount ? ivec2(0, modelDepth) : ivec2(scratchMetadata[source], scratchMetadata[source + 1]);
			int d = layer.y;
			if (d == EMPTY || d > previousDepth || (d == previousDepth && n <= previousIndex)) continue;
			if (d > bestDepth || (d == bestDepth && (best < 0 || n < best))) {
				best = n; bestDepth = d;
				bestColor = n == referenceCount ? model : ivec3((layer.x >> 16) & 255, (layer.x >> 8) & 255, layer.x & 255);
				bestAlpha = n == referenceCount ? modelAlpha : (layer.x >> 24) & 7;
			}
		}
		if (best < 0) break;
		color = (bestColor * bestAlpha + color * (4 - bestAlpha)) / 4;
		previousDepth = bestDepth; previousIndex = best;
	}
	if (inside(cursorPosition.xy, canvasSize.xy) && cursorPosition.x >= 5 && cursorPosition.y >= 5 &&
		cursorPosition.x < canvasSize.x - 5 && cursorPosition.y < canvasSize.y - 5 &&
		((uv.x == cursorPosition.x && abs(uv.y - cursorPosition.y) <= 5) || (uv.y == cursorPosition.y && abs(uv.x - cursorPosition.x) <= 5)))
		color = ivec3(252, 0, 252);
	imageStore(outputImage, uv, vec4(vec3(color) / 255.0, 1));
}
