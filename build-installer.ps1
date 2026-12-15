param([string]$Compiler,[switch]$SkipBuild)
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
if(!$SkipBuild){ & (Join-Path $PSScriptRoot 'build.ps1') }
if(!$Compiler){
    $candidates=@(
        (Join-Path $PSScriptRoot 'checks\nsis\makensis.exe'),
        (Join-Path ${env:ProgramFiles(x86)} 'NSIS\makensis.exe'),
        (Join-Path $env:ProgramFiles 'NSIS\makensis.exe')
    )
    $Compiler=$candidates|Where-Object {Test-Path -LiteralPath $_}|Select-Object -First 1
}
if(!$Compiler){$Compiler=(Get-Command makensis.exe -ErrorAction Stop).Source}
$fileVersion=[version](Get-Item .\DeskGrid.exe).VersionInfo.FileVersion
$v=if($fileVersion.Revision -gt 0){$fileVersion.ToString(4)}else{$fileVersion.ToString(3)}
& $Compiler /V2 "/DVERSION=$v" "/DFILEVERSION=$fileVersion" .\installer\DeskGrid.nsi
if($LASTEXITCODE){throw "NSIS failed: $LASTEXITCODE"}
Get-FileHash -LiteralPath ".\DeskGrid-Setup-$v-x64.exe"
