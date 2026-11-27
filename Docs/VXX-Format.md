# VXX voxel cubes

Voxel files use `.vxx` exclusively. The edge length is a power of two: 1, 2, 4, 8, 16, 32, 64, 128, or 256. Other dimensions and legacy `.v16`, `.v27`, or other `.vN` files are rejected. The editor has no converter or automatic migration.

The first six bytes contain X, Y, and Z as unsigned 16-bit little-endian integers. All three values must be identical. The voxels follow in Morton order: X supplies bit 0, Y bit 1, and Z bit 2 at each octree level. The eight children are traversed from 0 to 7.

The stream uses byte-level run-length encoding:

- Any byte other than `0x80` is a single material value.
- `0x80 0x00` is the single material value `0x80`.
- `0x80 k` with `k > 0` repeats the last emitted material value another `k + 2` times. A literal must precede a repetition.

The stream must fill the cube exactly. Missing data, overflowing runs, and extra data are rejected. All 256 voxel values are preserved unchanged.

The last two bytes hold the material defaults. Their lower seven bits contain Custom 1 and Custom 2 (1–125). Bit 7 of Custom 1 enables smoothing. With bit 7 of Custom 2 clear, this is the legacy format: smoothing off or **3xShrink**, with unchanged voxel bytes and file length.

Bit 7 of Custom 2 marks an extended footer. One mode byte immediately precedes the two palette bytes and is excluded from the RLE stream: `2 = 2xShrink`, `3 = 3xStay`, `4 = 2xExpand`, `5 = 3xExpand`. Custom 1's smoothing bit must also be set. Invalid mode values and inconsistent footers are rejected. The extension adds one byte and preserves all voxel/material values; older readers reject these new modes. Legacy files remain readable without migration.

`mVoxelSprite.Load`, `Save`, `Encode`, and `Decode` implement this format. `Save` writes atomically. The repository audit runs as a C# program through `dnx`:

```powershell
dnx cs-script.cli@4.9.6 -- Tools/VoxelAssetAudit.cs D:/Projekte/VoxelGames
```

It checks standalone models, models in ZIP archives, catalog dimensions, and legacy file extensions. `--catalog-hashes` additionally checks catalog checksums when needed, for example after exporting a package. Edited assets remain loadable without content validation. During the one-time conversion of existing assets, smaller storage cubes were padded with empty voxels at the origin, and instance positions were adjusted for rotated, tilted, and mirrored models. IDs, names, tags, material values, and occupied geometry are preserved.
