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
$v=(Get-Item .\DeskGrid.exe).VersionInfo.FileVersion
if ($v -notmatch '\A(?:0|[1-9][0-9]{0,4})(?:\.(?:0|[1-9][0-9]{0,4})){2}\z' -or
    $v -ne [Reflection.AssemblyName]::GetAssemblyName((Join-Path $PSScriptRoot 'DeskGrid.exe')).Version.ToString(3)) {
    throw "DeskGrid requires a three-part release version (major.minor.patch)."
}
& $Compiler /V2 "/DVERSION=$v" "/DFILEVERSION=$v.0" .\installer\DeskGrid.nsi
if($LASTEXITCODE){throw "NSIS failed: $LASTEXITCODE"}
Get-FileHash -LiteralPath ".\DeskGrid-Setup-$v-x64.exe"
