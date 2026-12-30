# Package the exact Windows binary tested locally. Never archive the build tree or a user profile.
[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$build=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'build.cmd') -Raw
if($build -notmatch '(?m)^set "VERSION=([0-9]+\.[0-9]+\.[0-9]+(?:-(?:rc|visual)\.[0-9]+)?)"\r?$'){throw 'No valid Windows version in build.cmd'}
$version=$Matches[1]
$bin=Join-Path $PSScriptRoot 'bin'
$name="PawPing-$version.exe"
$exe=Get-Item -LiteralPath (Join-Path $bin $name)
if($exe.VersionInfo.ProductVersion -ne $version -or $exe.VersionInfo.ProductName -ne 'PawPing'){throw 'Build/version mismatch'}
$guide=Join-Path $PSScriptRoot 'WINDOWS.txt'
if(!(Get-Content -LiteralPath $guide -Raw -Encoding UTF8).Contains($name)){throw 'Update the Windows guide before packaging'}
$output=Join-Path $bin "PawPing-Windows-x64-$version.zip"
if(Test-Path -LiteralPath $output){throw "Refusing to overwrite $output"}
$work=Join-Path ([IO.Path]::GetTempPath()) ('PawPing package '+[guid]::NewGuid().ToString('N'))
$stage=Join-Path $work 'payload'
$verify=Join-Path $work 'extracted'
$archive=Join-Path $work 'portable.zip'
[void](New-Item -ItemType Directory -Path $stage)
try {
    $files=@($exe.FullName,$guide,(Join-Path $PSScriptRoot 'THIRD-PARTY-NOTICES.txt'))
    $manifest=foreach($file in $files){
        Copy-Item -LiteralPath $file -Destination $stage
        '{0}  {1}' -f (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant(),[IO.Path]::GetFileName($file)
    }
    Set-Content -LiteralPath (Join-Path $stage 'SHA256SUMS.txt') -Value $manifest -Encoding ASCII
    [IO.Compression.ZipFile]::CreateFromDirectory($stage,$archive)
    [IO.Compression.ZipFile]::ExtractToDirectory($archive,$verify)
    if(@(Get-ChildItem -LiteralPath $verify -Force).Count -ne 4){throw 'Unexpected package contents'}
    foreach($line in $manifest){
        $hash,$leaf=$line -split '  ',2
        if((Get-FileHash -LiteralPath (Join-Path $verify $leaf) -Algorithm SHA256).Hash -ne $hash){throw "Hash mismatch: $leaf"}
    }
    Push-Location -LiteralPath $verify
    try {
        $check=& (Join-Path $verify $name) --test | Out-String
        if($LASTEXITCODE -ne 0 -or $check -notmatch '(?m)^\d+ passed\s*$'){throw "Packaged EXE self-check failed: $check"}
        Write-Output ('Packaged self-check: '+$Matches[0].Trim())
    } finally { Pop-Location }
    [IO.File]::Copy($archive,$output,$false)
    Get-FileHash -Algorithm SHA256 -LiteralPath $exe.FullName,$output | Format-List Path,Hash
} finally {
    Remove-Item -LiteralPath $work -Recurse -Force
}
