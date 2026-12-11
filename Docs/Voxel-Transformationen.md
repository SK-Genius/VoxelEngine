# Interactive voxel selection transforms

Select voxels, then click the **Transform selection** tile in the left tool grid with the mouse button you want to use. The tile is enabled whenever voxels are selected, including while another tool is active. **Ctrl+T** also activates it. The XY, XZ and YZ views display a frame with corner grips, edge grips, rotation arcs and a pivot. The opposite-side views use the same controls. The free view shows the 3D result. Enabling the tool preserves the current axis view.

| Drag target | Action | Default anchor |
| --- | --- | --- |
| Inside the frame, away from the pivot | Move in the two visible axes | Starting position |
| Corner grip | Scale the two visible axes | Opposite corner |
| Edge grip | Scale one visible axis | Opposite edge |
| Arc outside a corner | Rotate in the visible plane | Pivot |
| Ctrl + edge grip, parallel to the edge | Shear | Opposite edge |
| Pivot cross | Move the pivot on the voxel grid | Starting pivot |

The transformation affects all selected voxels along the view's depth. Their perpendicular coordinate is preserved. XY rotation turns about Z, XZ about Y, and YZ about X. Turning the mouse clockwise produces a clockwise screen rotation on either side of the model.

**Shift** constrains movement to the first clearly moved visible axis. While scaling, it preserves the proportions of the two visible axes, including when dragging an edge. For rotation and shear, it snaps to 15-degree increments. **Alt** anchors scaling and shear at the pivot instead of the opposite corner or edge. Shift and Alt can be combined or changed during a gesture. The operation itself is selected on mouse-down: releasing Ctrl during a shear keeps shearing. Hover highlights the grip and updates the cursor badge and status hint.

Scaling snaps the dragged dimensions to whole-voxel lengths and clamps each visible dimension to at least one voxel. Choose XY, XZ or YZ to edit the corresponding pair of axes with the mouse. The tool parameters show concise grip instructions and **Reset pivot**. Text editing shortcuts take priority over editor shortcuts.

## Preview and history

Every mouse position is evaluated from the selection at the start of the gesture. All four views show the actual voxel result, together with the transformed frame. The gray dashed frame marks the resulting voxel bounds. The status bar shows the live translation, factors or angle. Moving a handle back to its original position restores the source without accumulated resampling.

The source selection is replaced, not duplicated. Nonselected model voxels stay unchanged. Where the transformed selection overlaps nonselected voxels, the existing separate-selection behavior applies: releasing the selection or stamping writes the selected values at those destination cells. Stamping is an explicit copy operation; transforming alone never leaves a copy at the old selected positions.

Release the assigned mouse button inside the starting view, or press Enter, to commit exactly one undo step. Escape, loss of focus, or release outside that view cancels the gesture and restores the source selection, grid size and pivot. A click without changes creates no history entry. Ctrl+Z undoes and Ctrl+Shift+Z redoes. The selection remains active after the operation.

The pivot starts on a voxel center near the selection midpoint and can be moved in any axis view. **Reset pivot** centers it again. Moving or resetting the pivot does not modify geometry or create document history. If the transformed selection needs more space, the model cube grows without changing world coordinates. Operations exceeding the supported 256-voxel edge are rejected as a whole; the frame is shown in red and no voxels are clipped.

## Discrete rotation and shear

Free rotation uses three integer shears per slice. Whole quarter turns are exact, and the remaining angle is at most 45 degrees. Every selected voxel, including its material bits, appears exactly once. Rotation by the negative angle reverses the permutation. On very small selections, small angle changes can leave voxel positions unchanged until a row or column moves by one cell.

Interactive shear shifts complete voxel rows by whole cells, preserving the selected voxel count and material values. Scaling samples the voxel volume without additional smoothing and therefore changes the count. The renderer receives the resulting edited raw voxel grids through its existing path; all GPU rendering stages remain on the GPU.

`VoxelEditor.Tests --editing-checks` checks lossless transforms, inverse operations, quarter turns, materials, replacement and atomic failure. `VoxelEditor.UI.Tests --selection-transform-checks --screenshots` drives real SDL mouse/key events on software and GPU, checks all three axes and opposite sides, previews, modifiers, cancellation, history, pivot and text input. It compares all four rendered views separately from a production-path GPU transfer check that uses no validation readbacks.
