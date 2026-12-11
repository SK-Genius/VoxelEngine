# GPU renderer

The Windows editor uses an OpenGL 4.3 compute renderer with atlases kept resident on the GPU and direct output to an SDL texture. `GUI_Lib` draws this texture together with the editor UI. The normal GPU rendering path has no image readback or subsequent image upload.

## Starting

```powershell
dotnet build VoxelEditor.Windows/VoxelEditor.Windows.csproj --disable-build-servers -m:1
.\Target\VoxelEditor.Windows.exe
```

The GPU renderer starts by default; `--renderer=gpu` selects it explicitly. `--renderer=software` selects the software renderer. **F7** or the renderer button switches renderers. New scenes and voxel models use soft shadows. The SDL host uses OpenGL for both modes so compute output is directly available as a UI texture. If support is missing or rendering fails, the existing software fallback takes over and is shown in the interface. The renderer and host require no new NuGet packages.

## Data and pipeline

The CPU retains original voxel sources, file revisions, scene instances, and cache/occupancy data. It manages memory slots and generates rendering commands. The GPU path does not generate rotated or cropped voxel copies, CPU sprites, shadow images, or CPU output images.

Assets with `CustomColors(Voxels).Smoothing = true` run entirely through GPU compute. `ResidentSmoothRaster.glsl` evaluates the Scale3Smooth rules directly from the original voxels, including color majorities at corners of empty source cells. No voxel buffer enlarged by a factor of 27 is created. Sprite tiles at triple resolution remain temporarily on the GPU. `ResidentSmoothReduce.glsl` reduces them with the 5-of-9 occupancy rule and averages depth and normals; `ResidentSmoothBlur.glsl` filters only normals with `1 2 1 / 2 4 2 / 1 2 1` and writes directly to the sprite atlas. Both material layers remain separate. A one-pixel border prevents tile seams. Tiles with at most 512×512 output pixels limit temporary memory to around 41 MiB regardless of total sprite size. Cached sprites retain palette slots, which are resolved per instance during composition. Shadows and light occlusion use the original voxel information. The GPU renderer no longer loads a CPU sprite builder.

Each covered smoothing subpixel retains its original material donor in the existing temporary pixel record. Downscaling selects the contributing donor nearest the position reconstructed from the averaged depth, with ties resolved in fixed subpixel order. The palette index and position bits both come from that donor; they are never averaged or replaced by an unrelated occupied neighbour. Upscaling, downscaling and normal filtering remain separate for each sprite.

1. A new or changed source is uploaded with **one byte per voxel**. Large sparse sources use 64³ bricks. Only occupied bricks carry voxel payload, and empty bricks share an implicit zero entry. The GPU rasterizes the bricks into the same depth-tested sprite and samples across brick boundaries during smoothing. Unchanged sources are identified by reference and revision. The CPU derives bounds and the brick address table from the original source.
2. On a cache miss, the GPU generates the sprite entry for the asset, quarter turn, and camera. Rotation, cropping, pattern rasterization, depth, normals, and position bits are computed there. Shadows use a separate atlas with keys for asset, rotation, light, and projection phase.
3. The host supplies 64 bytes per instance for position, ID, atlas allocation, two custom color defaults, and material layers, plus small camera/light/pattern commands. Two shared compute dispatches compose opaque sprites; transparent instances add two separate image dispatches. Another dispatch composes cached opaque shadows. The dispatch count does not grow with instance count. GPU work still depends on the number and image area of instances.
   Composition groups instance commands by sprite/shadow dimensions and material layer. A small uploaded table maps workgroups to the original command indices, so small assets do not inherit the largest image's work area and equal-depth winners keep their draw order. The command table is reused for unchanged frames. Each phase still uses one dispatch, including scenes that exceed the single-axis workgroup limit. Shadow rasterization visits only the occupied source bounds. The scene host keeps pattern uploads, sprite/shadow cache misses, composition and final shading within one graphics-context scope. Only the finished texture is handed back to SDL, with fences ordering shared access.
4. The GPU computes projection, final surface values, lighting, the six debug views, ground shadows, grids, selection frames, the cursor, and voxel tool previews. It writes the result directly to the texture shared with SDL.
5. Mouse interaction reads only a **32-byte pixel record** containing color, depth, normal, world position, and instance ID. Repeated queries for the same point in the same frame use the cache.

Temporary reference items in the voxel editor use the same raw voxel and sprite path. `StoreReferenceLayer` keeps rendered RGB and depth for each visible reference exclusively in GPU memory; `CompositeReferences` blends these layers by depth with alpha 25/50/100%. Alpha 0 skips the layer. Editable voxels are rendered last so their depth, normal, and picking data are preserved. Tool previews and the cursor remain visible. Reference passes use binding 12 of the shared shader interface while preview bounds are not needed there; this keeps the interface within 16 storage blocks. There are no image or metadata readbacks or GPU buffer copies. The `--voxel-reference-checks` SDL check tests the normal path without validation readbacks and separately checks software/GPU image equality.

