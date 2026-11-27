void main() {
	ivec2 p = ivec2(gl_GlobalInvocationID.xy);
	if (!inside(p, canvasSize.xy)) return;
	ivec2 q = p * 2;
	vec4 sum = round(imageLoad(sourceImage, q) * 255.0)
		+ round(imageLoad(sourceImage, q + ivec2(1, 0)) * 255.0)
		+ round(imageLoad(sourceImage, q + ivec2(0, 1)) * 255.0)
		+ round(imageLoad(sourceImage, q + ivec2(1, 1)) * 255.0);
	imageStore(outputImage, p, floor((sum + 2.0) * 0.25) / 255.0);
}
