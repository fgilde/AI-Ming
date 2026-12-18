param(
    [string]$version,
    [string]$incVersion,
    # For testing this script: another build script and another output folder.
    [string]$BuildScript,
    [string]$PublishDir
)

# Builds a release like build.ps1, but keeps what you have set up in the built apps:
# build.ps1 empties publish\cuda and publish\directml, and with them their bin\ folders
# (configs, anti-recoil configs, models, labels, images). This script copies those bin\ folders
# away first, runs build.ps1, and puts them back into the new output.
#
# - Your files win: a file that is in your bin\ and in the new build keeps YOUR content.
#   Files only the new build has (a new default config, a new model) stay.
# - The release zips are written by build.ps1 before your files come back, so they stay clean.
# - If the build fails, your bin\ folders are put back all the same.
#
# Call: powershell -ExecutionPolicy Bypass -File .\tools\local_build.ps1   (same arguments as build.ps1)

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Definition
$repoRoot  = Split-Path -Parent $scriptDir
if (-not $BuildScript) { $BuildScript = Join-Path $scriptDir "build.ps1" }
if (-not $PublishDir)  { $PublishDir  = Join-Path $repoRoot "publish" }
# Next to the publish folder, not in it: build.ps1 deletes the whole publish folder.
$keepDir  = Join-Path (Split-Path -Parent $PublishDir) ".kept_bin"
$variants = @("cuda", "directml")

# A running app holds its files open: the build could then only half empty the folder.
$running = @(Get-Process | Where-Object { $_.Path -and $_.Path.StartsWith($PublishDir, [StringComparison]::OrdinalIgnoreCase) })
if ($running.Count -gt 0) {
    throw "Close the app first, it runs from the publish folder: $(($running | ForEach-Object { $_.Path }) -join ', ')"
}

# A kept copy from a run that was interrupted is older than what is in the folders now, but it may be
# the only copy: never overwrite it silently.
if (Test-Path $keepDir) {
    throw "$keepDir still exists from an interrupted run. Check it, copy back what you need, then delete it."
}

foreach ($variant in $variants) {
    $bin = Join-Path $PublishDir "$variant\bin"
    if (Test-Path $bin) {
        $target = Join-Path $keepDir $variant
        # A copy that fails must stop everything before the build empties the folder.
        New-Item -ItemType Directory -Force $target -ErrorAction Stop | Out-Null
        Copy-Item $bin -Destination $target -Recurse -Force -ErrorAction Stop
        Write-Host "Kept $bin"
    }
}

$buildArgs = @{}
if ($version)    { $buildArgs.version = $version }
if ($incVersion) { $buildArgs.incVersion = $incVersion }
try {
    & $BuildScript @buildArgs
}
finally {
    $restored = $true
    foreach ($variant in $variants) {
        $kept = Join-Path $keepDir "$variant\bin"
        if (-not (Test-Path $kept)) { continue }
        $target = Join-Path $PublishDir $variant
        try {
            New-Item -ItemType Directory -Force $target -ErrorAction Stop | Out-Null
            Copy-Item $kept -Destination $target -Recurse -Force -ErrorAction Stop
            Write-Host "Put back $target\bin"
        }
        catch {
            $restored = $false
            Write-Host "ERROR: could not put back $kept -> $target : $_"
        }
    }
    # The kept copy goes only when everything is back where it belongs.
    if ($restored -and (Test-Path $keepDir)) { Remove-Item $keepDir -Recurse -Force }
    elseif (-not $restored) { Write-Host "Your files are still in $keepDir" }
}
