<#
.SYNOPSIS
    Reports what upstream WinDynamicDesktop has changed and which changes need porting to WinUI. Changes nothing
    apart from fetching.
.PARAMETER Target
    Commit, tag or branch to compare with. Defaults to the newest upstream commit.
.PARAMETER Base
    Where to compare from. Defaults to the last upstream commit already merged into this branch.
#>
param(
    [string]$Target = 'upstream/main',
    [string]$Base
)

$ErrorActionPreference = 'Stop'
Set-Location (git -C $PSScriptRoot rev-parse --show-toplevel)

git fetch --quiet --tags upstream
if ($LASTEXITCODE -ne 0) { throw "Can't fetch the 'upstream' remote" }
if (-not $Base) { $Base = git merge-base HEAD $Target }
if (-not $Base) { throw "No common commit with $Target" }

$project = Get-Content winui/WinDynamicDesktop.WinUI.csproj -Raw
$replaced = [regex]::Matches($project, '<Compile Remove="\.\.\\(src\\[^"]+)"') |
    ForEach-Object { $_.Groups[1].Value.Replace('\', '/') } | Select-Object -Unique

function Write-Section($title, $lines) {
    ''
    "## $title"
    if ($lines) { $lines | ForEach-Object { "  $_" } } else { '  (none)' }
}

"Comparing $(git describe --tags $Base) -> $(git describe --tags $Target)"
Write-Section 'Releases in this range' (git tag --merged $Target --no-merged $Base)
Write-Section 'Commits, without dependency bots' (git log --no-merges --date=short --format='%h %ad %s' `
    --perl-regexp --author='^((?!\[bot\]).)*$' "$Base..$Target")

$port = @(); $review = @(); $automatic = @()
foreach ($line in (git diff --name-status --no-renames $Base $Target -- src)) {
    $status, $path = $line -split "`t"
    if ($replaced -contains $path) { $port += $line }
    elseif ($path -notmatch '\.cs$') { $automatic += $line }
    # New files could be UI. Changes to these could alter what the WinUI classes have to provide.
    elseif ($status -ne 'M' -or $path -match '/(AppContext|HiddenForm|TrayMenu|ThemeDialogUtils|ThemeThumbLoader)\.cs$') {
        $review += $line
    }
    else { $automatic += $line }
}
Write-Section 'PORT BY HAND: replaced by WinUI, so merging these has no effect' $port
Write-Section 'REVIEW: compiled as is, but close to the UI' $review
Write-Section 'Automatic: compiled or embedded as is' $automatic

$pattern = '<PackageReference Include="([^"]+)" Version="([^"]+)"'
$ours = @{}
[regex]::Matches($project, $pattern) | ForEach-Object { $ours[$_.Groups[1].Value] = $_.Groups[2].Value }
$theirs = @{}
$upstreamProject = (git show "${Target}:src/WinDynamicDesktop.csproj") -join "`n"
[regex]::Matches($upstreamProject, $pattern) | ForEach-Object { $theirs[$_.Groups[1].Value] = $_.Groups[2].Value }
$packages = @(foreach ($name in ($theirs.Keys | Sort-Object)) {
    if ($ours[$name] -ne $theirs[$name]) { "$name $(if ($ours[$name]) { $ours[$name] } else { '(missing)' }) -> $($theirs[$name])" }
})
$packages += @($ours.Keys | Where-Object { -not $theirs[$_] -and $_ -ne 'Microsoft.WindowsAppSDK' } |
    ForEach-Object { "$_ is no longer used upstream" })
Write-Section 'PACKAGES to update in winui/WinDynamicDesktop.WinUI.csproj' $packages

$merged = git merge-base HEAD upstream/main
Write-Section 'WARNING if not empty: src/ differs from upstream' (git diff --name-status $merged -- src)
