param(
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"

$projectPath = Join-Path $PSScriptRoot "HOI4SaveEditor.App\HOI4SaveEditor.App.csproj"
$publishDir = Join-Path $PSScriptRoot "Release\HOI4SaveEditor-win-x64"

if (Test-Path -LiteralPath $publishDir)
{
    Remove-Item -LiteralPath $publishDir -Recurse -Force
}

dotnet publish $projectPath `
    -c $Configuration `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -o $publishDir

if ($LASTEXITCODE -ne 0)
{
    exit $LASTEXITCODE
}

Write-Host "Release build created:"
Write-Host $publishDir
