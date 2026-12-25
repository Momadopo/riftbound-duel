$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
$sourceFiles = Get-ChildItem -LiteralPath (Join-Path $projectRoot 'Assets/Game/Core') -Filter '*.cs'
$testFile = Join-Path $PSScriptRoot 'DuelCoreChecks.cs'
Add-Type -Path ($sourceFiles.FullName + @(
    (Join-Path $projectRoot 'Assets/Game/Net/LanAddress.cs'),
    $testFile
))
[Riftbound.DuelCoreChecks]::Run()
