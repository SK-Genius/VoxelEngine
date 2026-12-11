// Preview bounds are inactive in this pass. Their binding holds depth/color
// pairs here, keeping the common shader interface within 16 storage blocks.
uniform int referenceIndex, referenceAlpha;
uniform ivec3 referenceTint;
void main() {
	ivec2 uv = ivec2(gl_GlobalInvocationID.xy);
	if (!inside(uv, canvasSize.xy)) return;
	int i = uv.x * canvasSize.y + uv.y;
	ivec3 color = ivec3(imageLoad(sourceImage, uv).rgb * 255.0 + 0.5);
	color = color * referenceTint / 255;
	int encodedColor = (referenceAlpha << 24) | (color.r << 16) | (color.g << 8) | color.b;
	int target = 2 * (referenceIndex * canvasSize.x * canvasSize.y + i);
	scratchMetadata[target] = encodedColor;
	scratchMetadata[target + 1] = frame[i].x == 0 ? EMPTY : frame[i].y;
}
