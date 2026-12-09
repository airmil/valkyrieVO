param(
    [Parameter(Mandatory = $true)]
    [string] $Destination,
    [ValidateSet('Windows', 'Linux')]
    [string] $TargetPlatform = 'Windows',
    [string] $CacheDirectory = (Join-Path ([IO.Path]::GetTempPath()) 'ValkyrieVO-Piper')
)

$ErrorActionPreference = 'Stop'
$release = '2023.11.14-2'
$model = 'en_US-libritts_r-medium'
$modelUrl = 'https://huggingface.co/rhasspy/piper-voices/resolve/v1.0.0/en/en_US/libritts_r/medium'

function Get-VoiceAsset {
    param([string] $Name, [string] $Url, [string] $Sha256)

    $file = Join-Path $CacheDirectory $Name
    if (-not (Test-Path -LiteralPath $file) -or
        ($Sha256 -and (Get-FileHash -LiteralPath $file).Hash -ne $Sha256)) {
        $download = "$file.download"
        & curl --fail --silent --show-error --location --retry 2 --max-time 180 --output $download $Url
        if ($LASTEXITCODE -ne 0) { throw "Could not download narration asset $Name" }
        if ($Sha256 -and (Get-FileHash -LiteralPath $download).Hash -ne $Sha256) {
            throw "Unexpected checksum for narration asset $Name"
        }
        Move-Item -LiteralPath $download -Destination $file -Force
    }
    return $file
}

New-Item -ItemType Directory -Force -Path $CacheDirectory, $Destination | Out-Null
$voice = Get-VoiceAsset "$model.onnx" "$modelUrl/$model.onnx" '10BB85E071D616FCF4071F369F1799D0491492AB3C5D552EC19FB548FAC13195'
$config = Get-VoiceAsset "$model.onnx.json" "$modelUrl/$model.onnx.json" 'B471DC60D2D8335E819C393D196D6FBF792817F40051257B269878505BC9AFB3'
$card = Get-VoiceAsset 'MODEL_CARD' "$modelUrl/MODEL_CARD" '0CCDE6927E5BB4D743F4EA39618A9387BA18CCA3351220A8A9CFDBC68B30FCB9'
$license = Get-VoiceAsset 'Piper-LICENSE.txt' "https://raw.githubusercontent.com/rhasspy/piper/$release/LICENSE.md"

$releaseUrl = "https://github.com/rhasspy/piper/releases/download/$release"
if ($TargetPlatform -eq 'Linux') {
    $archive = Get-VoiceAsset 'piper_linux_x86_64.tar.gz' "$releaseUrl/piper_linux_x86_64.tar.gz" 'A50CB45F355B7AF1F6D758C1B360717877BA0A398CC8CBE6D2A7A3A26E225992'
    Copy-Item -LiteralPath $archive -Destination $Destination -Force
} else {
    $archive = Get-VoiceAsset 'piper.zip' "$releaseUrl/piper_windows_amd64.zip" 'F3C58906402B24F3A96D92145F58ACBA6D86C9B5DB896D207F78DC80811EFCEA'
    Expand-Archive -LiteralPath $archive -DestinationPath $CacheDirectory -Force
    Get-ChildItem -LiteralPath (Join-Path $CacheDirectory 'piper') |
        Copy-Item -Destination $Destination -Recurse -Force
}
Copy-Item -LiteralPath $voice, $config, $card, $license -Destination $Destination -Force
@'
Piper 2023.11.14-2 and its bundled dependencies
https://github.com/rhasspy/piper/tree/2023.11.14-2
https://github.com/rhasspy/piper-phonemize
https://github.com/espeak-ng/espeak-ng
https://github.com/microsoft/onnxruntime

Piper LibriTTS-R English voice
https://huggingface.co/rhasspy/piper-voices/tree/v1.0.0/en/en_US/libritts_r/medium
LibriTTS-R dataset by Yuma Koizumi et al., CC BY 4.0
https://www.openslr.org/141/
'@ | Set-Content -LiteralPath (Join-Path $Destination 'Narration-NOTICE.txt') -Encoding UTF8
