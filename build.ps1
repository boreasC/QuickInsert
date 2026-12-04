[CmdletBinding()]
param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release",
    [switch]$UseCscFallback
)

$ErrorActionPreference = "Stop"

$RepoRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$ProjectDir = Join-Path $RepoRoot "src\QuickInsert"
$CsprojPath = Join-Path $ProjectDir "QuickInsert.csproj"
$ManifestPath = Join-Path $ProjectDir "app.manifest"
$DistDir = Join-Path $RepoRoot "dist"
$OutputExe = Join-Path $DistDir "QuickInsert.exe"
$StageDir = Join-Path $RepoRoot "obj\dist-stage"

if (Test-Path $DistDir) {
    Remove-Item -Path $DistDir -Recurse -Force
}
New-Item -ItemType Directory -Path $DistDir -Force | Out-Null

function Invoke-DotnetBuild {
    $dotnetCmd = Get-Command dotnet -ErrorAction SilentlyContinue
    if (-not $dotnetCmd) {
        return $false
    }

    if (Test-Path $StageDir) {
        Remove-Item -Path $StageDir -Recurse -Force
    }
    New-Item -ItemType Directory -Path $StageDir -Force | Out-Null

    Write-Host "[QuickInsert] Building with dotnet SDK ($Configuration, net48)..." -ForegroundColor Cyan
    & dotnet build $CsprojPath -c $Configuration -o $StageDir --nologo
    if ($LASTEXITCODE -ne 0) {
        return $false
    }

    $builtExe = Join-Path $StageDir "QuickInsert.exe"
    if (-not (Test-Path $builtExe)) {
        return $false
    }

    $extraDlls = Get-ChildItem -Path $StageDir -Filter "*.dll" -File
    if ($extraDlls -and $extraDlls.Count -gt 0) {
        $dllNames = ($extraDlls | ForEach-Object { $_.Name }) -join ", "
        throw "Unexpected third-party DLL(s) in build output: $dllNames"
    }

    Copy-Item -Path $builtExe -Destination $OutputExe -Force
    Remove-Item -Path $StageDir -Recurse -Force -ErrorAction SilentlyContinue
    return $true
}

function Invoke-CscFallbackBuild {
    $cscPath = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    if (-not (Test-Path $cscPath)) {
        $cscPath = "C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe"
    }
    if (-not (Test-Path $cscPath)) {
        throw "Native .NET Framework 4.x compiler (csc.exe) not found."
    }

    Write-Host "[QuickInsert] Building with native csc.exe fallback ($Configuration, net48)..." -ForegroundColor Yellow

    $csFiles = Get-ChildItem -Path $ProjectDir -Filter "*.cs" -Recurse |
        Where-Object { $_.FullName -notmatch "\\(bin|obj)\\" } |
        Sort-Object FullName |
        ForEach-Object { $_.FullName }

    if (-not $csFiles -or $csFiles.Count -eq 0) {
        throw "No C# source files found under $ProjectDir"
    }

    $cscArgs = @(
        "/nologo",
        "/target:winexe",
        "/platform:anycpu",
        "/utf8output",
        "/warn:4",
        "/win32manifest:$ManifestPath",
        "/out:$OutputExe",
        "/reference:System.dll",
        "/reference:System.Core.dll",
        "/reference:System.Drawing.dll",
        "/reference:System.Windows.Forms.dll",
        "/reference:System.Runtime.Serialization.dll",
        "/reference:System.Xml.dll"
    )

    if ($Configuration -eq "Release") {
        $cscArgs += "/optimize+"
        $cscArgs += "/debug-"
    } else {
        $cscArgs += "/debug:full"
        $cscArgs += "/define:DEBUG;TRACE"
    }

    $cscArgs += $csFiles

    & $cscPath @cscArgs
    if ($LASTEXITCODE -ne 0) {
        throw "csc.exe build failed with exit code $LASTEXITCODE"
    }
}

$builtBy = ""
if (-not $UseCscFallback) {
    $ok = Invoke-DotnetBuild
    if ($ok) {
        $builtBy = "dotnet SDK (net48)"
    } else {
        Write-Host "[QuickInsert] dotnet build unavailable or offline, falling back to native csc.exe..." -ForegroundColor Yellow
        Invoke-CscFallbackBuild
        $builtBy = "native csc.exe (net48)"
    }
} else {
    Invoke-CscFallbackBuild
    $builtBy = "native csc.exe (net48)"
}

$distFiles = Get-ChildItem -Path $DistDir -File
if ($distFiles.Count -ne 1 -or $distFiles[0].Name -ne "QuickInsert.exe") {
    $names = ($distFiles | ForEach-Object { $_.Name }) -join ", "
    throw "dist/ directory is not a clean single-file output: $names"
}

$fileInfo = Get-Item $OutputExe
$sizeKb = [Math]::Round($fileInfo.Length / 1024.0, 2)
$hash = (Get-FileHash -Path $OutputExe -Algorithm SHA256).Hash

Write-Host ""
Write-Host "[QuickInsert] Build succeeded!" -ForegroundColor Green
Write-Host "  Compiler : $builtBy"
Write-Host "  Output   : $OutputExe"
Write-Host "  Size     : $sizeKb KB ($($fileInfo.Length) bytes)"
Write-Host "  SHA256   : $hash"
