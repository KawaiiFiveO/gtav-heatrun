# Builds RadarDetector and RivalCars, and copies them to the game folders in GameDir.props: GameDir, then EnhancedGameDir if set.
# Usage: .\deploy.ps1 [-LegacyOnly] [-EnhancedOnly] [-DetectorOnly] [-Probe]
# -DetectorOnly deploys Radar Detector without Rival Cars.
# -Probe deploys the test script in references/probe-heat/ in place of the mods.

param(
    [switch]$LegacyOnly,
    [switch]$EnhancedOnly,
    [switch]$DetectorOnly,
    [switch]$Probe
)

$projects = if ($Probe) { @("references/probe-heat") } elseif ($DetectorOnly) { @("RadarDetector") } else { @("RadarDetector", "RivalCars") }

foreach ($name in $projects) {
    $project = Join-Path $PSScriptRoot $name
    if (-not (Test-Path $project)) { throw "Project folder not found: $project" }
    Push-Location $project
    try {
        if ($LegacyOnly) {
            dotnet build -c Release -t:Deploy
        }
        elseif ($EnhancedOnly) {
            dotnet build -c Release -t:Deploy -p:Edition=Enhanced
        }
        else {
            dotnet build -c Release -t:DeployAll
        }
        if ($LASTEXITCODE -ne 0) { throw "Deploy failed" }
    }
    finally {
        Pop-Location
    }
}
