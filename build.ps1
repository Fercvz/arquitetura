<#
.SYNOPSIS
    Builds Bohrer for Revit 2025 and 2026, runs the tests and creates the installer and uninstaller.

.DESCRIPTION
    Output (folder dist):
      Bohrer-Setup-<version>.exe   per-user installer, no admin rights needed
      Bohrer-Desinstalar.exe       standalone uninstaller

    The version comes from <Version> in Directory.Build.props.

.EXAMPLE
    .\build.ps1
    .\build.ps1 -SkipTests
#>
param(
    [string]$Configuration = 'Release',
    [string[]]$RevitVersions = @('2025', '2026'),
    [switch]$SkipTests,
    [switch]$SkipInstaller
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

function Invoke-Step([string]$Title, [scriptblock]$Action) {
    Write-Host ''
    Write-Host "==> $Title" -ForegroundColor Cyan
    $global:LASTEXITCODE = 0
    & $Action
    if ($LASTEXITCODE -ne 0) { throw "Step failed: $Title (exit code $LASTEXITCODE)" }
}

function Find-Iscc {
    $command = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($command) { return $command.Source }
    $candidates = @(
        (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe'),
        (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'),
        (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe')
    )
    foreach ($candidate in $candidates) { if (Test-Path $candidate) { return $candidate } }
    throw 'Inno Setup 6 (ISCC.exe) not found. Install it with: winget install JRSoftware.InnoSetup'
}

[xml]$props = Get-Content (Join-Path $root 'Directory.Build.props')
$version = @($props.Project.PropertyGroup | ForEach-Object { $_.Version } | Where-Object { $_ })[0]
Write-Host "Bohrer $version" -ForegroundColor Green

if (-not $SkipTests) {
    Invoke-Step 'Unit tests' {
        dotnet test (Join-Path $root 'tests\Bohrer.Core.Tests\Bohrer.Core.Tests.csproj') -c $Configuration -nologo -v:minimal
    }
}

foreach ($revit in $RevitVersions) {
    Invoke-Step "Build for Revit $revit" {
        dotnet build (Join-Path $root 'src\Bohrer.Revit\Bohrer.Revit.csproj') -c $Configuration "-p:RevitVersion=$revit" -nologo -v:minimal
    }
}

if ($SkipInstaller) { return }

Invoke-Step 'Icons' {
    dotnet run --project (Join-Path $root 'tools\Bohrer.IconExport') -c $Configuration -- (Join-Path $root 'assets')
}

$staging = Join-Path $root 'artifacts\staging'
Invoke-Step 'Staging' {
    if (Test-Path $staging) { Remove-Item $staging -Recurse -Force }
    foreach ($revit in $RevitVersions) {
        $output = Join-Path $root "src\Bohrer.Revit\bin\$Configuration\$revit"
        $target = Join-Path $staging "$revit\Bohrer"
        New-Item -ItemType Directory -Force $target | Out-Null
        Get-ChildItem $output -File | Where-Object { $_.Extension -ne '.addin' } | Copy-Item -Destination $target
        Copy-Item (Join-Path $root 'src\Bohrer.Revit\Bohrer.addin') (Join-Path $staging $revit)
    }
}

$iscc = Find-Iscc
$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force $dist | Out-Null
foreach ($script in @('Bohrer.iss', 'Bohrer-Desinstalar.iss')) {
    Invoke-Step "Inno Setup: $script" {
        & $iscc /Q "/DAppVersion=$version" "/DStagingDir=$staging" "/DOutputDir=$dist" (Join-Path $root "installer\$script")
    }
}

Write-Host ''
Write-Host 'Done:' -ForegroundColor Green
Get-ChildItem $dist -Filter *.exe | ForEach-Object { Write-Host "  $($_.FullName)" }
