[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Config,
    [Parameter(Mandatory)][string]$Output,
    [string]$Python = 'python'
)
$ErrorActionPreference = 'Stop'
& $Python -I (Join-Path $PSScriptRoot 'review_archive.py') pack $Config $Output
if ($LASTEXITCODE -ne 0) { throw 'Review packaging failed. Inspect the output directory before retrying.' }
