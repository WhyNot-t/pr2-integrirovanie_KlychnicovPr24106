param([switch]$Run)

$ErrorActionPreference = 'Stop'
$locator = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
if (-not (Test-Path -LiteralPath $locator)) {
    throw 'Install Visual Studio or Visual Studio Build Tools with MSBuild and the .NET Framework 4.8 targeting pack.'
}

$msbuild = & $locator -latest -products '*' -requires Microsoft.Component.MSBuild -find 'MSBuild\Current\Bin\MSBuild.exe' |
    Select-Object -First 1
if (-not $msbuild) {
    throw 'MSBuild was not found. Install the .NET desktop development workload or equivalent build tools.'
}

$solution = Join-Path $PSScriptRoot 'Factory.sln'
& $msbuild $solution /restore /nologo /v:minimal
if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}

if ($Run) {
    & (Join-Path $PSScriptRoot 'Factory.Wpf\bin\Debug\net48\Factory.Wpf.exe')
}
