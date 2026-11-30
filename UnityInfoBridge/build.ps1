param(
    [ValidateSet('Release_BepInEx5_Mono','Release_BepInEx_Mono','Release_BepInEx_IL2CPP',
        'Release_MelonLoader_Mono','Release_MelonLoader_MonoModern','Release_MelonLoader_IL2CPP')]
    [string[]]$Configurations = @(
        'Release_BepInEx5_Mono','Release_BepInEx_Mono','Release_BepInEx_IL2CPP',
        'Release_MelonLoader_Mono','Release_MelonLoader_MonoModern','Release_MelonLoader_IL2CPP'
    ),
    [string]$ReferenceRoot = (Join-Path $PSScriptRoot 'includes'),
    [string]$MonoAssemblies,
    [string]$BepInExInteropAssemblies,
    [string]$MelonLoaderInteropAssemblies,
    [string]$DotNet = 'dotnet',
    [string]$NuGetSource,
    [switch]$Package
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$repo = Split-Path $PSScriptRoot -Parent
$version = (Get-Content (Join-Path $repo 'version.txt') -Raw).Trim()
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Expected X.Y.Z in version.txt.' }
$srcProject = Join-Path $PSScriptRoot 'src/UnityInfoBridge.csproj'
foreach ($config in $Configurations) {
    $variant = $config.Substring('Release_'.Length)
    $assembly = 'UnityInfoBridge.' + $variant.Replace('_','.')
    $unity = switch ($config) {
        'Release_BepInEx_IL2CPP' { $BepInExInteropAssemblies }
        'Release_MelonLoader_IL2CPP' { $MelonLoaderInteropAssemblies }
        default { $MonoAssemblies }
    }
    $buildArgs = @('build', $srcProject, '-c', $config, '-m:1', "-p:ReferenceRoot=$([IO.Path]::GetFullPath($ReferenceRoot))")
    if ($unity) { $buildArgs += "-p:UnityReferences=$((Resolve-Path -LiteralPath $unity).Path)" }
    if ($NuGetSource) { $buildArgs += @('--source', $NuGetSource, '-p:NuGetAudit=false') }
    & $DotNet @buildArgs
    if ($LASTEXITCODE -ne 0) { throw "Build failed for $config." }
    $outputDir = Join-Path $PSScriptRoot "Release/$assembly"
    $main = Join-Path $outputDir "$assembly.dll"
    $json = Join-Path $outputDir 'Newtonsoft.Json.dll'
    $license = Join-Path $outputDir 'Newtonsoft.Json.LICENSE.md'
    foreach ($path in @($main, $json, $license)) {
        if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing build output: $path" }
    }
    if ($Package) {
        $stage = Join-Path $outputDir ('package-' + [guid]::NewGuid().ToString('N'))
        $pluginPath = if ($config.StartsWith('Release_MelonLoader_')) { 'Mods' } else { 'BepInEx/plugins/UnityInfoBridge' }
        $plugin = (New-Item -ItemType Directory -Path (Join-Path $stage $pluginPath) -Force).FullName
        Copy-Item -LiteralPath $main -Destination (Join-Path $plugin 'UnityInfoBridge.dll')
        Copy-Item -LiteralPath $json,$license -Destination $plugin
        $deps = Join-Path $outputDir "$assembly.deps.json"
        if (Test-Path -LiteralPath $deps -PathType Leaf) {
            Copy-Item -LiteralPath $deps -Destination (Join-Path $plugin 'UnityInfoBridge.deps.json')
        }
        Copy-Item -LiteralPath (Join-Path $repo 'LICENSE') -Destination $stage
        $zip = Join-Path $PSScriptRoot ('Release/UnityInfoBridge_v{0}_{1}.zip' -f $version,$variant)
        Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip -Force
    }
}
