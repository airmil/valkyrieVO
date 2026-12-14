# build.ps1
# PowerShell Build Script for Valkyrie

$ErrorActionPreference = "Stop"
$ScriptRoot = $PSScriptRoot
if ((Split-Path $ScriptRoot -Leaf) -eq "workflowScripts") {
    $ScriptRoot = Split-Path $ScriptRoot -Parent
}

# -----------------------------------------------------------------------------
# Helper Functions
# -----------------------------------------------------------------------------

function Write-Log {
    param (
        [string]$Message,
        [string]$Level = "INFO",
        [string]$Color = "White"
    )
    $Timestamp = Get-Date -Format "HH:mm:ss.ff"
    Write-Host "[$Timestamp] [$Level] $Message" -ForegroundColor $Color
}

function Invoke-CommandChecked {
    param (
        [scriptblock]$Command,
        [string]$ErrorMessage = "Command failed",
        [string]$LogFile = $null
    )

    try {
        & $Command
        if ($LASTEXITCODE -ne 0) {
            throw "$ErrorMessage (Exit Code: $LASTEXITCODE)"
        }
    }
    catch {
        Write-Log "ERROR: $_" -Level "ERROR" -Color "Red"
        if (![string]::IsNullOrEmpty($LogFile) -and (Test-Path $LogFile)) {
            Write-Log "Dumping log file: $LogFile" -Level "ERROR" -Color "Yellow"
            Get-Content $LogFile | Write-Host
        }
        exit 1
    }
}

function Test-PathOrExit {
    param (
        [string]$Path,
        [string]$Name
    )
    if (-not (Test-Path $Path)) {
        Write-Log "ERROR: $Name path not found: $Path" -Level "ERROR" -Color "Red"
        exit 1
    }
}

function Build-Unity {
    param (
        [string]$PlatformName,
        [string]$OutputPath,
        [string]$LogFile,
        [string]$BuildTarget, # Optional: For -buildTarget
        [string]$BuildMethod, # Optional: For -executeMethod
        [string]$BuildPlayerOption, # Optional: e.g. -buildWindowsPlayer
        [string]$UnityProject,
        [string]$UnityExe
    )

    Write-Log "Building for $PlatformName..."

    # Construct arguments dynamically
    $UnityArgs = @("-batchmode", "-quit", "-projectPath", $UnityProject)

    if (![string]::IsNullOrEmpty($BuildTarget)) {
        $UnityArgs += "-buildTarget"
        $UnityArgs += $BuildTarget
    }

    if (![string]::IsNullOrEmpty($BuildPlayerOption)) {
        $UnityArgs += $BuildPlayerOption
        $UnityArgs += $OutputPath
    }

    if (![string]::IsNullOrEmpty($BuildMethod)) {
        $UnityArgs += "-executeMethod"
        $UnityArgs += $BuildMethod
        $UnityArgs += "+buildlocation"
        $UnityArgs += $OutputPath
    }

    # Add log file argument
    $UnityArgs += "-logFile"
    $UnityArgs += $LogFile

    Write-Log "Running Unity with args: $UnityArgs"

    $ProcessInfo = [System.Diagnostics.ProcessStartInfo]::new($UnityExe)
    $ProcessInfo.UseShellExecute = $false
    foreach ($Argument in $UnityArgs) { $ProcessInfo.ArgumentList.Add($Argument) }
    $UnityProcess = [System.Diagnostics.Process]::Start($ProcessInfo)
    $UnityProcess.WaitForExit()

    if ($UnityProcess.ExitCode -ne 0) {
        Write-Log "Unity $PlatformName Build Failed (Exit Code: $($UnityProcess.ExitCode))" -Level "ERROR" -Color "Red"
        if (Test-Path $LogFile) {
            Write-Log "Dumping log file: $LogFile" -Level "ERROR" -Color "Yellow"
            Get-Content $LogFile | Write-Host
        }
        else {
            Write-Log "Log file not found at $LogFile" -Level "ERROR" -Color "Red"
        }
        exit 1
    }

    Write-Log "$PlatformName build completed. Log: $LogFile"
}

