# Scene format `.venv`

Voxel groups (`.vgrp`) use the same JNI schema and codec.
They reference models and other groups by ID. Custom colors on a group instance
override the corresponding slots of all contained parts; for independent
material roles, colors are set on individual part instances.

Scenes are stored as UTF-8 in JNI format. The parser in
`VoxelRenderer/src/mJNI.cs` is adapted from SPO's `mJNI.cs` and uses
.NET collections and `InvalidDataException` without depending on the SPO project.

`key=value` preserves the text after the first equals sign.
`key:` starts a multiline value; each line belonging to it starts with `|`.
One `|` is removed when reading. Lists and records can be nested.
Blank lines and comments starting with `#` are ignored. Records have unique,
known keys. Lists use consecutive indices starting at `0`.
Integer vectors use commas, Boolean values use `true`/`false`, and
decimal numbers use a period.

```text
voxelsPerMeter=32
gridStep=8
roomHeight=96
storeyHeight=104
floorHeights=0,104
lighting:
|ambient=50,50,50
|directional=255,255,255
|direction=5,-3,-9
assets:
|0=m001
instances:
|0:
||assetIndex=0
||position=-32,0,0
||rotation=1
||tilt=2
||mirrorX=true
||customColor1=101
|1:
||assetIndex=-1
||position=0,0,64
||light:
|||color=255,240,210
|||brightness=2.5
|||shadows=2
```

`assets` and `instances` are required fields. Instances require `assetIndex`
and `position`. Scene-only `yaw` is an optional finite angle in degrees, 0 inclusive to 360 exclusive; omitted means zero. It selects the nearest available horizontal perspective in the active pattern, independently of the voxel-grid transformations. A group instance in a scene can also carry `yaw`; its contained objects and lights turn around the shared group pivot while the referenced group file stays unchanged. `.vgrp` files reject nonzero `yaw`. Depth composition uses an additive origin correction, without depth scaling.

Optional voxel-grid transformations are `rotation` (0â€“3), `tilt`
(0â€“5), `mirrorX`, and `mirrorY`; their defaults are `0` and `false`.
`customColor1`/`customColor2` use palette indices 1â€“125; omitted values
inherit the asset default.

Light instances have `assetIndex=-1` and a `light` record. Its defaults
are `color=255,240,210`, `brightness=2`, and `shadows=2`. Shadow modes are
0 (off), 1 (screen space), and 2 (voxel space).

The optional top-level `lighting` record is specific to `.venv`. It stores
`ambient` and `directional` as RGB values from 0 to 255 and `direction` as
an integer light vector whose largest absolute component is 9. The zero
vector disables directional lighting. When opening a scene without
`lighting`, the editor copies the global light colors and uses the default
direction shown above. The next save writes these values into the scene.

Dimensions and `floorHeights` are optional. Without dimension settings, the
defaults are 32 voxels per meter, a grid step of 8, a room height of 96, and a
storey height of 104. Other grid settings are explicitly stored in the scene.
Catalogs and placement data use JSON. There is no separate format version or
migration path.

```powershell
python -m unittest discover -s Tools -p TestVenvFormat.py
dotnet run --project VoxelEditor.Tests -- Assets/27 Assets/32
dotnet Target/VoxelEditor.UI.Tests.dll --environment-checks
```
