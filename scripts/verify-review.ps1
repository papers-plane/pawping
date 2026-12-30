[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Archive,
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][ValidatePattern('^[a-fA-F0-9]{64}$')][string]$Sha256,
    [string]$Python = 'python'
)
$ErrorActionPreference = 'Stop'
& $Python -I (Join-Path $PSScriptRoot 'review_archive.py') verify $Archive $Destination $Sha256
if ($LASTEXITCODE -ne 0) { throw 'Archive verification failed. Do not use partial extracts.' }
