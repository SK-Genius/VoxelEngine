# Planes in the voxel editor

**Edit planes** in the **Edit mode** group above the tool grid enables the three axis views and a free 3D preview. **Surface** returns to surface editing. The mode belongs to the open document and applies to its drawing tools. A shared X/Y/Z intersection determines the editing planes:

| View | Editing plane | Clicking to select a plane sets |
| --- | --- | --- |
| Top / Bottom (XY) | Constant Z | X for YZ and Y for XZ |
| Front / Back (XZ) | Constant Y | X for YZ and Z for XY |
| Right / Left (YZ) | Constant X | Y for XZ and Z for XY |

Use **Select planes (P)** and an assigned editing mouse button to set the intersection along the two visible axes. The third coordinate is preserved. The intersection lines and the coordinate in the view title show the current planes. **Comma / Period** moves the editing plane of the active axis view by one voxel. You can also enter numeric X, Y, and Z values on the left and apply them with the **Apply plane positions** icon or Enter. Escape restores the applied coordinates. Coordinates are relative to the model center.

The current plane is displayed in full with its material colors. All other planes provide context. They occupy exactly one pixel per 2×2 screen block:

```text
0 1
0 0
```

The pattern aligns with the actual screen grid; zooming neither enlarges nor shifts it. The current plane remains accessible even behind foreground voxels. Context voxels are not used as hits on the editing plane. While editing planes, the free view serves as a 3D preview; you can navigate there without accidentally painting outside the plane.

## Painting tools

The additional bottom toolbar contains **Pencil (B)**, **Line (L)**, **Rectangle (R)**, **Ellipse (O)**, and **Fill (G)**. Rectangle and ellipse support outlines or filled areas. The brush width for pencil and line is an odd number from 1 to 33; Minus and Plus change it in steps of two. Fill uses four-connected cells with the same material number within the current plane, including empty cells.

The existing tool modes determine the effect:

- **Place voxels** draws with the selected color and can fill empty cells or replace existing ones.
- **Paint** recolors occupied cells only.
- **Erase / E** removes voxels in the plane.
- **Eyedropper / I** picks the material from the plane, including the custom slot and transparency bit.

**Click/drag with the assigned mouse button** applies its tool in the current edit mode. A preview appears while dragging; releasing or pressing Enter commits the changes as a single undo step. **Escape** or releasing outside the view discards the preview. Selecting planes, navigating, and switching tools do not change the document history. Both voxel grids and the selected planes remain associated with their document when switching between open tabs. Changing edit mode preserves the voxel selection and mouse-button assignments. Choosing another tool preserves the current mode and plane coordinates.

Text input takes priority over tool shortcuts. Switching to **1 view** exits plane mode. The edit mode and plane coordinates are document UI state; `.van` continues to store the complete model.

## Implementation and checks

`mVoxelPlaneEditing` contains the bounded 2D operations without a UI. The software view and the GPU compute shader use the same projection. The GPU receives only the original voxel grids along with camera and plane parameters. Rendering, the context pattern, and output to the SDL texture run on the GPU. The normal editor path has no CPU-generated sliced voxel cube and no image or metadata readbacks.

`VoxelEditor.Tests` checks the grid operations. `VoxelEditor.UI.Tests --layer-checks --screenshots` checks all axes and opposite sides, pixel equality, screen patterns, painting tools, cancellation, history, and tabs on software/GPU. A dedicated transfer check within this suite runs without validation readbacks; image comparisons use the separate, explicit test entry point.
