# Windows Explorer preview

Native x64 Windows shell extension for VoxelGames: thumbnails and the **Alt+P**
preview pane for `.van`, `.vgrp` and `.venv`. Models and animations show their
first frame; scene Collection instances show the saved frame. Previews use the
actual software renderer, with smoothing, materials, grid transforms, group
colors and scene yaw. Finished pixels and depth outlines are enlarged with
nearest-neighbour sampling; the voxel projection remains at its native scale.
Lighting is a fixed directional preview light; editor
overlays, ground shadows and scene point lights are omitted.

Build with the .NET 11 SDK and Visual Studio C++ Build Tools (including the
Windows SDK), from 64-bit PowerShell:

```powershell
.\VoxelExplorer\Build.ps1 -Tests
.\Target\ExplorerPlugin\Register.ps1 -Action Install
```

Installation needs no administrator rights. It copies the package into a new
versioned folder under `%LOCALAPPDATA%\VoxelGames\ExplorerPlugin`, registers only
the current user's preview/thumbnail providers, and notifies Explorer. It leaves
file-opening associations and running editors unchanged. Updating uses another
folder, so loaded DLLs can stay in use. The package requires the x64 .NET 11
runtime. ARM64 and 32-bit Explorer hosts are not supported.

If PowerShell blocks unsigned scripts, invoke the command with
`powershell -NoProfile -ExecutionPolicy Bypass -File .\VoxelExplorer\Build.ps1`.
The execution-policy override applies only to that process. Use the same form
with `Register.ps1` when needed.

The build also creates `Target\ExplorerPlugin\VoxelExplorer-x64.zip` with only
the installation files. Extract it and run `Register.ps1` on another x64 Windows
machine with the .NET 11 runtime installed.

In Explorer, select **large icons** for thumbnails and **Alt+P** for the preview
pane. If Windows is configured to show only icons, enable thumbnails under Folder
Options. An existing cached thumbnail may remain until the file changes or the
Windows thumbnail cache is cleared. The plugin does not clear the system cache.
Scenes/groups resolve their asset IDs from files in the same directory, following
the editor's library convention. Keep their referenced `.van`/`.vgrp` files there.

```powershell
.\Target\ExplorerPlugin\Register.ps1 -Action Status
.\Target\ExplorerPlugin\Register.ps1 -Action Uninstall
```

Uninstall restores previous user preview handlers, unless another application
has replaced them since installation. Installed folders are retained because
Explorer may still have their DLL loaded; they can be removed after signing out.

## Implementation and limits

The shell DLL contains native COM/GDI code only. A separate hidden .NET process
loads and renders each file. The preview pane starts asynchronously, keeps
Explorer's keyboard accelerators, resizes without loading the source again, and
terminates its worker when unloaded. Thumbnails use a synchronous shell request.
Each request has a 20-second deadline, a 1.5-GiB process-memory limit and a job
that kills the worker when its owner closes. Inputs are read-only; temporary
files are deleted after completion/cancellation. No GPU path or GPU readback is
used. Images have at most 1024 pixels per edge; scene canvases stay bounded even
when instances are far apart. Files over 64 MiB and animations exceeding 128 MiB
of decoded voxel data are rejected for preview.

Model thumbnails implement `IInitializeWithStream` and retain Windows process
isolation. Scenes/groups need their original directory to resolve assets and
therefore use `IInitializeWithFile`, with `DisableProcessIsolation` for their
native thumbnail bridge. The preview handler supports Windows' low-integrity
`prevhost.exe`; temporary images use
`%USERPROFILE%\AppData\LocalLow\VoxelGames\ExplorerPreview`.
Each installation registers a private preview surrogate, keeping it independent
of other preview handlers. The child window adopts its parent's DPI context.
The renderer still runs in a separate, bounded process. These settings follow
Microsoft's [thumbnail initialization requirements](https://learn.microsoft.com/en-us/windows/win32/shell/building-thumbnail-providers)
and [preview host registration](https://learn.microsoft.com/en-us/windows/win32/shell/preview-handlers).

## Verification

```powershell
dotnet run --project VoxelExplorer.Tests -p:OutputPath=D:\Temp\VoxelExplorerTests\
.\Target\ExplorerPlugin\VoxelExplorer.NativeTests.exe .\Target\ExplorerPlugin\VoxelExplorer.dll .\Assets\32
.\Target\ExplorerPlugin\VoxelExplorer.NativeTests.exe .\Target\ExplorerPlugin\VoxelExplorer.dll .\Assets\32 --low
.\VoxelExplorer\RegistrationTests.ps1 -PackageDirectory .\Target\ExplorerPlugin
```

The managed checks render temporary models, animations, groups and scenes through
the production renderer. The native checks exercise COM activation, stream/file
initialization, thumbnails, malformed files, preview creation/resizing, focus,
cancellation and unload. Registration checks use an isolated test registry tree
and verify install/update/uninstall and restoration of existing handlers.
`--low` drops only the test process to low integrity and checks the same render
path under Explorer's restrictions. `--shell` additionally checks the installed
providers through the Windows shell and activates the actual preview surrogate.
Use a small sample directory with all three formats for these integration runs.
