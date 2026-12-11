# Voxel editing without a UI

## Custom colors in nested groups

`mVoxelGroups.ColorSlots(library, node, instance)` returns all custom colors used by a voxel item or, recursively, by all parts of a group. Each entry contains `Key`, `Label`, `Slot`, `Default`, `Value`, and `Overridden`. Repeated parts are addressed separately. `mVoxelGroups.SetColor(library, node, instance, key, paletteIndex)` sets an instance-specific override (1–125); `null` removes it and restores the underlying default. This API requires no UI or renderer.

Each level of a group path consists of an asset ID and a zero-based occurrence number, followed at the end by slot number 1 or 2, for example `kopf@0/haare@1/1`. `PartPaths(environment)` returns the direct part paths. Names, tags, and reordering other assets do not change these addresses. The instance stores only explicit overrides in `PartColors`; copying creates an independent dictionary. `Expand` and `Flatten` resolve inheritance down to the individual voxel parts. Existing group-wide `CustomColor1`/`CustomColor2` values are converted into individual entries when editing individual colors, so resetting one entry preserves the other colors.

The methods only set and read material parameters. The original voxel arrays are preserved. The GPU path receives the resolved leaf colors as control parameters.

## Selection and operators

Bounded drawing operations on a single plane are provided by `mVoxelPlaneEditing`: `Points(view, plane, start, end, shape, width, filled, edge)` returns voxel positions for pencil, line, rectangle, or ellipse. `Flood(grid, view, start)` returns a four-connected fill region with equal material values. The view is 0=XY, 1=XZ, or 2=YZ; positions and the plane coordinate are relative to the model center. The functions do not modify any data. `tDocument.Paint` applies the positions as an edit. Editor usage is described in [Planes in the voxel editor](Voxel-Ebenen.md).

The public API is provided by `mVoxelEditing` in `VoxelEditor.dll`. It requires no SDL, `VoxelEditor.Windows.dll`, window, camera, or renderer. The editor uses the same core for selection and operators. A future MCP adapter can call these methods directly.

`mVoxelReferences.tSession` also manages temporary reference items without a UI. `Add(path, modelEdge)` loads a named `.van` or `.vgrp` library item with its dependencies and selects it. `Select(id, aToggle, aRange)` supports single, multiple, and range selection. `Translate(delta)`, `Rotate(axis, quarterTurns)`, `Mirror(axis)`, and `SetAlpha(0|25|50|100)` act on this selection; axes are 0=X, 1=Y, and 2=Z. The position denotes the reference origin relative to the center of the model being edited. Raw voxel items use half their grid edge length as an anchor; groups use half the model edge length. `Placed(reference)` returns the composed leaf transformations, including material defaults. `Refresh()` reloads changed sources, and `RemoveSelected()` removes references. The reference session has no connection to `tDocument` or its serialization. The caller keeps it entirely in memory.

`tDocument` takes the supplied voxel array as `Original` and owns a second array of the same size, `Selected`. The caller may read the arrays for inspection. Changes should go through the API; after modifying arrays directly, call `Refresh()`. Pass `CloneVoxels(source)` to start an independent document.

Coordinates denote integer voxel centers relative to `floor(Edge / 2)`. Enlarging the grid preserves these world coordinates. Material defaults and the smoothing property apply to both grids together.

`CustomColors(voxels).SmoothMode` selects `Off`, `Shrink3`, `Shrink2`, `Stay3`, `Expand2`, or `Expand3`. The legacy `Smoothing` boolean remains compatible: enabling an off asset selects `Shrink3`, enabling an already active asset retains its mode, and disabling selects `Off`. Clones, persistent history, VAN exports, and JNI sessions preserve the full mode. JNI retains the boolean field for existing clients and adds `smoothMode`; older sessions without that field use the legacy boolean interpretation.

```csharp
using System.IO;
using System.Numerics;
using static mV3;
using static mVoxelEditing;

var document = new tDocument(mVoxelSprite.Load("teil.van"));
var mask = document.Query(new tRegion(
    tPlane.XY, tShape.Rectangle, new Vector2(-4, -3), new Vector2(4, 3),
    Depth: tDepth.Column));
document.Select(mask);                         // Original -> Selected: move
document.Translate(V3(8, 0, 0));
document.Stamp();                              // Selected -> Original: copy
document.Rotate90(mVoxelRenderer.tAxis.Z);
document.Scale(new Vector3(2, 1, 1));
document.Shear(0.25f, 0, 0, 0, 0, 0);          // X += 0.25 * Y

// A session preserves both grids, including overlapping copies.
File.WriteAllText("bearbeitung.jni", mVoxelEditingJNI.Serialize(document));
var restored = mVoxelEditingJNI.Deserialize(File.ReadAllText("bearbeitung.jni"));

// A .van export contains the merged model without clearing the selection.
mVoxelSprite.Save("ergebnis.van", restored.Merge());
```

