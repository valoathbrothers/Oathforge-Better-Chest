[CmdletBinding()]
param(
    [string]$Game = "${env:ProgramFiles(x86)}\Steam\steamapps\common\Valheim",
    [string]$Core = "$env:APPDATA\Thunderstore Mod Manager\DataFolder\Valheim\cache\denikson-BepInExPack_Valheim\5.4.2360\BepInExPack_Valheim\BepInEx\core",
    [string]$Csc = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe",
    [string]$Python = 'python',
    [switch]$Test,
    [switch]$CheckMods,
    [switch]$Package
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$managed = (Resolve-Path -LiteralPath "$Game\valheim_Data\Managed").Path
$Core = (Resolve-Path -LiteralPath $Core).Path
$build = [IO.Directory]::CreateDirectory("$PSScriptRoot\build").FullName
$dll = "$build\OathforgeBetterChest.dll"
$refs = @('assembly_valheim', 'assembly_utils', 'UnityEngine', 'UnityEngine.CoreModule', 'netstandard') |
    ForEach-Object { "/r:$managed\$_.dll" }
$refs += @("/r:$Core\BepInEx.dll", "/r:$Core\0Harmony.dll")
$flags = @('/nologo', '/deterministic+', '/optimize+', '/warnaserror+')
& $Csc @flags @refs /target:library "/out:$dll" "$PSScriptRoot\src\Plugin.cs"
if ($LASTEXITCODE) { throw 'Plugin build failed.' }
$packageInfo = Get-Content -LiteralPath "$PSScriptRoot\manifest.json" -Raw -Encoding UTF8 | ConvertFrom-Json
$binary = [Diagnostics.FileVersionInfo]::GetVersionInfo($dll)
$identity = [Reflection.AssemblyName]::GetAssemblyName($dll)
$version = $packageInfo.version_number
if ($identity.Name -cne $packageInfo.name -or $binary.ProductName -cne 'Oathforge Better Chest' -or
    $binary.ProductVersion -cne $version -or $binary.FileVersion -cne "$version.0" -or
    $identity.Version.ToString() -cne "$version.0") {
    throw 'Plugin and package metadata differ.'
}
Write-Output "DLL SHA-256 $((Get-FileHash -LiteralPath $dll).Hash)"

if ($Test -or $CheckMods -or $Package) {
    $obj = [IO.Directory]::CreateDirectory("$PSScriptRoot\obj").FullName
    $runner = "$obj\OfflineChecks.exe"
    $suite = @("$PSScriptRoot\tests\OfflineChecks.cs")
    if ($CheckMods) {
        $suite += @('/define:CHECK_MODS', "$PSScriptRoot\tests\ProfileChecks.cs")
    }
    & $Csc @flags @refs /target:exe "/out:$runner" "/r:$dll" "/r:$Core\Mono.Cecil.dll" @suite
    if ($LASTEXITCODE) { throw 'Offline checks failed to compile.' }
    & $Python -I -B "$PSScriptRoot\tests\mono.py" $managed $Core
    if ($LASTEXITCODE) { throw 'Offline checks failed.' }
}
if ($Package) {
    & $Python -I -B "$PSScriptRoot\package.py"
    if ($LASTEXITCODE) { throw 'Package creation failed.' }
}
