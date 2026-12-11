[CmdletBinding()]
param(
	[string]$OutputDirectory,
	[switch]$SkipManaged,
	[switch]$Tests
)
$ErrorActionPreference = 'Stop'
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $PSScriptRoot '..\Target\ExplorerPlugin' }
if (-not [Environment]::Is64BitProcess -or $env:PROCESSOR_ARCHITECTURE -ne 'AMD64') {
	throw 'Build from 64-bit PowerShell on x64 Windows.'
}
$output = [IO.Path]::GetFullPath($OutputDirectory)
New-Item -ItemType Directory -Path $output -Force | Out-Null
$build = Join-Path $output 'build'
New-Item -ItemType Directory -Path $build -Force | Out-Null
if (-not $SkipManaged) {
	& dotnet publish (Join-Path $PSScriptRoot '..\VoxelExplorer.Render\VoxelExplorer.Render.csproj') `
		-c Release --no-self-contained -o $output "-p:OutputPath=$build\managed\" --disable-build-servers -m:1
	if ($LASTEXITCODE -ne 0) { throw 'Render worker build failed.' }
}
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
if (-not (Test-Path -LiteralPath $vswhere)) { throw 'Install Visual Studio C++ Build Tools with the Windows SDK.' }
$visualStudio = & $vswhere -latest -prerelease -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (-not $visualStudio) { throw 'Visual Studio C++ compiler not found.' }
$msvc = Get-ChildItem -LiteralPath (Join-Path $visualStudio 'VC\Tools\MSVC') -Directory | Sort-Object Name -Descending | Select-Object -First 1
$sdkRoot = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10'
$sdk = Get-ChildItem -LiteralPath (Join-Path $sdkRoot 'Include') -Directory | Where-Object { Test-Path -LiteralPath (Join-Path $_.FullName 'um\Windows.h') } | Sort-Object Name -Descending | Select-Object -First 1
if (-not $sdk) { throw 'Windows SDK headers not found.' }
$compiler = Join-Path $msvc.FullName 'bin\Hostx64\x64\cl.exe'
$common = @('/nologo', '/std:c++17', '/EHsc', '/O2', '/MT', '/W4', '/WX', '/utf-8', '/DUNICODE', '/D_UNICODE',
	"/I$($msvc.FullName)\include", "/I$($sdk.FullName)\ucrt", "/I$($sdk.FullName)\shared", "/I$($sdk.FullName)\um", "/I$($sdk.FullName)\winrt")
$libs = @("/LIBPATH:$($msvc.FullName)\lib\x64", "/LIBPATH:$sdkRoot\Lib\$($sdk.Name)\ucrt\x64", "/LIBPATH:$sdkRoot\Lib\$($sdk.Name)\um\x64",
	'ole32.lib', 'user32.lib', 'gdi32.lib', 'shlwapi.lib', 'shell32.lib', 'advapi32.lib', 'uuid.lib')
& $compiler @common /LD (Join-Path $PSScriptRoot 'Handlers.cpp') "/Fo$build\Handlers.obj" "/Fe$output\VoxelExplorer.dll" /link "/DEF:$PSScriptRoot\Exports.def" @libs
if ($LASTEXITCODE -ne 0) { throw 'Native shell DLL build failed.' }
if ($Tests) {
	& $compiler @common (Join-Path $PSScriptRoot 'HandlerTests.cpp') "/Fo$build\HandlerTests.obj" "/Fe$output\VoxelExplorer.NativeTests.exe" /link @libs
	if ($LASTEXITCODE -ne 0) { throw 'Native test build failed.' }
}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Register.ps1'), (Join-Path $PSScriptRoot 'README.md') -Destination $output -Force
$packageFiles = @('VoxelExplorer.dll', 'VoxelExplorer.Render.exe', 'VoxelExplorer.Render.dll',
	'VoxelExplorer.Render.runtimeconfig.json', 'VoxelExplorer.Render.deps.json', 'VoxelEditor.dll',
	'VoxelRenderer.dll', 'VoxelRenderer.HotReload.dll', 'Patterns4_6x9.txt', 'Register.ps1', 'README.md')
Compress-Archive -LiteralPath @($packageFiles | ForEach-Object { Join-Path $output $_ }) -DestinationPath (Join-Path $output 'VoxelExplorer-x64.zip') -Force
Write-Host "Explorer plugin built: $output"
