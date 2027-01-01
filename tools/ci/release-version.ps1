#requires -Version 7.0
# Shared stable release version contract. Dot-source this helper.
function ConvertTo-CliptonCalVer {
    param([Parameter(Mandatory)][string]$Version)
    if ($Version -cnotmatch '\A(?<yy>[1-9][0-9])\.(?<mdd>[1-9][0-9]{2,3})\.(?<n>[1-9][0-9]{0,4})\z') {
        throw "Invalid Clipton CalVer '$Version'. Expected YY.MDD.N without leading zeroes or prerelease suffix."
    }
    $year = [int]$Matches.yy
    $monthDay = [int]$Matches.mdd
    $sequence = [int]$Matches.n
    $month = [int][Math]::Floor($monthDay / 100)
    $day = $monthDay % 100
    if ($year -lt 27 -or $month -lt 1 -or $month -gt 12 -or $day -lt 1 -or $day -gt [DateTime]::DaysInMonth(2000 + $year, $month) -or $sequence -gt 65535) {
        throw "Invalid calendar date or MSIX version component: $Version"
    }
    return [version]::new($year, $monthDay, $sequence, 0)
}
function ConvertTo-CliptonPreviousVersion {
    param([Parameter(Mandatory)][string]$Version)
    if ($Version -cnotmatch '\Av?(?<a>0|[1-9][0-9]{0,4})\.(?<b>0|[1-9][0-9]{0,4})\.(?<c>0|[1-9][0-9]{0,4})(?:\.0)?\z') {
        throw "Invalid previous stable version: $Version"
    }
    $parts = @([int]$Matches.a,[int]$Matches.b,[int]$Matches.c)
    if (@($parts | Where-Object { $_ -gt 65535 }).Count -gt 0) { throw "Previous version exceeds MSIX bounds: $Version" }
    # Preserve existing SemVer releases, while strictly validating prior CalVer.
    if ($parts[0] -ge 27) { return ConvertTo-CliptonCalVer ($parts -join '.') }
    return [version]::new($parts[0],$parts[1],$parts[2],0)
}
function Get-CliptonReleaseMetadata {
    param(
        [Parameter(Mandatory)][string]$RepositoryRoot,
        [string]$ExpectedTag,
        [string]$PreviousVersion = '1.0.2',
        [switch]$CheckTagHistory
    )
    [xml]$project = Get-Content -LiteralPath (Join-Path $RepositoryRoot 'src/Clipton.WinUI/Clipton.WinUI.csproj') -Raw
    $versionNode = @($project.SelectNodes('/Project/PropertyGroup/Version'))
    if ($versionNode.Count -ne 1) { throw 'Expected one application Version property.' }
    $app = $versionNode[0].InnerText
    $numeric = ConvertTo-CliptonCalVer $app
    $numericText = $numeric.ToString(4)
    foreach ($name in @('AssemblyVersion','FileVersion','InformationalVersion')) {
        $nodes = @($project.SelectNodes("/Project/PropertyGroup/$name"))
        if ($nodes.Count -ne 1 -or $nodes[0].InnerText -cne $numericText) { throw "$name must equal $numericText" }
    }
    [xml]$manifest = Get-Content -LiteralPath (Join-Path $RepositoryRoot 'packaging/Clipton.Package/Package.appxmanifest') -Raw
    $identity = $manifest.SelectSingleNode("/*[local-name()='Package']/*[local-name()='Identity']")
    if (!$identity -or $identity.Version -cne $numericText) { throw "MSIX Identity.Version must equal $numericText" }
    if ($identity.Name -cne 'mmiyaji.Clipton' -or $identity.Publisher -cne 'CN=663C5D03-791A-4B2C-8509-629FA1CA125A') { throw 'Store identity changed; in-place upgrade would be unsafe.' }
    if ($numeric -le (ConvertTo-CliptonPreviousVersion $PreviousVersion)) { throw "$app is not newer than previous stable $PreviousVersion" }
    $tag = "v$app"
    if ($ExpectedTag -and $ExpectedTag -cne $tag) { throw "Release tag '$ExpectedTag' must equal '$tag'" }
    if ($CheckTagHistory) {
        $tags = @(git -C $RepositoryRoot tag --list 'v*')
        if ($LASTEXITCODE -ne 0) { throw 'Unable to inspect local tag history.' }
        foreach ($past in $tags) {
            # Beta/non-release tags are not valid Store package versions.
            if ($past -cnotmatch '\Av[0-9]+\.[0-9]+\.[0-9]+\z') { continue }
            if ($past -ceq $tag) {
                $tagCommit = (git -C $RepositoryRoot rev-list -n 1 $past)
                if ($LASTEXITCODE -ne 0) { throw "Unable to resolve tag $past" }
                $head = (git -C $RepositoryRoot rev-parse HEAD)
                if ($LASTEXITCODE -ne 0 -or $tagCommit -cne $head) { throw "Version $tag already belongs to another commit; increment the sequence." }
                continue
            }
            if ((ConvertTo-CliptonPreviousVersion $past) -ge $numeric) { throw "CalVer $tag is not newer than existing stable tag $past" }
        }
    }
    [pscustomobject]@{ Version=$app; NumericVersion=$numericText; Tag=$tag; PackageFamilyIdentity=$identity.Name }
}
