[CmdletBinding()]
param(
	[ValidateSet('Install', 'Uninstall', 'Status')][string]$Action = 'Install',
	[string]$PackageDirectory,
	# Tests use a private registry prefix, never Explorer's registrations.
	[string]$RegistryPrefix = 'Software',
	[string]$InstallDirectory = (Join-Path $env:LOCALAPPDATA 'VoxelGames\ExplorerPlugin')
)
$ErrorActionPreference = 'Stop'
if (-not $PackageDirectory) { $PackageDirectory = $PSScriptRoot }
if (-not [Environment]::Is64BitProcess) { throw 'Use 64-bit PowerShell.' }
$classes = "$RegistryPrefix\Classes"
$statePath = "$RegistryPrefix\VoxelGames\ExplorerPlugin"
$previewList = "$RegistryPrefix\Microsoft\Windows\CurrentVersion\PreviewHandlers"
$ids = @('{74F6F0A1-9927-47D7-944D-59CB8A8F8461}', '{74F6F0A2-9927-47D7-944D-59CB8A8F8461}', '{74F6F0A5-9927-47D7-944D-59CB8A8F8461}')
$thumbnail = '{E357FCCD-A995-4576-B01F-234630154E96}'
$preview = '{8895B1C6-B41F-4C1C-A562-0D564250836F}'
$user = [Microsoft.Win32.Registry]::CurrentUser

function Read-State {
	$key = $user.OpenSubKey($statePath)
	if ($null -eq $key) { return $null }
	try {
		$value = $key.GetValue('State')
		if ($value) { return $value | ConvertFrom-Json }
		return $null
	} finally { $key.Dispose() }
}
function Read-Value([string]$Path, [string]$Name) {
	$key = $user.OpenSubKey($Path)
	if ($null -eq $key) { return @{ Exists = $false; Value = $null; Kind = 'String' } }
	try {
		$exists = $key.GetValueNames() -contains $Name
		return @{ Exists = $exists; Value = $key.GetValue($Name, $null, 'DoNotExpandEnvironmentNames'); Kind = $(if ($exists) { $key.GetValueKind($Name).ToString() } else { 'String' }) }
	} finally { $key.Dispose() }
}
function Write-Value([string]$Path, [string]$Name, $Value, [string]$Kind = 'String') {
	$key = $user.CreateSubKey($Path)
	try { $key.SetValue($Name, $Value, [Microsoft.Win32.RegistryValueKind]::$Kind) }
	finally { $key.Dispose() }
}
function Notify-Shell {
	if ($RegistryPrefix -ne 'Software') { return }
	if (-not ('VoxelExplorer.ShellNotify' -as [type])) {
		Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
namespace VoxelExplorer {
 public static class ShellNotify {
  [DllImport("shell32.dll")] public static extern void SHChangeNotify(uint eventId, uint flags, IntPtr item1, IntPtr item2);
 }
}
'@
	}
	[VoxelExplorer.ShellNotify]::SHChangeNotify(0x08000000, 0, [IntPtr]::Zero, [IntPtr]::Zero)
}
$state = Read-State
if ($Action -eq 'Status') {
	if ($state) { Write-Output "Installed: $($state.Directory)" } else { Write-Output 'Not installed.' }
	return
}
if ($Action -eq 'Uninstall') {
	if (-not $state) { Write-Output 'Not installed.'; return }
	foreach ($entry in $state.Backup) {
		$current = Read-Value $entry.Path $entry.Name
		# A subsequent installation by another application takes precedence.
		if ($current.Value -ne $entry.Installed) { continue }
		if ($entry.Exists) { Write-Value $entry.Path $entry.Name $entry.Value $entry.Kind }
		else {
			$key = $user.OpenSubKey($entry.Path, $true)
			if ($key) { try { $key.DeleteValue($entry.Name, $false) } finally { $key.Dispose() } }
		}
	}
	$removeIds = $ids
	if ($state.PSObject.Properties.Name -contains 'ClassIds') { $removeIds = @($state.ClassIds) }
	foreach ($id in $removeIds) { $user.DeleteSubKeyTree("$classes\CLSID\$id", $false) }
	foreach ($appId in $state.AppIds) { $user.DeleteSubKeyTree("$classes\AppID\$appId", $false) }
	$user.DeleteSubKeyTree($statePath, $false)
	Notify-Shell
	Write-Output 'Explorer plugin unregistered. Previous preview handlers restored. Installed files retained until no longer in use.'
	return
}
$package = [IO.Path]::GetFullPath($PackageDirectory)
$packageFiles = @('VoxelExplorer.dll', 'VoxelExplorer.Render.exe', 'VoxelExplorer.Render.dll',
	'VoxelExplorer.Render.runtimeconfig.json', 'VoxelExplorer.Render.deps.json', 'VoxelEditor.dll',
	'VoxelRenderer.dll', 'VoxelRenderer.HotReload.dll', 'Patterns4_6x9.txt', 'Register.ps1', 'README.md')
