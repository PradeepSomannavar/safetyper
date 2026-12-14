[CmdletBinding()]
param(
    [string]$Compiler,
    [string]$OutputDirectory,
    [ValidatePattern('^\d+\.\d+\.\d+$')]
    [string]$Version,
    [switch]$SmokeTest
)

$ErrorActionPreference = 'Stop'
$windows = Split-Path -Parent $PSScriptRoot
$project = Join-Path $windows 'Safetyper.Windows.csproj'
if (!$Version) {
    $Version = ([xml](Get-Content -LiteralPath $project -Raw)).Project.PropertyGroup.Version
    if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw 'Set a three-part version in the Windows project.' }
}
if (!$Compiler) {
    $onPath = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    $Compiler = @(
        $onPath.Source
        (Join-Path $env:ProgramFiles 'Inno Setup 7\ISCC.exe')
        (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 7\ISCC.exe')
        (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe')
    ) | Where-Object { $_ -and (Test-Path -LiteralPath $_ -PathType Leaf) } | Select-Object -First 1
}
if (!$Compiler) { throw 'Install Inno Setup or pass the path to ISCC.exe with -Compiler.' }
$Compiler = (Resolve-Path -LiteralPath $Compiler).Path

if (!$OutputDirectory) { $OutputDirectory = Join-Path $windows 'bin\installer' }
$artifacts = [IO.Path]::GetFullPath($OutputDirectory)
$publish = Join-Path $windows "bin\installer-build\$([guid]::NewGuid().ToString('N'))"
New-Item -ItemType Directory -Force -Path $artifacts | Out-Null

dotnet publish $project -c Release -r win-x64 --self-contained true -o $publish "-p:Version=$Version" -p:DebugSymbols=false -p:DebugType=None
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)." }

$arguments = @('/Q', "/DAppVersion=$Version", "/DPublishDir=$publish", "/DArtifactDir=$artifacts")
if ($SmokeTest) { $arguments += '/DSmokeTest=1' }
& $Compiler @arguments (Join-Path $PSScriptRoot 'Safetyper.iss')
if ($LASTEXITCODE -ne 0) { throw "Inno Setup compilation failed ($LASTEXITCODE)." }

$file = Get-Item -LiteralPath (Join-Path $artifacts "Safetyper-Setup-$Version-win-x64.exe")
[pscustomobject]@{
    Installer = $file.FullName
    SHA256 = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
}