The voxel cache is limited to 256 sources and 128 MiB, the sprite atlas to 512 MiB, and the shadow atlas to 256 MiB. The voxel budget also accommodates 128³ sources and their floor cuts in the binary 32/8 comparison set. Each atlas reserves its fixed budget on the first entry and manages physical pages of 64 pixels each. The CPU allocates and frees pages; only address tables are sent to the GPU as control data. Compaction rearranges virtual addresses and queued commands while image data stays unchanged in its GPU memory locations. Neither atlas growth nor compaction copies image buffers. The two page tables together require 8 MiB. A frame whose active data exceeds the budget triggers the existing software fallback.

`Queue` checks the projected bounding box before sprite generation. Large visible sprites receive only a section aligned to 64 pixels around the image area; the section is part of the cache key. Rasterization also skips pattern pixels outside this section. Image composition and picking use the original projection origin and unchanged instance IDs. Visible sprite commands are packed before shadow-only commands; the two image dispatches contain only visible instances and are bounded by image size. Shadows outside the camera image are preserved. High zoom levels therefore do not require atlas space for fully invisible objects or off-screen sprite areas.

An asset occupies only the material layers it needs in the sprite atlas: opaque, transparent, or both. Without smoothing, rasterization stores unchanged color bytes, including the transparency flag; with smoothing, it stores RGB values averaged on the GPU. The checkerboard mask is applied only in the transparent image dispatches: they accept pixels with `(u+v) % 2 == 0` and test them against opaque depth. This preserves opaque surfaces of the same object behind transparent surfaces. Custom indices 126/127 are resolved with the defaults supplied per instance. Shadow rasterization skips transparent voxels entirely.

The shadow grid stays aligned with the world. `GetShadowLayout` returns the size, 2D offset, and a shadow origin separate from the view origin. Its anchor lies on whole light periods near the scene so even large world coordinates do not overflow 16-bit shadow depth. Panning preserves shadow phases and atlas entries. Projection onto the ground plane uses a fixed half-voxel rounding rule; the GPU path computes it exactly with integers so shadow edges do not switch pixels while panning.

