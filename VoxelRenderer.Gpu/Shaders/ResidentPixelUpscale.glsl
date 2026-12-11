void main() {
	ivec2 p = ivec2(gl_GlobalInvocationID.xy);
	if (!inside(p, previewSize.xy)) return;
	ivec4 color = pixelFilter == 1 ? areaPixel(canvasSize.xy, previewSize.xy, p)
		: interpolatePixel(ivec2(0), canvasSize.xy, previewSize.xy, p, pixelFilter == 3);
	imageStore(outputImage, p, vec4(color) / 255.0);
}