# -----------------------------------------------------------------------------
# Sub-Methods
# -----------------------------------------------------------------------------

function Get-BuildVersion {
    param ([string]$ScriptRoot)
    $VersionFile = Join-Path $ScriptRoot "unity\Assets\Resources\version.txt"
    if (Test-Path $VersionFile) {
        $versionLines = Get-Content $VersionFile
        # Use only the first line (version number), ignore second line (BETA/MAJOR)
        $Version = $versionLines[0].Trim()
        return $Version
    }
    else {
        Write-Log "ERROR: Version file not found at $VersionFile" -Level "ERROR" -Color "Red"
        exit 1
    }
}

function Get-BuildConfiguration {
    $Config = @{
        BuildWindows = if ($env:BUILD_WINDOWS) { $env:BUILD_WINDOWS } else { "true" }
        BuildMac     = if ($env:BUILD_MAC) { $env:BUILD_MAC } else { "true" }
        BuildLinux   = if ($env:BUILD_LINUX) { $env:BUILD_LINUX } else { "true" }
        BuildAndroid = if ($env:BUILD_ANDROID) { $env:BUILD_ANDROID } else { "true" }
        BuildIOS     = $env:BUILD_IOS -eq "true"
    }

    Write-Log "--- Build Configuration ---" -Color "Cyan"
    $Config.Keys | ForEach-Object { Write-Log ("{0}: {1}" -f $_, $Config[$_]) }

    return $Config
}

function Setup-Environment {
    param ([hashtable]$Config, [string]$ScriptRoot)

    # Android Environment
    if ($Config.BuildAndroid -eq "true") {
        Write-Log "Checking Android Environment..."

        $JdkHome = if ($env:JDK_HOME) { $env:JDK_HOME } elseif ($env:JAVA_HOME) { $env:JAVA_HOME } else { "$env:ProgramFiles\RedHat\java-1.8.0-openjdk-1.8.0.212-3" }
        Test-PathOrExit $JdkHome "JDK_HOME"
        $env:JDK_HOME = $JdkHome

        $AndroidSdkRoot = if ($env:ANDROID_SDK_ROOT) { $env:ANDROID_SDK_ROOT } else { "$env:LOCALAPPDATA\Android\Sdk" }
        Test-PathOrExit $AndroidSdkRoot "ANDROID_SDK_ROOT"
        $env:ANDROID_SDK_ROOT = $AndroidSdkRoot

        $AndroidBuildTools = if ($env:ANDROID_BUILD_TOOLS) { $env:ANDROID_BUILD_TOOLS } else { Join-Path $AndroidSdkRoot "build-tools\28.0.3" }
        Test-PathOrExit $AndroidBuildTools "ANDROID_BUILD_TOOLS"
        $env:ANDROID_BUILD_TOOLS = $AndroidBuildTools

        Write-Log "Android Environment OK."
    }

    # Unity Editor
    $UnityEditorHome = if ($env:UNITY_EDITOR_HOME) { $env:UNITY_EDITOR_HOME } else { "$env:ProgramFiles\Unity\Editor" }
    Test-PathOrExit $UnityEditorHome "UNITY_EDITOR_HOME"

    $UnityExe = Join-Path $UnityEditorHome "Unity.exe"
    if (-not (Test-Path $UnityExe)) {
        Write-Log "ERROR: Unity.exe not found at $UnityExe" -Level "ERROR" -Color "Red"
        exit 1
    }
    Write-Log "Unity Executable found: $UnityExe"

    # Visual Studio (MSBuild)
    $VsPath = Get-ChildItem "$env:ProgramFiles\Microsoft Visual Studio\*" -Directory | Select-Object -First 1 -ExpandProperty FullName
    if (-not $VsPath) {
        Write-Log "ERROR: Visual Studio installation not found." -Level "ERROR" -Color "Red"
        exit 1
    }
    Write-Log "Using Visual Studio path: $VsPath"

    # SetVersion Path
    $SetVersionPath = Join-Path $ScriptRoot "libraries\SetVersion\bin\Release"
    Write-Log "SetVersion Path: $SetVersionPath"

    # Update PATH
    $env:PATH = "$env:PATH;$JdkHome\bin;$UnityEditorHome;$env:ProgramFiles\7-Zip;$VsPath\Community\MSBuild\Current\Bin\;${env:ProgramFiles(x86)}\NSIS;$SetVersionPath;$AndroidBuildTools;$env:localappdata\NuGet;$env:ProgramFiles\Git\bin"
    Write-Log "Updated PATH: $env:PATH"

    return $UnityExe
}

