#requires -Version 7.0
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '..\tools\ci\release-version.ps1')
function Assert-True([bool]$Condition,[string]$Message) { if (!$Condition) { throw $Message } }
function Assert-Rejected([scriptblock]$Action) {
    $failed = $false
    try { $null = & $Action } catch { $failed = $true }
    Assert-True $failed 'Expected invalid version to be rejected'
}
foreach ($case in @('27.101.1','27.102.1','27.1231.65535','28.229.1','28.1001.1')) {
    Assert-True ((ConvertTo-CliptonCalVer $case).ToString(4) -ceq "$case.0") "Valid fixture rejected: $case"
}
foreach ($bad in @('1.0.3','27.0102.1','027.102.1','27.102.01','27.102.0','27.102.65536','27.229.1','27.431.1','27.100.1','27.1301.1','27.102.1-beta.1','v27.102.1','27.102.1.0','27.1.1')) {
    Assert-Rejected { ConvertTo-CliptonCalVer $bad }
}
Assert-Rejected { ConvertTo-CliptonCalVer "27.102.1`n" }
Assert-Rejected { ConvertTo-CliptonPreviousVersion "1.0.2`n" }
Assert-Rejected { ConvertTo-CliptonCalVer ' 27.102.1' }
Assert-True ((ConvertTo-CliptonCalVer '27.102.1') -gt (ConvertTo-CliptonPreviousVersion 'v1.0.1')) 'Legacy 1.0.1 must upgrade'
Assert-True ((ConvertTo-CliptonCalVer '27.102.1') -gt (ConvertTo-CliptonPreviousVersion '1.0.2.0')) 'Legacy 1.0.2 must upgrade'
Assert-True ((ConvertTo-CliptonCalVer '27.102.2') -gt (ConvertTo-CliptonCalVer '27.102.1')) 'Same date sequence must increase'
Assert-True ((ConvertTo-CliptonCalVer '27.201.1') -gt (ConvertTo-CliptonCalVer '27.131.99')) 'Month rollover must increase'
Assert-True ((ConvertTo-CliptonCalVer '28.101.1') -gt (ConvertTo-CliptonCalVer '27.1231.65535')) 'Year rollover must increase'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$meta = Get-CliptonReleaseMetadata -RepositoryRoot $root
Assert-True ($meta.Tag -ceq "v$($meta.Version)") 'Actual metadata tag mismatch'
Assert-Rejected { Get-CliptonReleaseMetadata -RepositoryRoot $root -ExpectedTag 'v0.0.0' }
Assert-Rejected { Get-CliptonReleaseMetadata -RepositoryRoot $root -PreviousVersion $meta.Version }
Assert-Rejected { Get-CliptonReleaseMetadata -RepositoryRoot $root -PreviousVersion '99.1231.65535' }
# Create independent synthetic metadata and prove mismatched versions/identity are rejected.
$temp = Join-Path ([IO.Path]::GetTempPath()) ('clipton-version-test-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force (Join-Path $temp 'src/Clipton.WinUI'),(Join-Path $temp 'packaging/Clipton.Package') | Out-Null
$project = Join-Path $temp 'src/Clipton.WinUI/Clipton.WinUI.csproj'
$manifest = Join-Path $temp 'packaging/Clipton.Package/Package.appxmanifest'
Copy-Item -LiteralPath (Join-Path $root 'src/Clipton.WinUI/Clipton.WinUI.csproj') -Destination $project
Copy-Item -LiteralPath (Join-Path $root 'packaging/Clipton.Package/Package.appxmanifest') -Destination $manifest
$null = Get-CliptonReleaseMetadata -RepositoryRoot $temp
$original = Get-Content -LiteralPath $project -Raw
foreach ($name in @('AssemblyVersion','FileVersion','InformationalVersion')) {
    $changed = $original.Replace("<$name>$($meta.NumericVersion)</$name>","<$name>1.0.2.0</$name>")
    Set-Content -LiteralPath $project -Value $changed
    Assert-Rejected { Get-CliptonReleaseMetadata -RepositoryRoot $temp }
}
Set-Content -LiteralPath $project -Value $original
$originalManifest = Get-Content -LiteralPath $manifest -Raw
Set-Content -LiteralPath $manifest -Value ($originalManifest.Replace("Version=`"$($meta.NumericVersion)`"",'Version="1.0.2.0"'))
Assert-Rejected { Get-CliptonReleaseMetadata -RepositoryRoot $temp }
Set-Content -LiteralPath $manifest -Value ($originalManifest.Replace('mmiyaji.Clipton','different.identity'))
Assert-Rejected { Get-CliptonReleaseMetadata -RepositoryRoot $temp }
# Tag history is tested only in this disposable local repository. No network.
Set-Content -LiteralPath $manifest -Value $originalManifest
function Invoke-TestGit([string[]]$Arguments) {
    $null = & git -C $temp @Arguments 2>&1
    if ($LASTEXITCODE -ne 0) { throw "Fixture git failed: $Arguments" }
}
Invoke-TestGit @('init','-q')
Invoke-TestGit @('config','user.name','Clipton release guard test')
Invoke-TestGit @('config','user.email','release-test@example.invalid')
Invoke-TestGit @('add','.')
Invoke-TestGit @('commit','-qm','first fixture')
Invoke-TestGit @('tag','v1.0.2')
$null = Get-CliptonReleaseMetadata -RepositoryRoot $temp -CheckTagHistory
Invoke-TestGit @('tag',$meta.Tag)
$null = Get-CliptonReleaseMetadata -RepositoryRoot $temp -ExpectedTag $meta.Tag -CheckTagHistory
Invoke-TestGit @('commit','--allow-empty','-qm','different fixture commit')
Assert-Rejected { Get-CliptonReleaseMetadata -RepositoryRoot $temp -CheckTagHistory }
# Higher existing tag makes a new release non-monotonic.
Invoke-TestGit @('tag','-d',$meta.Tag)
Invoke-TestGit @('tag','v99.1231.65535')
Assert-Rejected { Get-CliptonReleaseMetadata -RepositoryRoot $temp -CheckTagHistory }
Write-Host 'PASS CalVer valid/invalid, leap/day/range, legacy and date rollovers, metadata/tag/identity mismatch and local tag history guards'