## Selection and masks

`Select(positions, combine)` moves matching occupied cells from the original grid into the selected grid. An already selected cell preserves its existing original copy. `Add` extends the selection, `Replace` replaces it, `Intersect` keeps only selected matches, and `Subtract` deselects matches. Voxels removed from the selection move back to the original grid, overwriting occupied cells there. `SelectAll()` and `DeselectAll()` are the corresponding shortcuts.

`Query(region)` finds matching world coordinates independently of any screen view. `Rectangle`, `Ellipse`, and `Brush` support XY, XZ, and YZ. The brush covers the entire path between start and end, so jumps in movement leave no gaps. The radius is specified in voxels. `Column` covers all depths of a voxel column, while `Front` covers only the frontmost occupied voxel. `Reverse` selects the opposite side. The default sides correspond to Top (+Z), Front (-Y), and Right (+X). Both the original and selected grids are considered when determining the frontmost occupied cell.

`Query(regions, intersection)` computes the union or intersection of multiple masks. Computing a mask does not modify either grid. Only `Select` applies it. This allows clients to build and inspect masks first, then apply them as a single step.

## Data operations

- `Stamp()` copies the selection into the original grid, overwrites occupied cells, and preserves the selection. Repeated stamping at an unchanged position is idempotent.
- `DeleteSelection()` discards only selected voxels. Previously stamped copies are preserved.
- `Paint(positions, color, fillEmpty)` edits only the selected grid when a selection exists, otherwise the original grid. `fillEmpty: true` also places new voxels; an empty color deletes the affected voxels.
- `Translate`, `Rotate90`, `Mirror`, `Scale`, `Shear`, and `Transform` modify only the selection.
- `RotateShears(axis, degrees, pivot = null)` rotates the selection by integer row/column permutations in each slice perpendicular to the axis. It preserves the exact voxel count, colors and material bits. The pivot is rounded to a voxel center. Exact quarter turns reduce the remaining angle to at most 45 degrees; negative angles undo the corresponding positive permutation in reverse order. A rotation followed by its negative restores every voxel position and value. Integer rounding can leave very small rotations unchanged on a small selection.
- `ShearVoxels(targetAxis, sourceAxis, factor, pivot = null)` shifts each voxel row by an integer amount using `target += round(factor * (source - pivot[source]))`. Axis indices are 0=X, 1=Y, 2=Z. Different target/source axes are required. This operation is bijective, preserves materials, accepts fractional pivots, and is undone by the opposite factor at the same pivot.
- `Capture(previousSnapshot = null)` returns immutable octree roots for both grids along with the pivot. The optional predecessor enables structural sharing; without a parameter, the last snapshot is used. `Restore(snapshot)` and `new tDocument(snapshot)` create independent working grids. `snapshot.Original` and `snapshot.Selected` are `mVoxelOctree.tTree` instances with `Edge`, `Get(x,y,z)`, `ToArray()`, and `Same(other)`. `SharedBytes(trees)` estimates the shared memory used by the history. A client can use this to build its own undo/redo history.

Each operation returns `tResult` with the change type, selected voxel count, grid edge length, and version. Selection-only changes are marked as `Selection`. Stamping, deleting, and actual voxel edits are document changes. The UI does not create document history entries for selection-only changes.

The initial pivot is at the voxel-centered midpoint of the selection. It is preserved during transformations and moves with translations. This makes quarter turns and mirroring exactly reversible. Clients can set `Pivot`; `Transform` also accepts an explicit pivot. For example, `Shear(XY, XZ, YX, YZ, ZX, ZY)` uses `XY` for `X += XY * Y`.

`Transform` and the existing matrix-based operators create a new voxel volume through inverse sampling. Enlargement fills the volume without smoothing; material values remain discrete. `RotateShears` and `ShearVoxels` instead move the original selected voxel records without resampling. These are document edits. The renderer receives the edited raw voxels; no voxels are scaled on the CPU for GPU rendering. A non-invertible or invalid operator is rejected atomically. When needed, the grid grows to the next power of two, up to the supported power-of-two cube edge length of 256; beyond that, the entire operation is rejected without clipping.

JNI sessions use `version=2`, both grids as Base64-encoded voxel bytes, the pivot, and material defaults. `Serialize`/`Deserialize` have no filesystem side effects. An MCP adapter can transport the string directly or save it as `.jni` itself. An MCP server is not part of this API.

## Checks

`VoxelEditor.Tests --editing-checks` checks the core without a UI. `VoxelEditor.UI.Tests --voxel-selection-checks` checks the editor integration on software and GPU. Separate GPU transfer checks in this suite run without validation readbacks and verify that only the two original voxel grids are uploaded. Pixel equality is additionally checked through the explicit test entry point.