function Initialize-BuildDirectories {
    param ([string]$ScriptRoot, [string]$Version)

    Write-Log "Cleaning up previous builds..."
    $BuildDir = Join-Path $ScriptRoot "build"
    $DirsToClean = @("android", "batch", "batchMac", "batchLinux", "macos", "win", "linux", "ios")

    foreach ($Dir in $DirsToClean) {
        $Path = Join-Path $BuildDir $Dir
        if (Test-Path $Path) { Remove-Item $Path -Recurse -Force -ErrorAction SilentlyContinue }
    }
    if (Test-Path "$BuildDir\valkyrievo-android-$Version.apk") { Remove-Item "$BuildDir\valkyrievo-android-$Version.apk" -Force }

    Write-Log "Creating build directories..."
    New-Item -ItemType Directory -Force -Path "$BuildDir\batch\valkyrievo_Data\content" | Out-Null
    New-Item -ItemType Directory -Force -Path "$BuildDir\batchMac\valkyrievo.app\Contents" | Out-Null
    New-Item -ItemType Directory -Force -Path "$BuildDir\batchLinux\valkyrievo-linux-$Version\valkyrievo_Data\content" | Out-Null
    New-Item -ItemType Directory -Force -Path "$BuildDir\win" | Out-Null
    New-Item -ItemType Directory -Force -Path "$BuildDir\macos\valkyrievo.app" | Out-Null
    New-Item -ItemType Directory -Force -Path "$BuildDir\linux" | Out-Null

    return $BuildDir
}

function Install-Dependencies {
    param ([string]$ScriptRoot)

    Write-Log "Restoring NuGet packages..."
    if (-not (Get-Command nuget -ErrorAction SilentlyContinue)) {
        Write-Log "Installing NuGet..."
        Invoke-CommandChecked { winget install -q Microsoft.NuGet -l "$env:localappdata\NuGet" --accept-source-agreements --accept-package-agreements } "Winget install failed"
    }
    else {
        Write-Log "NuGet already installed."
    }
    Write-Log "Restoring NuGet packages..."
    Invoke-CommandChecked { nuget restore "$ScriptRoot\libraries\libraries.sln" } "NuGet restore failed"
}

function Build-Libraries {
    param ([string]$ScriptRoot)

    Write-Log "Building libraries..."
    Invoke-CommandChecked { msbuild "$ScriptRoot\libraries\libraries.sln" /nologo /p:Configuration="Release" /p:NoWarn=0108 } "MSBuild failed"
    Write-Log "Libraries built."

    Write-Log "Updating version info..."
    Invoke-CommandChecked { & "SetVersion" $ScriptRoot } "SetVersion failed"

    if (Test-Path "$ScriptRoot\unity\Assets\Plugins\UnityEngine.dll") {
        Remove-Item "$ScriptRoot\unity\Assets\Plugins\UnityEngine.dll" -Force
    }
}

