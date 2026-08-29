[CmdletBinding()]
param(
    [ValidateSet('win-x86', 'win-x64')]
    [string]$Runtime = 'win-x86',
    [switch]$Both
)

$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
$projectFile = Join-Path $projectRoot 'src\PublicHwpFormatter.WinForms\PublicHwpFormatter.WinForms.csproj'
$readmeFiles = @('README.md', 'USER_MANUAL.md', 'DEPLOYMENT.md', 'SECURITY.md', 'TEST.md')
$runtimes = if ($Both) { @('win-x86', 'win-x64') } else { @($Runtime) }

foreach ($targetRuntime in $runtimes) {
    $outputDirectory = Join-Path $projectRoot "dist\PublicHwpFormatter-$targetRuntime"
    New-Item -ItemType Directory -Force -Path $outputDirectory | Out-Null

    dotnet publish $projectFile --configuration Release --runtime $targetRuntime --self-contained true `
        -p:PublishSingleFile=false -p:PublishTrimmed=false --output $outputDirectory
    if ($LASTEXITCODE -ne 0) {
        throw "게시 실패: $targetRuntime"
    }

    foreach ($file in $readmeFiles) {
        Copy-Item -LiteralPath (Join-Path $projectRoot $file) -Destination (Join-Path $outputDirectory $file) -Force
    }
    Copy-Item -LiteralPath (Join-Path $projectRoot 'scripts\diagnose-hwp.ps1') -Destination (Join-Path $outputDirectory 'HwpAutomationDiagnostic.ps1') -Force
}

Write-Host '빌드 완료. 한글(HWP) 설치 비트 수와 같은 폴더를 배포하세요.'
