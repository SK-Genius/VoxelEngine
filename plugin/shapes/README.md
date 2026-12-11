# Shape plugins

Each subdirectory contains an independent plugin implementing `mVoxelShapes.iShapePlugin`.

- `Sphere` creates an ellipsoid fitted to the bounding box.
- `Box` creates a cuboid.
- `Cylinder` creates an elliptical cylinder.
- `Cone` creates a cone or truncated cone with the `tip` parameter.

The editor discovers plugin DLLs in `plugin/shapes` beside the executable. The Windows build and publish targets copy these four DLLs there. New plugins can reference `VoxelEditor.csproj`, implement the interface, and be installed as additional DLLs without changing the host's shape list.

See [the API and workflow documentation](../../Docs/Shape-Plugins.md) for coordinates, parameter types, defaults and lifecycle.
