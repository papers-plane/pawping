# Compile the standalone installer, call its real install routine in a fresh test directory,
# verify exact payload and ensure an existing destination cannot be replaced.
[CmdletBinding()]param()
$ErrorActionPreference='Stop'
Push-Location $PSScriptRoot
try {
    $build=Get-Content -LiteralPath 'build.cmd' -Raw
    if($build -notmatch '(?m)^set "VERSION=([0-9.]+-visual\.[0-9]+)"\r?$'){throw 'No visual version found'}
    $version=$Matches[1];$app="PawPing-$version.exe";$installer="bin\PawPing-$version-Setup-x64.exe"
    if(Test-Path -LiteralPath $installer){throw 'Installer already exists; use a fresh build directory'}
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /platform:x64 /target:winexe /codepage:65001 "/out:$installer" /win32icon:PawPing.ico /win32manifest:app.manifest "/resource:bin\$app,$app" /resource:WINDOWS.txt,WINDOWS.txt /resource:THIRD-PARTY-NOTICES.txt,THIRD-PARTY-NOTICES.txt SetupVisual.cs
    if($LASTEXITCODE){throw 'Installer compile failed'}
    $asm=[Reflection.Assembly]::LoadFile((Resolve-Path $installer).Path)
    $install=$asm.GetType('SetupVisual',$true).GetMethod('Install',[Reflection.BindingFlags]'Static,NonPublic')
    $root=Join-Path ([IO.Path]::GetTempPath()) ('PawPing setup '+[guid]::NewGuid().ToString('N'))
    $null=New-Item -ItemType Directory -Path $root
    try {
        $target=Join-Path $root 'clean install'
        $install.Invoke($null,[object[]]@([string]$target))
        if(@(Get-ChildItem -LiteralPath $target -Force).Count -ne 3){throw 'Unexpected package contents'}
        $refused=$false
        try{$install.Invoke($null,[object[]]@([string]$target))}catch{if($_.Exception.GetBaseException() -isnot [IO.IOException]){throw};$refused=$true}
        if(!$refused){throw 'Must reject an existing target'}
        'PASS installation and refusal to overwrite'
        foreach($file in @("bin\$app",'WINDOWS.txt','THIRD-PARTY-NOTICES.txt')){
            $copy=Join-Path $target ([IO.Path]::GetFileName($file))
            if((Get-FileHash $file).Hash -ne (Get-FileHash $copy).Hash){throw 'Payload mismatch'}
        }
        'PASS installed files match tested payload'
        $result=& (Join-Path $target $app) --test | Out-String
        if($LASTEXITCODE -ne 0 -or $result -notmatch '(?m)^\d+ passed\s*$'){throw "Installed self-check failed: $result"}
        'PASS installed EXE: '+$Matches[0].Trim()
    } finally {Remove-Item -LiteralPath $root -Recurse -Force}
} finally {Pop-Location}
