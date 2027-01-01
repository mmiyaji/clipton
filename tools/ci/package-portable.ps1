#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$PublishDirectory,
    [Parameter(Mandatory)][string]$OutputZip,
    [string]$ProjectAssets = (Join-Path $PSScriptRoot '..\..\src\Clipton.WinUI\obj\project.assets.json')
)
$ErrorActionPreference = 'Stop'
$publish = (Resolve-Path -LiteralPath $PublishDirectory).Path
$assets = Get-Content -LiteralPath $ProjectAssets -Raw | ConvertFrom-Json -AsHashtable
$deps = Get-Content -LiteralPath (Join-Path $publish 'Clipton.deps.json') -Raw | ConvertFrom-Json -AsHashtable
$zipPath = [IO.Path]::GetFullPath($OutputZip)
. (Join-Path $PSScriptRoot 'release-version.ps1')
$release = Get-CliptonReleaseMetadata -RepositoryRoot (Join-Path $PSScriptRoot '..\..')
$expectedName = "Clipton-$($release.Version)-win-x64-portable.zip"
if ([IO.Path]::GetFileName($zipPath) -cne $expectedName) { throw "Portable ZIP name must be $expectedName" }
if (!$deps.libraries.Contains("Clipton/$($release.Version)")) { throw 'Published dependency metadata does not match release version.' }
foreach ($binaryName in @('Clipton.exe','Clipton.dll')) {
    $binary = Join-Path $publish $binaryName
    if (!(Test-Path -LiteralPath $binary -PathType Leaf)) { throw "Missing $binaryName" }
    $info = [Diagnostics.FileVersionInfo]::GetVersionInfo($binary)
    if ($info.FileVersion -cne $release.NumericVersion -or $info.ProductVersion -cne $release.NumericVersion) { throw "$binaryName version mismatch" }
}
if ([Reflection.AssemblyName]::GetAssemblyName((Join-Path $publish 'Clipton.dll')).Version.ToString(4) -cne $release.NumericVersion) { throw 'Published assembly version mismatch' }
if (Test-Path -LiteralPath $zipPath) { throw "Refusing to overwrite $zipPath" }
$outputDir = Split-Path -Parent $zipPath
if ($outputDir.Equals($publish,[StringComparison]::OrdinalIgnoreCase) -or $outputDir.StartsWith($publish.TrimEnd('\','/') + [IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)) { throw "Output must be outside the publish directory" }
if (Test-Path -LiteralPath (Join-Path $outputDir 'SHA256SUMS.txt')) { throw "Refusing to overwrite the checksum file" }
New-Item -ItemType Directory -Force $outputDir | Out-Null
$stage = Join-Path $outputDir ('portable-stage-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $stage | Out-Null
# Only package a fresh publish output. Never package an installation or user clipboard data.
foreach ($required in @('Clipton.exe','Clipton.dll','Clipton.pri','THIRD-PARTY-NOTICES.txt')) {
    if (!(Test-Path -LiteralPath (Join-Path $publish $required) -PathType Leaf)) { throw "Missing $required" }
}
foreach ($entry in Get-ChildItem -LiteralPath $publish -Force -Recurse) {
    if (($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw "Unexpected reparse point: $($entry.FullName)" }
    $rel = [IO.Path]::GetRelativePath($publish,$entry.FullName)
    if ($rel -match '(^|[\\/])(settings\.json|snippets\.(dat|json)|history(?:\.dat)?|thumbs|TempPaste|\.env|capture-paused\.pending)([\\/]|$)' -or $rel -match '\.log$') {
        throw "Refusing to package application data: $rel"
    }
    if ($entry.PSIsContainer -or $entry.Extension -eq '.pdb') { continue }
    $target = Join-Path $stage $rel
    New-Item -ItemType Directory -Force (Split-Path -Parent $target) | Out-Null
    Copy-Item -LiteralPath $entry.FullName -Destination $target
}
# Exact runtime versions are read from the published deps and restored assets,
# never inferred from installed SDKs or downloaded from arbitrary locations.
$runtimeIds = @('Microsoft.NETCore.App.Runtime.win-x64','Microsoft.Windows.SDK.NET.Ref')
$packageIds = @('Microsoft.Web.WebView2','Microsoft.Win32.SystemEvents','Microsoft.WindowsAppSDK.Base','Microsoft.WindowsAppSDK.Foundation','Microsoft.WindowsAppSDK.InteractiveExperiences','Microsoft.WindowsAppSDK.Runtime','Microsoft.WindowsAppSDK.WinUI','System.Drawing.Common','System.Security.Cryptography.ProtectedData')
$known = @('Clipton','Clipton.Core','Microsoft.Web.WebView2.Core.Projection') + $runtimeIds + $packageIds
foreach ($key in $deps.libraries.Keys) {
    $name = ($key -split '/')[0] -replace '^runtimepack\.',''
    if ($name -notin $known) { throw "Unreviewed runtime dependency: $key" }
}
$manifest = [System.Collections.Generic.List[object]]::new()
foreach ($id in ($runtimeIds + $packageIds)) {
    $keys = @(if ($id -in $runtimeIds) { $deps.libraries.Keys | Where-Object { $_ -like "runtimepack.$id/*" } } else { $assets.libraries.Keys | Where-Object { $_ -like "$id/*" } })
    if ($keys.Count -ne 1) { throw "Missing or ambiguous restored version of $id" }
    $version = ($keys[0] -split '/')[1]
    $packagePath = @($assets.packageFolders.Keys | ForEach-Object { Join-Path $_ ($id.ToLowerInvariant() + '/' + $version) } | Where-Object { Test-Path -LiteralPath $_ -PathType Container }) | Select-Object -First 1
    if (!$packagePath) { throw "Missing NuGet package $id/$version" }
    $files = @(Get-ChildItem -LiteralPath $packagePath -File | Where-Object { $_.Name -match '^(LICENSE|NOTICE|THIRD-PARTY-NOTICES)\.(txt|md)$' })
    $licenseUrl = $null
    if ($files.Count -eq 0) {
        # The official Windows SDK targeting pack records only a license URL
        # in its nuspec. Preserve that exact metadata, not an invented license.
        if ($id -ne 'Microsoft.Windows.SDK.NET.Ref') { throw "No license/notice in $id/$version" }
        $files = @(Get-ChildItem -LiteralPath $packagePath -Filter '*.nuspec' -File)
        if ($files.Count -ne 1) { throw "Missing SDK license metadata" }
        [xml]$n = Get-Content -LiteralPath $files[0].FullName -Raw
        $licenseUrl = $n.SelectSingleNode("//*[local-name()='licenseUrl']").InnerText
        if ($licenseUrl -ne 'https://aka.ms/WinSDKLicenseURL') { throw "Unreviewed SDK license URL" }
    }
    foreach ($file in $files) {
        $rel = "licenses/$id/$version/$($file.Name)"
        $target = Join-Path $stage $rel
        New-Item -ItemType Directory -Force (Split-Path -Parent $target) | Out-Null
        Copy-Item -LiteralPath $file.FullName -Destination $target
        $manifest.Add([ordered]@{ package=$id; version=$version; path=$rel; bytes=$file.Length; sha256=(Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash; licenseUrl=$licenseUrl })
    }
}
$manifest | ConvertTo-Json -Depth 5 | Set-Content -Encoding utf8 (Join-Path $stage 'licenses/LICENSES-MANIFEST.json')
# The staging directory remains inspectable. Symbols are excluded from the
# public portable ZIP, and the separate Store upload retains its .appxsym.
[IO.Compression.ZipFile]::CreateFromDirectory($stage,$zipPath,[IO.Compression.CompressionLevel]::Optimal,$false)
$sha = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
"$sha  $([IO.Path]::GetFileName($zipPath))" | Set-Content -Encoding ascii (Join-Path $outputDir 'SHA256SUMS.txt')
Write-Host "Package: $zipPath"
Write-Host "Staging: $stage"
Write-Host "SHA-256: $sha"