function Package-Artifacts {
    param ([string]$BuildDir, [string]$Version, [hashtable]$Config)

    Write-Log "Copying licenses..."
    Copy-Item "LICENSE" "$BuildDir\batch\LICENSE.txt"
    Copy-Item "NOTICE" "$BuildDir\batch\NOTICE.txt"
    Copy-Item ".NET-Ogg-Vorbis-Encoder-LICENSE" "$BuildDir\batch\.NET-Ogg-Vorbis-Encoder-LICENSE.txt"
    Copy-Item "dotnetzip-license.rtf" "$BuildDir\batch"

    Write-Log "Duplicating licenses to macOS/Linux..."
    Copy-Item "$BuildDir\batch\*" "$BuildDir\batchMac\valkyrievo.app" -Recurse -Force
    Copy-Item "$BuildDir\batch\*" "$BuildDir\batchLinux\valkyrievo-linux-$Version" -Recurse -Force

    Write-Log "Packaging builds..."
    Copy-Item "$BuildDir\win\*" "$BuildDir\batch" -Recurse -Force
    Copy-Item "$BuildDir\macos\*" "$BuildDir\batchMac" -Recurse -Force
    Copy-Item "$BuildDir\linux\*" "$BuildDir\batchLinux\valkyrievo-linux-$Version" -Recurse -Force

    Write-Log "Removing old packages..."
    Remove-Item "$BuildDir\valkyrievo-windows-$Version.zip" -ErrorAction SilentlyContinue
    Remove-Item "$BuildDir\valkyrievo-windows-$Version.7z" -ErrorAction SilentlyContinue
    Remove-Item "$BuildDir\valkyrievo-macos-$Version.tar.gz" -ErrorAction SilentlyContinue
    Remove-Item "$BuildDir\valkyrievo-linux-$Version.tar.gz" -ErrorAction SilentlyContinue

    if ($Config.BuildWindows -eq "true") {
        Write-Log "Zipping Windows build..."
        Invoke-CommandChecked { 7z a "$BuildDir\valkyrievo-windows-$Version.7z" "$BuildDir\batch\*" -r } "7z Windows 7z failed"
        Invoke-CommandChecked { 7z a "$BuildDir\valkyrievo-windows-$Version.zip" "$BuildDir\batch\*" -r } "7z Windows zip failed"
    }

    if ($Config.BuildMac -eq "true") {
        Write-Log "Compressing macOS build..."
        Invoke-CommandChecked {
            python "$PSScriptRoot\package-desktop.py" mac "$BuildDir\batchMac\valkyrievo.app" "$BuildDir\valkyrievo-macos-$Version.tar.gz"
        } "macOS packaging failed"
    }

    if ($Config.BuildLinux -eq "true") {
        Write-Log "Compressing Linux build..."
        $LinuxStage = "$BuildDir\batchLinux\valkyrievo-linux-$Version"
        & "$PSScriptRoot\prepare-narration.ps1" -TargetPlatform Linux -Destination "$LinuxStage\valkyrievo_Data\StreamingAssets\Narration"
        Invoke-CommandChecked {
            python "$PSScriptRoot\package-desktop.py" linux $LinuxStage "$BuildDir\valkyrievo-linux-$Version.tar.gz"
        } "Linux packaging failed"
    }


}

# -----------------------------------------------------------------------------
# Main Execution Flow
# -----------------------------------------------------------------------------

Write-Log "--- Starting Build Process ---" -Color "Cyan"

$Version = Get-BuildVersion -ScriptRoot $ScriptRoot
Write-Log "Internal Version: $Version" -Color "Green"

if ($env:PACKAGE_VERSION) {
    $OutputVersion = $env:PACKAGE_VERSION
    Write-Log "Output Version (Overridden): $OutputVersion" -Color "Magenta"
}
else {
    $OutputVersion = $Version
    Write-Log "Output Version: $OutputVersion" -Color "Green"
}

$Config = Get-BuildConfiguration

$UnityExe = Setup-Environment -Config $Config -ScriptRoot $ScriptRoot

$BuildDir = Initialize-BuildDirectories -ScriptRoot $ScriptRoot -Version $OutputVersion

Install-Dependencies -ScriptRoot $ScriptRoot

Build-Libraries -ScriptRoot $ScriptRoot

# Unity Builds
Write-Log "--- Starting Unity Builds ---" -Color "Cyan"
$UnityProject = Join-Path $ScriptRoot "unity"
$UnityProject = Join-Path $ScriptRoot "unity"