foreach ($file in $packageFiles) {
	if (-not (Test-Path -LiteralPath (Join-Path $package $file) -PathType Leaf)) { throw "Missing $file. Run VoxelExplorer\Build.ps1 first." }
}
# Explorer caches preview COM objects across selections and pane toggles. Tie
# their identity to the complete render package, including the managed worker.
$hashes = @($packageFiles | Where-Object { $_ -notin @('README.md', 'Register.ps1') } | ForEach-Object {
	(Get-FileHash -LiteralPath (Join-Path $package $_) -Algorithm SHA256).Hash
})
$sha = [Security.Cryptography.SHA256]::Create()
try { $fingerprint = [BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes(($hashes -join ':')))).Replace('-', '').Substring(0, 12) }
finally { $sha.Dispose() }
$ids[2] = '{74F6F0A5-9927-47D7-944D-' + $fingerprint + '}'
$classIds = @($ids)
if ($state) {
	if ($state.PSObject.Properties.Name -contains 'ClassIds') { $classIds += @($state.ClassIds) }
	else { $classIds += '{74F6F0A5-9927-47D7-944D-59CB8A8F8461}' }
}
$classIds = @($classIds | Select-Object -Unique)
# Each update gets a new folder, so an already loaded DLL never needs replacing.
$destination = Join-Path ([IO.Path]::GetFullPath($InstallDirectory)) ([Guid]::NewGuid().ToString('N'))
$appId = '{' + [Guid]::NewGuid().ToString().ToUpperInvariant() + '}'
$appIds = @($appId)
if ($state -and $state.PSObject.Properties.Name -contains 'AppIds') { $appIds += @($state.AppIds) }
New-Item -ItemType Directory -Path $destination -Force | Out-Null
foreach ($file in $packageFiles) { Copy-Item -LiteralPath (Join-Path $package $file) -Destination $destination }
$backup = @()
if ($state) { $backup = @($state.Backup) }
function Set-Tracked([string]$Path, [string]$Name, [string]$Value) {
	$previous = Read-Value $Path $Name
	$existing = @($script:backup | Where-Object { $_.Path -eq $Path -and $_.Name -eq $Name })
	if ($existing.Count -eq 0) {
		$script:backup += @{ Path = $Path; Name = $Name; Exists = $previous.Exists; Value = $previous.Value; Kind = $previous.Kind; Installed = $Value }
	} else { $existing[0].Installed = $Value }
	Write-Value $Path $Name $Value
}
# Save restoration data before changing shared shell-extension values.
foreach ($extension in @('.van', '.vgrp', '.venv')) {
	$thumbId = if ($extension -eq '.van') { $ids[0] } else { $ids[1] }
	foreach ($association in @("$classes\$extension", "$classes\SystemFileAssociations\$extension")) {
		foreach ($handler in @(@($thumbnail, $thumbId), @($preview, $ids[2]))) {
			$path = "$association\shellex\$($handler[0])"
			if (@($backup | Where-Object { $_.Path -eq $path -and $_.Name -eq '' }).Count -eq 0) {
				$value = Read-Value $path ''
				$backup += @{ Path = $path; Name = ''; Exists = $value.Exists; Value = $value.Value; Kind = $value.Kind; Installed = $handler[1] }
			}
		}
	}
}
if (@($backup | Where-Object { $_.Path -eq $previewList -and $_.Name -eq $ids[2] }).Count -eq 0) {
	$value = Read-Value $previewList $ids[2]
	$backup += @{ Path = $previewList; Name = $ids[2]; Exists = $value.Exists; Value = $value.Value; Kind = $value.Kind; Installed = 'VoxelGames Preview' }
}
Write-Value $statePath 'State' (@{ Directory = $destination; Backup = @($backup); AppIds = @($appIds); ClassIds = @($classIds); PreviewClassId = $ids[2] } | ConvertTo-Json -Depth 6)
for ($i = 0; $i -lt $ids.Count; $i++) {
	$key = "$classes\CLSID\$($ids[$i])"
	Write-Value $key '' 'VoxelGames Explorer Preview'
	Write-Value "$key\InprocServer32" '' (Join-Path $destination 'VoxelExplorer.dll')
	Write-Value "$key\InprocServer32" 'ThreadingModel' 'Apartment'
}
# Scenes require the source directory to resolve stable asset IDs. Their tiny
# native thumbnail bridge uses file initialization; model thumbnails use streams.
Write-Value "$classes\CLSID\$($ids[1])" 'DisableProcessIsolation' 1 'DWord'
Write-Value "$classes\AppID\$appId" 'DllSurrogate' 'prevhost.exe'
Write-Value "$classes\CLSID\$($ids[2])" 'AppID' $appId
foreach ($extension in @('.van', '.vgrp', '.venv')) {
	$thumbId = if ($extension -eq '.van') { $ids[0] } else { $ids[1] }
	foreach ($association in @("$classes\$extension", "$classes\SystemFileAssociations\$extension")) {
		Set-Tracked "$association\shellex\$thumbnail" '' $thumbId
		Set-Tracked "$association\shellex\$preview" '' $ids[2]
	}
}
Set-Tracked $previewList $ids[2] 'VoxelGames Preview'
Write-Value $statePath 'State' (@{ Directory = $destination; Backup = @($backup); AppIds = @($appIds); ClassIds = @($classIds); PreviewClassId = $ids[2] } | ConvertTo-Json -Depth 6)
Notify-Shell
Write-Output "Installed for this user: $destination"
Write-Output 'Enable the Explorer preview pane with Alt+P and select a .van, .vgrp or .venv file.'
