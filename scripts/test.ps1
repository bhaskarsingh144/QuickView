# Run QuickView unit tests (no NuGet).
$ErrorActionPreference = "Stop"

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$rootDir = Split-Path -Parent $scriptDir
$srcDir = Join-Path $rootDir "src"
$testsDir = Join-Path $rootDir "tests"
$outputDir = Join-Path $rootDir "bin"

if (-not (Test-Path $outputDir)) {
    New-Item -ItemType Directory -Path $outputDir | Out-Null
}

$fw = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$csc = Join-Path $fw "csc.exe"
if (-not (Test-Path $csc)) {
    Write-Error "C# compiler not found at $csc"
    exit 1
}

function Run-Suite([string]$name, [string[]]$sources, [string]$exeName, [string[]]$refs = @()) {
    foreach ($f in $sources) {
        if (-not (Test-Path $f)) {
            Write-Error "Missing source: $f"
            exit 1
        }
    }
    $exePath = Join-Path $outputDir $exeName
    Write-Host "Compiling $name..." -ForegroundColor Cyan
    $args = @("/nologo", "/optimize", "/target:exe", "/out:$exePath")
    foreach ($r in $refs) {
        $args += "/r:$r"
    }
    $args += $sources
    & $csc @args
    if ($LASTEXITCODE -ne 0) {
        Write-Error "$name compile failed"
        exit 1
    }
    Write-Host "Running $exePath" -ForegroundColor Cyan
    & $exePath
    if ($LASTEXITCODE -ne 0) {
        Write-Host "$name failed (exit $LASTEXITCODE)." -ForegroundColor Red
        exit $LASTEXITCODE
    }
    Write-Host "$name passed." -ForegroundColor Green
}

Run-Suite "SliderWheelTests" @(
    (Join-Path $srcDir "SliderWheel.cs"),
    (Join-Path $testsDir "SliderWheelTests.cs")
) "SliderWheelTests.exe"

Run-Suite "OpacityFadeTests" @(
    (Join-Path $srcDir "OpacityFade.cs"),
    (Join-Path $testsDir "OpacityFadeTests.cs")
) "OpacityFadeTests.exe"

Run-Suite "DisplayScaleTests" @(
    (Join-Path $srcDir "DisplayScale.cs"),
    (Join-Path $testsDir "DisplayScaleTests.cs")
) "DisplayScaleTests.exe" @(
    "System.Drawing.dll",
    "System.Windows.Forms.dll",
    "System.Management.dll"
)

Run-Suite "ChromeLayoutTests" @(
    (Join-Path $srcDir "DisplayScale.cs"),
    (Join-Path $srcDir "ChromeLayout.cs"),
    (Join-Path $testsDir "ChromeLayoutTests.cs")
) "ChromeLayoutTests.exe" @(
    "System.Drawing.dll",
    "System.Windows.Forms.dll",
    "System.Management.dll"
)

Run-Suite "BrightnessChromeTests" @(
    (Join-Path $srcDir "BrightnessChrome.cs"),
    (Join-Path $testsDir "BrightnessChromeTests.cs")
) "BrightnessChromeTests.exe"

Run-Suite "KeyInjectorTests" @(
    (Join-Path $srcDir "KeyInjector.cs"),
    (Join-Path $testsDir "KeyInjectorTests.cs")
) "KeyInjectorTests.exe"

Run-Suite "ComboCatalogTests" @(
    (Join-Path $srcDir "KeyInjector.cs"),
    (Join-Path $srcDir "ComboCatalog.cs"),
    (Join-Path $testsDir "ComboCatalogTests.cs")
) "ComboCatalogTests.exe"

Write-Host "All test suites passed." -ForegroundColor Green
exit 0
