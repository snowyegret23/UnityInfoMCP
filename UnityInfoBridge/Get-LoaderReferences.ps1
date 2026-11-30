param([string]$ReferenceRoot = (Join-Path $PSScriptRoot 'includes'))
$ErrorActionPreference = 'Stop'
$base = 'https://builds.bepinex.dev/projects/bepinex_be/793'
$packs = @(
    @{
        Name='BepInEx 5.4.23.6'
        Url='https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.6/BepInEx_win_x64_5.4.23.6.zip'
        Sha='6C57A714A892EFB4E9E1FEF63D608A3391F30EC984031C465404E4EE381A0755'
        Files=@{ 'BepInEx/core'='bepinex5/mono' }
    },
    @{
        Name='BepInEx 6 BE #793 Mono'
        Url="$base/BepInEx-Unity.Mono-win-x64-6.0.0-be.793%2Bdbc82f0.zip"
        Sha='22D06F2D74B5ED6949B8D591406BC91B4A3CF0D8C347D548316ECE0095E08B43'
        Files=@{ 'BepInEx/core'='bepinex/mono' }
    },
    @{
        Name='BepInEx 6 BE #793 IL2CPP'
        Url="$base/BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.793%2Bdbc82f0.zip"
        Sha='5B63D7D0E92A2448CCD13B738FF95FF1CC1026C6D718555D4DF8E6C824953AC4'
        Files=@{ 'BepInEx/core'='bepinex/il2cpp' }
    },
    @{
        Name='MelonLoader 0.7.3'
        Url='https://github.com/LavaGang/MelonLoader/releases/download/v0.7.3/MelonLoader.x64.zip'
        Sha='5B2B2F3D1CD42B59EC886C5BDC2663EDAE87A0097A4F4A8F58C0965A99DDA416'
        Files=@{ 'MelonLoader/net35'='melonloader/mono'; 'MelonLoader/net472'='melonloader/mono-modern'; 'MelonLoader/net6'='melonloader/il2cpp' }
    }
)
$expected = @{
    'bepinex5/mono'=@('BepInEx')
    'bepinex/mono'=@('BepInEx.Core','BepInEx.Unity.Common','BepInEx.Unity.Mono')
    'bepinex/il2cpp'=@('BepInEx.Core','BepInEx.Unity.Common','BepInEx.Unity.IL2CPP','Il2CppInterop.Common','Il2CppInterop.Runtime')
    'melonloader/mono'=@('MelonLoader')
    'melonloader/mono-modern'=@('MelonLoader')
    'melonloader/il2cpp'=@('MelonLoader','Il2CppInterop.Common','Il2CppInterop.Runtime')
}
$root = [IO.Path]::GetFullPath($ReferenceRoot)
Add-Type -AssemblyName System.IO.Compression.FileSystem
foreach ($pack in $packs) {
    $tempZip = Join-Path ([IO.Path]::GetTempPath()) ('unity-info-loader-' + [guid]::NewGuid().ToString('N') + '.zip')
    try {
        Invoke-WebRequest -Uri $pack.Url -OutFile $tempZip -TimeoutSec 90
        if ((Get-FileHash -LiteralPath $tempZip -Algorithm SHA256).Hash -ne $pack.Sha) { throw "Checksum mismatch: $($pack.Name)" }
        $archive = [IO.Compression.ZipFile]::OpenRead($tempZip)
        try {
            foreach ($source in $pack.Files.Keys) {
                $target = $pack.Files[$source]
                foreach ($name in $expected[$target]) {
                    $entry = $archive.GetEntry("$source/$name.dll")
                    if ($null -eq $entry) { throw "Missing $source/$name.dll in $($pack.Name)." }
                    $folder = Join-Path $root $target
                    New-Item -ItemType Directory -Force -Path $folder | Out-Null
                    [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, (Join-Path $folder "$name.dll"), $true)
                }
            }
        } finally { $archive.Dispose() }
        Write-Host "Prepared $($pack.Name)."
    } finally {
        if (Test-Path -LiteralPath $tempZip -PathType Leaf) { Remove-Item -LiteralPath $tempZip }
    }
}
