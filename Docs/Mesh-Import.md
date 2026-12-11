# Import a 3D mesh

In the **+** tab, choose **Import 3D Mesh Model**. Paste an OBJ, GLB or glTF path, or use **Browse**, then **Open mesh preview**. Dropping one of these files into the editor opens the same preview. Import creates a new document and leaves existing documents and the source mesh unchanged. The selected library folder remains the destination for subsequently saving the voxel model.

The draft opens an empty voxel grid with three axis views and a free 3D view. Blue contours show boundaries, creases and silhouettes of the original mesh. The mesh remains geometric data at this stage; there are no temporary voxel copies. Very large previews reduce the number of displayed edges; voxelization always uses every triangle.

In any axis view:

| Drag | Effect |
| --- | --- |
| Inside the box | Move the mesh in the two visible axes |
| Corner grip | Scale both visible axes, anchored at the opposite corner |
| Edge grip | Scale one visible axis, anchored at the opposite edge |
| Arc outside a corner | Rotate in the visible plane, about the mesh center |
| Shift while scaling | Preserve the visible proportions |
| Shift while rotating | Snap to 15-degree increments |
| Alt while scaling | Anchor at the mesh center |

The perpendicular coordinate is preserved. Opposite views follow the mouse's screen direction. Release inside the starting view to keep the draft transformation; Escape, loss of focus or release outside restores its starting state. Draft adjustments create no voxel undo history. Use the navigation toolbar to pan, zoom or orbit the free view; return to **Transform mesh** for the grips. The import sidebar groups numeric rotation and scale by axis. Press Enter in one of these fields to apply its XYZ values. Escape clears the pending entries for that group. Scale factors must be positive.

The grid buttons choose 16, 32, 64, 128 or 256 voxels per edge. Changing the grid preserves the mesh placement. **Fit mesh to grid** centers and uniformly scales the mesh into that grid. **Source up: Y / Z** controls the source orientation; GLB/glTF defaults to Y-up and is converted to the editor's Z-up view. Changing this option fits the mesh again. OBJ defaults to Z-up because OBJ does not define a universal up direction.

**Voxelize** is the explicit conversion step. A red contour means the mesh extends outside the grid; fit or resize it before converting. Nothing is silently clipped. Choose **fill closed meshes** for solid objects or **surface only** for hollow shells. Open meshes remain open; the fill operation only fills cells enclosed by the rasterized surface. Conservative triangle/cell intersection preserves thin surfaces. Colors are quantized to the editor's existing palette and transparency representation. Vertex colors are averaged per triangle before conversion.

Voxelization runs in the background with progress and a **Stop voxelization** button; Escape also stops it. Stopping leaves the draft editable. Completion creates one document undo step. Ctrl+Z restores the original empty grid and editable mesh; Ctrl+Shift+Z restores the voxels. Save the result normally as `.van`. Saving an unconverted draft is blocked to avoid writing an empty voxel model. The **Cancel import** icon and Escape close an idle mesh draft. Enter starts voxelization from the idle draft. During a drag, Enter keeps the transform and Escape restores the starting transform.

## Supported mesh data

- **OBJ:** polygon faces, positive and relative negative indices, `v/vt/vn` face syntax, continued lines, concave polygon triangulation, vertex RGB colors, MTL diffuse color and opacity. Export curves/NURBS as polygons first.
- **GLB and glTF 2.0:** binary, external local and base64 buffers; interleaved buffer views; indexed and unindexed triangles, strips and fans; sparse accessors; normalized vertex colors; active scenes, nested nodes and their matrix/TRS transformations; base material colors and alpha modes. Skinned models use their static mesh pose.
- Image textures are not sampled. The draft displays a note when a material references a diffuse/base-color texture. Draco and other unsupported required extensions produce an explicit error; export an uncompressed glTF 2.0 mesh. Animation, morph animation and PBR lighting are not baked into voxel colors.

Inputs are limited to 256 MB per primary mesh file and one million output triangles. Invalid files do not create a partial document.

The parser follows the [glTF 2.0 specification](https://registry.khronos.org/glTF/specs/2.0/glTF-2.0.html) and the [Wavefront OBJ format](https://www.loc.gov/preservation/digital/formats/fdd/fdd000507.shtml).

## Checks

`VoxelEditor.Tests --editing-checks` includes OBJ/MTL, concave faces, GLB hierarchy and stride, indexed geometry, sparse accessors, normalized colors, external/data buffers, surface/solid conversion, bounds rejection and cancellation.

`VoxelEditor.UI.Tests --mesh-import-checks --screenshots` drives the + button, path dialog, file drop and mouse grips in all three axis views and their opposite sides. It checks empty drafts, preservation of existing documents, tab switching, source-file integrity, explicit conversion, undo/redo and software/GPU image equality. A separate production-path assertion checks GPU transfers without validation readbacks. Wire contours are SDL drawing commands; the voxel renderer receives the final edited raw voxel grid through its ordinary source path.