if ($Config.BuildWindows -eq "true") {
    Build-Unity -PlatformName "Windows" `
        -OutputPath "$BuildDir\win\valkyrievo.exe" `
        -LogFile "$BuildDir\Editor_valkyrie-windows.log" `
        -BuildPlayerOption "-buildWindowsPlayer" `
        -UnityProject $UnityProject `
        -UnityExe $UnityExe
    & "$ScriptRoot\workflowScripts\prepare-narration.ps1" -Destination "$BuildDir\win\valkyrievo_Data\StreamingAssets\Narration"
}

if ($Config.BuildMac -eq "true") {
    Build-Unity -PlatformName "macOS" `
        -OutputPath "$BuildDir\macos\valkyrievo.app" `
        -LogFile "$BuildDir\Editor_valkyrie-macos.log" `
        -BuildTarget "OSXUniversal" `
        -BuildPlayerOption "-buildOSXUniversalPlayer" `
        -UnityProject $UnityProject `
        -UnityExe $UnityExe
}

if ($Config.BuildLinux -eq "true") {
    Build-Unity -PlatformName "Linux" `
        -OutputPath "$BuildDir\linux\valkyrievo" `
        -LogFile "$BuildDir\Editor_valkyrie-linux.log" `
        -BuildTarget "Linux64" `
        -BuildPlayerOption "-buildLinux64Player" `
        -UnityProject $UnityProject `
        -UnityExe $UnityExe
}

if ($Config.BuildAndroid -eq "true") {
    $ApkPath = "$BuildDir\android\valkyrievo-android.apk"

    Build-Unity -PlatformName "Android" `
        -OutputPath $ApkPath `
        -LogFile "$BuildDir\Editor_valkyrie-android.log" `
        -BuildTarget "Android" `
        -BuildMethod "PerformBuild.CommandLineBuildAndroid" `
        -UnityProject $UnityProject `
        -UnityExe $UnityExe

    Write-Log "Aligning and signing APK..."
    $AlignedApk = "$BuildDir\android\valkyrievo-aligned.apk"
    $SignedApk = "$BuildDir\valkyrievo-android-$OutputVersion.apk"
    $Keystore = Join-Path $UnityProject "user.keystore"
    Invoke-CommandChecked { zipalign -f 4 $ApkPath $AlignedApk } "Zipalign failed"
    Invoke-CommandChecked {
        apksigner sign --ks $Keystore --ks-key-alias com.bruce.valkyrie --ks-pass pass:valkyrie --key-pass pass:valkyrie --out $SignedApk $AlignedApk
    } "APK signing failed"
    Invoke-CommandChecked { apksigner verify --verbose $SignedApk } "APK signature verification failed"
    Write-Log "Android post-processing complete."
}

if ($Config.BuildIOS) {
    $XcodeProject = "$BuildDir\ios\ValkyrieVO"
    Build-Unity -PlatformName "iOS" `
        -OutputPath $XcodeProject `
        -LogFile "$BuildDir\Editor_valkyrie-ios.log" `
        -BuildTarget "iOS" `
        -BuildMethod "PerformBuild.CommandLineBuildIOS" `
        -UnityProject $UnityProject `
        -UnityExe $UnityExe

    if (-not (Test-Path "$XcodeProject\Unity-iPhone.xcodeproj\project.pbxproj")) {
        throw "Unity did not export the iOS Xcode project."
    }
    $XcodeZip = "$BuildDir\valkyrievo-ios-xcode-$OutputVersion.zip"
    Remove-Item -LiteralPath $XcodeZip -ErrorAction SilentlyContinue
    Invoke-CommandChecked { 7z a -tzip $XcodeZip $XcodeProject } "iOS Xcode project packaging failed"
}

Package-Artifacts -BuildDir $BuildDir -Version $OutputVersion -Config $Config

if ($Config.BuildWindows -eq "true") {
    $Installer = Join-Path $BuildDir "ValkyrieVO-Setup.exe"
    & "$ScriptRoot\workflowScripts\package-windows-installer.ps1" -SourceDirectory "$BuildDir\batch" -OutputPath $Installer -Version $OutputVersion
    Copy-Item -LiteralPath $Installer -Destination "$BuildDir\valkyrievo-windows-$OutputVersion.exe" -Force
}

Write-Log "--- Build Process Complete ---" -Color "Green"
