param(
    [string]$UnityPath = (Join-Path $env:LOCALAPPDATA 'Unity\bin\unity.exe'),
    [switch]$ProbeFailure,
    [switch]$ProbeInitializationFailure,
    [switch]$QuarantineReport,
    [switch]$FailureReasons,
    [switch]$IncompleteDetails,
    [switch]$ReferenceOption
)

$ErrorActionPreference = 'Stop'
if ($ProbeFailure -and $ProbeInitializationFailure) { throw 'Choose one cleanup failure probe per invocation.' }
if ($QuarantineReport -and ($ProbeFailure -or $ProbeInitializationFailure)) { throw 'Choose quarantine captures or one cleanup probe.' }
if ($FailureReasons -and ($QuarantineReport -or $ProbeFailure -or $ProbeInitializationFailure)) { throw 'Choose failure reason captures or another validation mode.' }
if ($IncompleteDetails -and ($FailureReasons -or $QuarantineReport -or $ProbeFailure -or $ProbeInitializationFailure)) { throw 'Choose incomplete details or another validation mode.' }
if ($ReferenceOption -and ($IncompleteDetails -or $FailureReasons -or $QuarantineReport -or $ProbeFailure -or $ProbeInitializationFailure)) { throw 'Choose the reference option capture or another validation mode.' }
$projectRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$outputRoot = Join-Path $projectRoot 'Library\TftAnalyzerValidation'
New-Item -ItemType Directory -Path $outputRoot -Force | Out-Null
$entry = if ($ProbeInitializationFailure) { 'CollectionScopedVisualValidation.RunInitializationFailureProbe' }
    elseif ($ProbeFailure) { 'CollectionScopedVisualValidation.RunFailureProbe' }
    elseif ($QuarantineReport) { 'CollectionScopedVisualValidation.RunQuarantine' }
    elseif ($FailureReasons) { 'CollectionScopedVisualValidation.RunFailures' } elseif ($IncompleteDetails) { 'CollectionScopedVisualValidation.RunIncompleteDetails' } elseif ($ReferenceOption) { 'CollectionScopedVisualValidation.RunReferenceOption' } else { 'CollectionScopedVisualValidation.Run' }
$resultFileName = if ($ProbeInitializationFailure) { 'collection-visual-initialization-failure-command.json' }
    elseif ($ProbeFailure) { 'collection-visual-failure-command.json' }
    elseif ($QuarantineReport) { 'collection-quarantine-visual-command.json' }
    elseif ($FailureReasons) { 'collection-failure-reasons-visual-command.json' } elseif ($IncompleteDetails) { 'collection-incomplete-details-visual-command.json' } elseif ($ReferenceOption) { 'collection-reference-option-visual-command.json' } else { 'collection-visual-command.json' }
$resultPath = Join-Path $outputRoot $resultFileName

try {
    & $UnityPath command script run --project-path $projectRoot --file 'AgentScripts/TftAnalyzerVisualValidation.cs' --entry $entry --timeout 15 --format json |
        Set-Content -LiteralPath $resultPath
    $report = if ($LASTEXITCODE -eq 0) { Get-Content -LiteralPath $resultPath -Raw | ConvertFrom-Json }
    if ($LASTEXITCODE -ne 0 -or -not $report.result.Passed) {
        throw 'Scoped visual validation failed. Inspect the bounded validation report in Library/TftAnalyzerValidation.'
    }
    $report.result | ConvertTo-Json -Depth 8
}
finally {
    # Exact recorded instance ID plus a per-run generated name; existing user windows never match.
    & $UnityPath command script run --project-path $projectRoot --file 'AgentScripts/TftAnalyzerVisualValidation.cs' --entry CollectionScopedVisualValidation.CleanupLastOwned --timeout 10 --format json |
        Set-Content -LiteralPath (Join-Path $outputRoot 'collection-visual-fallback-cleanup.json')
    $cleanup = if ($LASTEXITCODE -eq 0) { Get-Content -LiteralPath (Join-Path $outputRoot 'collection-visual-fallback-cleanup.json') -Raw | ConvertFrom-Json }
    if ($LASTEXITCODE -ne 0 -or $null -eq $cleanup -or $cleanup.result.OwnedRemaining -ne 0) {
        throw 'Owned EditorWindow cleanup was not verified. Inspect collection-visual-fallback-cleanup.json.'
    }
}
