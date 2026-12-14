# Builds RadarDetector and copies it to the game folders in GameDir.props: GameDir, then EnhancedGameDir if set.
# Usage: .\deploy.ps1 [-LegacyOnly] [-EnhancedOnly] [-Probe]
# -Probe deploys the step 1 test script in references/probe/ in place of the mod.

param(
    [switch]$LegacyOnly,
    [switch]$EnhancedOnly,
    [switch]$Probe
)

$project = if ($Probe) { Join-Path $PSScriptRoot "references/probe" } else { Join-Path $PSScriptRoot "RadarDetector" }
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
