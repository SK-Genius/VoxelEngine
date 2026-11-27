// The CPU supplies immutable plane rules as control patterns. Dynamic bounds
// prevent the driver from expanding these lookups into the raster shader.
ivec4 strictClip(ivec3 q, bool inverse) {
 uint mask = 0u;
 for (int i = 0; i < strictSampleCount; i++) {
  ivec3 d = ivec3(i % 3 - 1, (i / 3) % 3 - 1, i / 9 - 1);
  if (sourceFilled(q + d) != inverse) mask |= 1u << i;
 }
 if (mask == 0x7ffffffu) return ivec4(0);
 for (int i = 0; i < strictPatternCount; i++) {
  int p = i * 5;
  if (uint(scratchMetadata[p]) == mask)
   return ivec4(scratchMetadata[p+1], scratchMetadata[p+2], scratchMetadata[p+3], scratchMetadata[p+4]);
 }
 return ivec4(0);
}
