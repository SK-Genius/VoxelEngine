# VAN voxel animations

`.van` is the only supported voxel file format, for static models and animations alike. A static model is a sequence with one frame. All frames use the same power-of-two cube size (1–256), material defaults and smoothing mode. The default rate is **5 frames per second**, with **Loop** playback. Old `.vxx` files and their binary layout are rejected; there is no compatibility loader.

All multibyte values are little-endian. The fixed header is 35 bytes long. All triples use X, Y, Z order.

| Offset | Bytes | Value |
| --- | --- | --- |
| 0 | 4 | ASCII `VAN2` |
| 4 | 6 | Storage cube dimensions, three UInt16 values |
| 10 | 4 | FPS as IEEE 754 binary32; finite and greater than zero |
| 14 | 1 | Playback mode: `0` Loop, `1` Bouncing, `2` Single, `3` Collection |
| 15 | 4 | Positive signed 32-bit frame count |
| 19 | 1 | Custom 1, range 1–125 |
| 20 | 1 | Custom 2, range 1–125 |
| 21 | 1 | Smoothing mode: `0` Off, `1` Shrink3, `2` Shrink2, `3` Stay3, `4` Expand2, `5` Expand3 |
| 22 | 6 | Occupied bounding box size in voxels, three UInt16 values |
| 28 | 6 | Bounding box minimum relative to the origin voxel, three Int16 values |
| 34 | 1 | Axis origin flag, `0` for the lower voxel corner or `1` for the voxel center |

The offset is the integer difference between the box minimum and the origin voxel in storage cube indices. The flag selects the exact origin point in that voxel. Subtract the stored offset from the decoded box minimum to reconstruct the origin voxel. The box is the tight union across all decoded frames. Cells with material index zero (bytes 0 and 128) are empty. For a completely empty clip the size is zero and the offset uses `floor(dimensions / 2)` as the box minimum.

The origin may lie outside the cube. New models place it at the center of the voxel at index `floor(dimensions / 2)`. For an 8³ cube with only cell `(1, 5, 3)` occupied and the default origin at `(4, 4, 4)`, the stored size is `(1, 1, 1)` and the offset is `(-3, 1, -1)`. With the corner flag, the origin is at the minimum corner of voxel `(4, 4, 4)` and the integer offset is the same.

Each frame contains a reference byte, a positive signed 32-bit payload length, and that many payload bytes. Reference `0` selects an all-zero cube as the base. Reference `k` from 1 through 255 selects the frame `k` positions earlier. The first frame must use zero; forward and out-of-range references are rejected.

For each voxel, `delta = currentByte XOR baseByte`. Delta bytes follow Morton order: X contributes bit 0, Y bit 1 and Z bit 2 of each octree level, visiting children 0 through 7 recursively. Each payload contains exactly one complete cube, without a separate header or material footer. Decoding applies XOR again to recover all 256 possible original voxel bytes. Truncated streams, invalid dimensions or metadata, overflowing runs, extra payload bytes and trailing file data are rejected. Saving replaces the destination atomically.

A byte other than `0x80` is a literal. The pair `0x80, 0` represents literal `0x80`. The pair `0x80, n`, with `n` from 1 to 255, repeats the preceding decoded byte `n + 2` additional times; a repeat without a preceding literal is invalid. Runs must fill the cube exactly.

`mVoxelAnimation.ReadHeader(stream)` exposes the box and the origin flag without decoding frames. Full decoding checks the stored box size against the voxels and reconstructs the cube-relative `clip.Origin`. Saving recomputes the box size and offset from the current frames and origin. `mVoxelSprite.Load`/`Decode` return the first frame for consumers such as static thumbnails. `GetOrigin`/`SetOrigin` access its origin and `Save`/`Encode` write a complete one-frame clip. Both APIs accept only `.van` paths and the 35-byte-header `VAN2` format.

To migrate files from the original 41-byte VAN2 header, run `python Tools/MigrateVan2.py Assets --backup Target/Van2BeforeOffsetMigration`. The script subtracts the old origin offset from the old box offset and copies every frame byte as is. It also accepts a single `.van` path.

Loop repeats the sequence. Bouncing plays `0, 1, …, last, last-1, …, 1`, without duplicating the endpoints. Single plays once and holds the last frame. Collection advances only when a frame is explicitly selected; scene instances store that zero-based selection in their optional `frame` field. Scenes and groups otherwise keep referring to the animation's stable asset ID.

## Editor

Create a model or animation through **New**, or show animation controls for a new model with **Animation / frames**. Both document types save as `.van`. The timeline supports selecting, inserting blank frames, duplicating and deleting frames, changing FPS, choosing a backward reference and cycling the playback mode. Numbered buttons follow the current timeline page.

**Alt+Left/Right** changes frames, **Ctrl+Enter** plays/pauses, and **Escape** pauses. Text fields take priority over these commands. Frame navigation and playback do not change document history. Frame content, frame structure, reference changes, FPS and playback mode support Undo/Redo. Frames are padded at the origin when an edit grows the common cube.

**Onion** cycles from off through four neighbouring frames in each direction. Previous frames are tinted green and following frames red, with lower opacity for more distant frames. Onion layers are editor aids: they do not change voxel bytes, model depth, picking, shadows, undo history or the saved file. They use the existing depth-aware reference compositor on both renderers. GPU rendering uploads only original frame voxels; smoothing, sprite generation, onion composition and output remain on the GPU. Returning to a resident frame reuses its existing GPU data.

Codec and playback checks run in `VoxelEditor.Tests`. The SDL integration check is `VoxelEditor.UI.Tests --animation-checks`; `--screenshots` additionally captures the timeline and onion view with software and GPU.

`VoxelEditor.Tests --asset-format-checks <workspace>` decodes and re-encodes every VAN clip byte for byte and rejects any remaining removed-format file. `dotnet run --file Tools/VoxelAssetAudit.cs -p:OutputType=Exe -- <workspace> --catalog-hashes` also validates compressed frames inside ZIPs, catalog paths, dimensions and file hashes.