Compute and SDL have shared WGL contexts. GPU fences order SDL reads and compute writes in both directions; no complete image is synchronized to the CPU. The host uses the native OpenGL texture ID from [SDL_GetTextureProperties](https://wiki.libsdl.org/SDL3/SDL_GetTextureProperties) and submits pending SDL drawing commands through [SDL_FlushRenderer](https://wiki.libsdl.org/SDL3/SDL_FlushRenderer).

In GPU mode, thumbnails are also generated on the GPU: determine occupied bounds, render isometrically from above, apply lighting, fit to 128×128, and write to the cached UI texture. Displaying completed thumbnails remains the UI's responsibility. Changes to voxel revisions or files invalidate the corresponding thumbnail entry.

`.venv` previews use `RenderThumbnail`: a compute shader directly samples the sprite atlases of linked instances for the small UI texture. No complete scene image or shadow/picking image buffers are allocated or read back. Positions and rotations are respected; changes to scene and asset files refresh the preview cache.

## Renderer API

`mGpuResidentRenderer.tRenderer` owns the native path:

```csharp
using var Renderer = new mGpuResidentRenderer.tRenderer(aShareCurrent: true);
var Asset = Renderer.GetAsset(Voxels, Revision);
Renderer.Begin(Camera, Light, FrameSize, ShadowSize, ShadowOffset);
Renderer.Queue(Asset, Rotation, CubeMinimum, InstanceId);
Renderer.Render(OpenGlTextureId, DebugMode, false, V3(), 0, false);
var Pixel = Renderer.ReadPixel(MousePosition);
```

For scenes, `Layout.Origin` from `GetShadowLayout(Bounds.Min, Bounds.Max, Light, SceneCenter)` is passed to `Begin` as the optional sixth argument. `Queue` continues to receive positions relative to the view. In the software renderer, the same origin is stored in `tShadow.Origin`.

The optional fifth argument of `Queue` is `tCustomColors`. It overrides both asset defaults for a single instance and is passed as a control parameter. With smoothing, the defaults are part of the sprite cache key so GPU RGB averaging uses the correct instance colors. Without smoothing, recoloring reuses the sprite entry. Shadow entries are preserved in both cases. The editor saves these optional instance values in `.venv`; scene previews use the same values.

The optional seventh argument is `tShadowMode` (`Off`, `Hard`, `Soft`), with `Hard` as the default. In the software renderer, the mode is stored in `tShadow.Mode`; `CreateShadow` accepts it as an optional third argument. `Hard` retains the previous single sample. `Soft` averages nine binary depth comparisons at ±1 voxel in the tangent plane of the actual receiver normal. Each sample gets its own projected position and depth; the normal bias is preserved. Partial occlusion blends the existing light and shadow brightness. Ground shadows use this average too. Switching between Hard and Soft changes neither the shadow map nor atlas entries.

The editor also offers **Zoom: Pixel / Voxel**. Voxel mode uses `_SetScale(N)` for projection and 2D normal/depth patterns; even factors have pattern centers at half-voxel precision. The native renderer uses these patterns and the scaled camera in its existing sprite atlas. Voxel sources are neither enlarged nor uploaded again for this. Picking continues to return original voxel coordinates, and the shadow map stays in world coordinates. Pixel and voxel scaling are not combined.

The host must first activate the SDL OpenGL context and submit pending UI drawing commands. Initialization, rendering, and disposal run on the same thread. In production, the OpenGL layer blocks all buffer and texture readbacks except the 32-byte pixel record, as well as all buffer copies. `ReadbackForValidation`, `ReadTextureForValidation`, and `ReadLightMapForValidation` have explicitly separated test entry points; the normal editor path does not call them.

`Statistics` counts voxel and command uploads, pixel and metadata readbacks, explicit image readbacks, atlas creations, batch dispatches, and per-frame sprite/shadow workgroup invocations. This makes accidental image transfers or cache recreation detectable.

## Checks and measurements

The editor's **Diagnostics → Show frame timings** lists CPU timings for the last and slowest of the latest 180 frames. The frame total includes the 60 FPS limiter wait, input, editor and UI work, and SDL drawing and presentation. Viewport phases and build timings are nested. **GPU timings** adds asynchronously collected viewport timestamps for queued builds, composition, shading, and postprocessing. GPU samples are labeled with their originating CPU frame number. F12 reports include the recent CPU samples, cache activity, camera centers, and any completed GPU samples. Profiling never waits for a query result or reads a rendered image.

Strict **3xShrink** leaves every originally empty source cell empty; **3xExpand** preserves all subvoxels of originally occupied cells. Three-axis diagonal half-space/slab rules clip complete layers to preserve planarity, with stronger shrink/expansion. `ResidentStrictSmoothing.glsl` reads the same 60 control patterns supplied by `mStrictSmoothing`. Each asset is smoothed independently.

Assets store **Off / 3xShrink / 2xShrink / 3xStay / 2xExpand / 3xExpand**. The mode is a control uniform and part of the sprite cache key. Virtual source sampling uses the corresponding 2x/3x lattice; expansion includes an empty halo outside occupied bounds. Reduction uses the matching 2x2/3x3 strict majority. At an unchanged voxel revision, switching modes reuses original voxel uploads; all intermediate data stays on the GPU. `--smoothing-checks` compares every mode with software across orientations, patterns, material layers, zooms, picking, shadows, and tiled scratch storage, with separate transfer assertions before validation readbacks. `--smoothing-tile-checks` runs the small-tile and transfer-policy checks separately.

```powershell
dotnet build VoxelRenderer.Gpu.Tests/VoxelRenderer.Gpu.Tests.csproj --disable-build-servers -m:1
dotnet Target/VoxelRenderer.Gpu.Tests.dll
dotnet Target/VoxelRenderer.Gpu.Tests.dll --benchmark

dotnet build VoxelEditor.UI.Tests/VoxelEditor.UI.Tests.csproj --disable-build-servers -m:1
dotnet Target/VoxelEditor.UI.Tests.dll
dotnet Target/VoxelEditor.UI.Tests.dll --resident-benchmark --screenshots
```

Tests use the actual graphics driver and invisible windows. GPU/CPU comparisons check the camera, pattern scaling, all rotations and debug views, transparency, occupied even/odd bounds, the six principal light directions, negative positions, shadow phases, picking, source changes, and cache eviction.

SDL tests check editor interaction, including files, tabs, drag-and-drop, copying, rotation, and undo/redo. Separate checks run without image readbacks and verify empty CPU image buffers, three composition dispatches for 256 instances, stable atlas entries, and exactly 32 bytes for a pixel query. Thumbnail checks run with both CPU and GPU generation. Full test image readbacks are requested explicitly and counted separately.

The editor benchmark opens the existing `Assets/32/Haus_Beispiel.venv` read-only. It measures 40 GPU frames after twelve warm-up frames and twelve software frames after four warm-up frames, without VSync. Both use the same scene, camera, window size, and internal image size. The GPU value includes the UI, presentation, and a final pixel query that waits for GPU work to finish. The additional value without a final query measures only submission/presentation time.

Example measurement on an RTX 4070: 290 instances, a 1600×1000 window, and an internal image of 3269×4096: GPU median about 5.4 ms. On a Ryzen 5 7600X, the warmed-up software path takes about 68 ms with parallel tiles and about 336 ms in the serial comparison; `--software-benchmark` measures these two paths separately. The measured GPU path read back **0 bytes of complete images**. Values depend on the scene, image size, cache state, and graphics driver.
