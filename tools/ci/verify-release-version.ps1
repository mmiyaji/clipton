#requires -Version 7.0
param(
    [string]$RepositoryRoot = (Join-Path $PSScriptRoot '..\..'),
    [string]$ExpectedTag,
    [string]$PreviousVersion = '1.0.2',
    [switch]$CheckTagHistory
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'release-version.ps1')
$result = Get-CliptonReleaseMetadata -RepositoryRoot $RepositoryRoot -ExpectedTag $ExpectedTag -PreviousVersion $PreviousVersion -CheckTagHistory:$CheckTagHistory
Write-Host "PASS Clipton release version $($result.Version), MSIX/assembly $($result.NumericVersion), tag $($result.Tag)"
