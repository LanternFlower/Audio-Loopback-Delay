param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release",
    [switch]$Publish
)

$ErrorActionPreference = "Stop"
$projectRoot = $PSScriptRoot
$solution = Join-Path $projectRoot "AudioLoopbackDelay.sln"
$appProject = Join-Path $projectRoot "src\AudioLoopbackDelay\AudioLoopbackDelay.csproj"
$testProject = Join-Path $projectRoot "tests\AudioLoopbackDelay.Core.Tests\AudioLoopbackDelay.Core.Tests.csproj"

dotnet restore $solution
dotnet build $solution -c $Configuration --no-restore
dotnet run --project $testProject -c $Configuration --no-build

if ($Publish) {
    $publishDirectory = Join-Path $projectRoot "artifacts\win-x64"
    dotnet publish $appProject `
        -c $Configuration `
        -r win-x64 `
        --self-contained true `
        -p:PublishSingleFile=true `
        -p:EnableCompressionInSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -o $publishDirectory

    Write-Host ""
    Write-Host "Published: $publishDirectory\AudioLoopbackDelay.exe" -ForegroundColor Green
}
