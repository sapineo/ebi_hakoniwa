param(
    [string]$Player = "Builds/Playtest/EbiHakoniwa.exe",
    [string]$Output = "Logs/Portrait"
)
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing
$dir = (New-Item -ItemType Directory -Force -Path $Output).FullName
$assembly = Join-Path (Split-Path -Parent (Resolve-Path -LiteralPath $Player).Path) "EbiHakoniwa_Data/Managed/EbiHakoniwa.Presentation.dll"
if (![Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($assembly)).Contains("CaptureHarness")) {
    throw "Use a Windows Playtest build with EBI_CAPTURE"
}
$start = [DateTime]::UtcNow
$argsList = "-screen-fullscreen 0 -screen-width 720 -screen-height 1280 -captureOffscreen -portraitHud -captureMilestone3Dir ""$dir"" -logFile ""$dir/portrait.log"""
$process = Start-Process -FilePath (Resolve-Path -LiteralPath $Player).Path -ArgumentList $argsList -WindowStyle Hidden -Wait -PassThru
if ($process.ExitCode -ne 0) { throw "Capture failed ($($process.ExitCode))" }
foreach ($name in "portrait.png","portrait-en.png") {
    $file = Get-Item -LiteralPath (Join-Path $dir $name)
    if ($file.LastWriteTimeUtc -lt $start) { throw "Stale capture $name" }
    $image = [Drawing.Bitmap]::new($file.FullName)
    try {
        if ($image.Width -ne 720 -or $image.Height -ne 1280) { throw "Invalid portrait dimensions $name" }
        $colors = [Collections.Generic.HashSet[int]]::new()
        for ($y=120; $y -lt 290; $y+=5) {
            for ($x=12; $x -lt 708; $x+=5) {
                [void]$colors.Add($image.GetPixel($x,$y).ToArgb())
            }
        }
        if ($colors.Count -lt 10) { throw "Empty HUD $name" }
        Write-Output "$name 720x1280"
    } finally {
        $image.Dispose()
    }
}
