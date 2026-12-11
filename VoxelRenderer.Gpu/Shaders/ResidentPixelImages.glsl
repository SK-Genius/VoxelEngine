#version 430 core
layout(local_size_x = 8, local_size_y = 8) in;
layout(rgba8, binding = 0) uniform writeonly image2D outputImage;
layout(rgba8, binding = 1) uniform readonly image2D sourceImage;
layout(std430, binding = 12) readonly buffer ScratchMetadata { int scratchMetadata[]; };
uniform ivec3 canvasSize, previewSize;
uniform int previewFit;

bool inside(ivec2 p, ivec2 s) { return all(greaterThanEqual(p, ivec2(0))) && all(lessThan(p, s)); }
