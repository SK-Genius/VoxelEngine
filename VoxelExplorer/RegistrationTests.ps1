[CmdletBinding()]
param([string]$PackageDirectory)
$ErrorActionPreference = 'Stop'
if (-not $PackageDirectory) { $PackageDirectory = Join-Path $PSScriptRoot '..\Target\ExplorerPlugin' }
$prefix = 'Software\VoxelGames\ExplorerRegistrationTests\' + [Guid]::NewGuid().ToString('N')
$install = Join-Path $env:TEMP ('VoxelExplorerRegistration-' + [Guid]::NewGuid().ToString('N'))
$register = Join-Path $PSScriptRoot 'Register.ps1'
$user = [Microsoft.Win32.Registry]::CurrentUser
$handlerPath = "$prefix\Classes\.van\shellex\{E357FCCD-A995-4576-B01F-234630154E96}"
$original = '{11111111-2222-3333-4444-555555555555}'
$key = $user.CreateSubKey($handlerPath)
$key.SetValue('', $original)
$key.Dispose()
function Assert($Condition, $Message) { if (-not $Condition) { throw $Message } }
try {
	& $register -Action Install -PackageDirectory $PackageDirectory -RegistryPrefix $prefix -InstallDirectory $install
	$key = $user.OpenSubKey($handlerPath)
	Assert ($key.GetValue('') -eq '{74F6F0A1-9927-47D7-944D-59CB8A8F8461}') 'Thumbnail registration missing'
	$key.Dispose()
	& $register -Action Install -PackageDirectory $PackageDirectory -RegistryPrefix $prefix -InstallDirectory $install
	# A competing application takes precedence over uninstall restoration.
	$competingPath = "$prefix\Classes\.venv\shellex\{8895B1C6-B41F-4C1C-A562-0D564250836F}"
	$key = $user.CreateSubKey($competingPath)
	$key.SetValue('', 'another-provider')
	$key.Dispose()
	& $register -Action Uninstall -RegistryPrefix $prefix
	$key = $user.OpenSubKey($handlerPath)
	Assert ($key.GetValue('') -eq $original) 'Previous handler not restored after update/uninstall'
	$key.Dispose()
	$key = $user.OpenSubKey($competingPath)
	Assert ($key.GetValue('') -eq 'another-provider') 'Competing provider was overwritten'
	$key.Dispose()
	Assert ($null -eq $user.OpenSubKey("$prefix\Classes\CLSID\{74F6F0A5-9927-47D7-944D-59CB8A8F8461}")) 'Preview COM class remains'
	& $register -Action Uninstall -RegistryPrefix $prefix
	Write-Output 'Explorer registration: install, update, restore, competing provider and repeated uninstall checks passed.'
} finally {
	$user.DeleteSubKeyTree($prefix, $false)
	# This is a newly allocated, dedicated test folder under TEMP.
	$absolute = [IO.Path]::GetFullPath($install)
	$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\') + '\'
	if ($absolute.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase) -and (Test-Path -LiteralPath $absolute)) {
		Remove-Item -LiteralPath $absolute -Recurse -Force
	}
}
