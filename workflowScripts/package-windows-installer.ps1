param(
    [string] $SourceDirectory = (Join-Path $PSScriptRoot '..\build\windows'),
    [string] $OutputPath = (Join-Path $PSScriptRoot '..\build\ValkyrieVO-Setup.exe'),
    [string] $Version,
    [string] $Makensis
)

$ErrorActionPreference = 'Stop'
if (-not $Version) {
    $versionPath = Join-Path $PSScriptRoot '..\unity\Assets\Resources\version.txt'
    $Version = (Get-Content -LiteralPath $versionPath -TotalCount 1).Trim()
}
if ($Version -notmatch '^[0-9A-Za-z][0-9A-Za-z.-]*$') {
    throw "Invalid installer version: $Version"
}

$sourcePath = (Resolve-Path -LiteralPath $SourceDirectory).ProviderPath
$PlayerName = if (Test-Path -LiteralPath (Join-Path $sourcePath 'valkyrievo.exe')) { 'valkyrievo' } else { 'valkyrie' }
foreach ($file in "$PlayerName.exe", 'UnityPlayer.dll',
    "${PlayerName}_Data\StreamingAssets\Narration\piper.exe",
    "${PlayerName}_Data\StreamingAssets\Narration\en_US-libritts_r-medium.onnx",
    "${PlayerName}_Data\StreamingAssets\Narration\en_US-libritts_r-medium.onnx.json") {
    if (-not (Test-Path -LiteralPath (Join-Path $sourcePath $file) -PathType Leaf)) {
        throw "Windows build is missing $file in $sourcePath"
    }
}

if (-not $Makensis) {
    $command = Get-Command makensis.exe -CommandType Application -ErrorAction SilentlyContinue
    if ($command) {
        $Makensis = $command.Source
    } else {
        $Makensis = Join-Path ([Environment]::GetEnvironmentVariable('ProgramFiles(x86)')) 'NSIS\makensis.exe'
        if (-not (Test-Path -LiteralPath $Makensis -PathType Leaf)) {
            $tools = Join-Path ([IO.Path]::GetTempPath()) 'ValkyrieVO-Tools'
            $Makensis = Join-Path $tools 'nsis-3.13\makensis.exe'
            if (-not (Test-Path -LiteralPath $Makensis -PathType Leaf)) {
                Write-Host 'Downloading portable NSIS 3.13...'
                New-Item -ItemType Directory -Force -Path $tools | Out-Null
                $archive = Join-Path $tools ('nsis-' + [guid]::NewGuid().ToString('N') + '.zip')
                $hash = 'BA63DFFC4410EE89193E1CB5A41989991BD77C61068DA17E3156D136B7B0B3D8'
                try {
                    & curl.exe -fsSL --retry 2 --max-time 60 -o $archive 'https://downloads.sourceforge.net/project/nsis/NSIS%203/3.13/nsis-3.13.zip'
                    if ($LASTEXITCODE -ne 0 -or (Get-FileHash -LiteralPath $archive).Hash -ne $hash) {
                        throw 'Portable NSIS download failed verification.'
                    }
                    Expand-Archive -LiteralPath $archive -DestinationPath $tools -Force
                } finally {
                    if (Test-Path -LiteralPath $archive) {
                        Remove-Item -LiteralPath $archive -Force
                    }
                }
            }
        }
    }
}
if (-not (Test-Path -LiteralPath $Makensis -PathType Leaf)) {
    throw "Cannot find NSIS compiler: $Makensis"
}

$destination = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputPath)
$directory = Split-Path -Parent $destination
New-Item -ItemType Directory -Force -Path $directory | Out-Null
$temporary = Join-Path $directory ('ValkyrieVO-Setup-' + [guid]::NewGuid().ToString('N') + '.tmp.exe')
$installer = Join-Path $PSScriptRoot 'valkyrievo-installer.nsi'
try {
    & $Makensis /V3 /WX "/DVERSION=$Version" "/DSOURCE_DIR=$sourcePath" "/DSOURCE_PLAYER=$PlayerName" "/DOUTPUT=$temporary" $installer
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $temporary -PathType Leaf)) {
        throw "NSIS failed to build the installer (exit code $LASTEXITCODE)"
    }

    Move-Item -LiteralPath $temporary -Destination $destination -Force
    Write-Host "Installer created: $destination"
} finally {
    if (Test-Path -LiteralPath $temporary) {
        Remove-Item -LiteralPath $temporary -Force
    }
}
