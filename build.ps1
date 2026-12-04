[CmdletBinding()]
param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release",
    [switch]$SkipUiBuild
)

$ErrorActionPreference = "Stop"

$RepoRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$UiDir = Join-Path $RepoRoot "ui"
$UiBundlePath = Join-Path $UiDir "dist\index.html"
$ProjectDir = Join-Path $RepoRoot "src\QuickInsert"
$CsprojPath = Join-Path $ProjectDir "QuickInsert.csproj"
$DistDir = Join-Path $RepoRoot "dist"
$OutputExe = Join-Path $DistDir "QuickInsert.exe"
$StageDir = Join-Path $RepoRoot "obj\dist-stage"

# 1. Build the iOS 27 Liquid Glass single-file frontend bundle (ui/dist/index.html)
if (-not $SkipUiBuild) {
    $npmCmd = Get-Command npm -ErrorAction SilentlyContinue
    if (-not $npmCmd) {
        throw "npm not found in PATH. Install Node.js or pass -SkipUiBuild when ui\dist\index.html already exists."
    }

    Push-Location $UiDir
    try {
        if (-not (Test-Path (Join-Path $UiDir "node_modules"))) {
            Write-Host "[QuickInsert] Installing frontend dependencies (ui/node_modules)..." -ForegroundColor Cyan
            & npm install
            if ($LASTEXITCODE -ne 0) {
                throw "npm install failed with exit code $LASTEXITCODE"
            }
        }

        Write-Host "[QuickInsert] Building iOS 27 Liquid Glass frontend bundle (vite-plugin-singlefile)..." -ForegroundColor Cyan
        & npm run build
        if ($LASTEXITCODE -ne 0) {
            throw "Frontend build (npm run build) failed with exit code $LASTEXITCODE"
        }
    }
    finally {
        Pop-Location
    }
}

if (-not (Test-Path $UiBundlePath)) {
    throw "Frontend single-file bundle not found: $UiBundlePath"
}

# 2. Clean dist/stage and build the C# (.NET Framework 4.8) WebView2 single-file host
if (Test-Path $DistDir) {
    Remove-Item -Path $DistDir -Recurse -Force
}
New-Item -ItemType Directory -Path $DistDir -Force | Out-Null

if (Test-Path $StageDir) {
    Remove-Item -Path $StageDir -Recurse -Force
}
New-Item -ItemType Directory -Path $StageDir -Force | Out-Null

$dotnetCmd = Get-Command dotnet -ErrorAction SilentlyContinue
if (-not $dotnetCmd) {
    throw "dotnet SDK not found in PATH."
}

Write-Host "[QuickInsert] Building C# WebView2 host ($Configuration, net48)..." -ForegroundColor Cyan
& dotnet build $CsprojPath -c $Configuration -o $StageDir --nologo
if ($LASTEXITCODE -ne 0) {
    throw "dotnet build failed with exit code $LASTEXITCODE"
}

$builtExe = Join-Path $StageDir "QuickInsert.exe"
if (-not (Test-Path $builtExe)) {
    throw "Expected build output not found: $builtExe"
}

# Copy only the standalone QuickInsert.exe (WebView2 assemblies, native loaders, and index.html are embedded)
Copy-Item -Path $builtExe -Destination $OutputExe -Force
Remove-Item -Path $StageDir -Recurse -Force -ErrorAction SilentlyContinue

# 3. Verify dist/ contains strictly the single QuickInsert.exe with zero external DLLs
$distItems = Get-ChildItem -Path $DistDir -Force
if ($distItems.Count -ne 1 -or $distItems[0].Name -ne "QuickInsert.exe" -or $distItems[0].PSIsContainer) {
    $names = ($distItems | ForEach-Object { $_.Name }) -join ", "
    throw "dist/ directory is not a clean single-file output: $names"
}

$fileInfo = Get-Item $OutputExe
$sizeKb = [Math]::Round($fileInfo.Length / 1024.0, 2)
$sizeMb = [Math]::Round($fileInfo.Length / 1048576.0, 2)
$hash = (Get-FileHash -Path $OutputExe -Algorithm SHA256).Hash

Write-Host ""
Write-Host "[QuickInsert] Single-file build succeeded!" -ForegroundColor Green
Write-Host "  Compiler : dotnet SDK (net48 + Embedded WebView2 + Liquid Glass UI)"
Write-Host "  Output   : $OutputExe"
Write-Host "  Size     : $sizeKb KB ($sizeMb MB / $($fileInfo.Length) bytes)"
Write-Host "  SHA256   : $hash"
