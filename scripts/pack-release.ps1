param(
    [Parameter(Mandatory = $true)]
    [string]$Version,

    [string]$PreviousManifestPath,

    [string]$PreviousManifestUrl,

    [switch]$SkipInno
)

$ErrorActionPreference = "Stop"

$RepoOwner = "DXDr1"
$RepoName = "LQAUTO"
$Runtime = "win-x64"

function Convert-ToFourPartVersion {
    param([string]$InputVersion)

    $clean = $InputVersion.Trim().TrimStart("v", "V")
    $clean = ($clean -split "-", 2)[0]
    $parts = $clean.Split(".", [System.StringSplitOptions]::RemoveEmptyEntries)

    while ($parts.Count -lt 4) {
        $parts += "0"
    }

    if ($parts.Count -gt 4) {
        $parts = $parts[0..3]
    }

    return ($parts -join ".")
}

$fourPartVersion = Convert-ToFourPartVersion $Version
$releaseTag = "v$Version"
$setupName = "LQAUTO-Setup.exe"
$patchName = "LQAUTO-Patch.zip"
$installerUrl = "https://github.com/$RepoOwner/$RepoName/releases/download/$releaseTag/LQAUTO-Setup.exe"
$patchPackageUrl = "https://github.com/$RepoOwner/$RepoName/releases/download/$releaseTag/$patchName"
$patchBaseUrl = "https://github.com/$RepoOwner/$RepoName/releases/download/$releaseTag"

if ([string]::IsNullOrWhiteSpace($PreviousManifestUrl)) {
    $PreviousManifestUrl = "https://github.com/$RepoOwner/$RepoName/releases/latest/download/version.json"
}

function Get-PatchAssetName {
    param([string]$RelativePath)

    $normalized = $RelativePath.Replace("\", "/").Trim("/")
    $builder = [System.Text.StringBuilder]::new("patch-")

    foreach ($character in $normalized.ToCharArray()) {
        if ([char]::IsLetterOrDigit($character) -or $character -eq "." -or $character -eq "_" -or $character -eq "-") {
            [void]$builder.Append($character)
        } else {
            [void]$builder.Append("-")
        }
    }

    return $builder.ToString()
}

function Get-PreviousPatchManifest {
    if (-not [string]::IsNullOrWhiteSpace($PreviousManifestPath)) {
        if (Test-Path $PreviousManifestPath) {
            Write-Host "Using previous manifest: $PreviousManifestPath" -ForegroundColor Cyan
            return Get-Content -Raw -LiteralPath $PreviousManifestPath | ConvertFrom-Json
        }

        Write-Host "Previous manifest path not found: $PreviousManifestPath" -ForegroundColor Yellow
        return $null
    }

    if ([string]::IsNullOrWhiteSpace($PreviousManifestUrl)) {
        return $null
    }

    try {
        Write-Host "Fetching previous manifest: $PreviousManifestUrl" -ForegroundColor Cyan
        return Invoke-RestMethod -Uri ($PreviousManifestUrl + "?t=" + [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()) -Headers @{ "User-Agent" = "LQAUTO-PackRelease/1.0" } -TimeoutSec 15
    } catch {
        Write-Host "Could not fetch previous manifest. Full patch assets will be generated." -ForegroundColor Yellow
        Write-Host $_.Exception.Message -ForegroundColor DarkYellow
        return $null
    }
}

$previousManifest = Get-PreviousPatchManifest
$previousFileByPath = @{}
if ($null -ne $previousManifest -and $null -ne $previousManifest.files) {
    foreach ($file in $previousManifest.files) {
        if ($null -ne $file.path -and -not [string]::IsNullOrWhiteSpace([string]$file.path)) {
            $previousFileByPath[[string]$file.path] = $file
        }
    }

    Write-Host ("Previous manifest files: {0}" -f $previousFileByPath.Count) -ForegroundColor DarkGray
}

Remove-Item -Recurse -Force .\publish, .\Releases -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force .\Releases | Out-Null

Write-Host "Publishing LQAUTO slim release..." -ForegroundColor Cyan
dotnet publish .\LQAUTO.csproj `
    -c Release `
    -r $Runtime `
    --self-contained true `
    -o .\publish `
    /p:Version=$Version `
    /p:AssemblyVersion=$fourPartVersion `
    /p:FileVersion=$fourPartVersion `
    /p:InformationalVersion=$Version `
    /p:PublishSingleFile=false `
    /p:EnableCompressionInSingleFile=false `
    /p:DebugType=None `
    /p:DebugSymbols=false `
    /p:PublishReadyToRun=false `
    /p:IncludeNativeLibrariesForSelfExtract=false

if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE. Release build aborted."
}

if (-not (Test-Path .\publish\LQAUTO.exe)) {
    throw "Publish output missing: .\publish\LQAUTO.exe. Release build aborted."
}

$forbiddenClientFiles = Get-ChildItem -Path .\publish -Recurse -File | Where-Object {
    $_.Name -match "(?i)(LQAUTO[._-]?Admin|LqAutoAdmin|ADMIN_API_KEY)" -or
    $_.FullName -match "(?i)[\\/](auth-api|tools)[\\/]"
}
if ($forbiddenClientFiles) {
    $forbiddenList = ($forbiddenClientFiles.FullName -join [Environment]::NewLine)
    throw "Forbidden admin/backend content found in client publish output:$([Environment]::NewLine)$forbiddenList"
}

Write-Host "Cleaning safe debug/designer files from publish..." -ForegroundColor Cyan

# SAFE cleanup only. Do not remove runtime assets:
# - Assets\Fonts\Clock is required by the clock font selector.
# - Assets\SFX is required by UI sounds.
# - Module templates/sounds are required by automation modules.
# - Paddle/OpenCV native files are required by MÁY TÍNH / OCR.
$safeRemovePatterns = @(
    "*.pdb",
    "*.xml",
    "createdump.exe",
    "mscordaccore.dll",
    "mscordbi.dll",
    "Avalonia.DesignerSupport.dll",
    "Avalonia.Remote.Protocol.dll",
    "System.Windows.Forms.Design.dll",
    "System.Design.dll"
)

foreach ($pattern in $safeRemovePatterns) {
    Get-ChildItem -Path .\publish -Filter $pattern -Recurse -File -ErrorAction SilentlyContinue |
        Remove-Item -Force -ErrorAction SilentlyContinue
}

function Get-InnoSetupCompilerPath {
    $isccPath = $null

    $cmd = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($null -ne $cmd -and -not [string]::IsNullOrWhiteSpace($cmd.Source)) {
        $isccPath = $cmd.Source
    }

    if ([string]::IsNullOrWhiteSpace($isccPath)) {
        $commonPaths = @(
            "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
            "${env:ProgramFiles}\Inno Setup 6\ISCC.exe",
            "${env:LOCALAPPDATA}\Programs\Inno Setup 6\ISCC.exe"
        )

        foreach ($path in $commonPaths) {
            if (Test-Path $path) {
                $isccPath = $path
                break
            }
        }
    }

    if ([string]::IsNullOrWhiteSpace($isccPath) -or -not (Test-Path $isccPath)) {
        throw "Inno Setup compiler not found. Install Inno Setup 6: winget install JRSoftware.InnoSetup"
    }

    return $isccPath
}

function Invoke-InnoSetupBuild {
    param(
        [string]$CompilerPath,
        [string]$ScriptPath,
        [string]$Description
    )

    $issPath = $ScriptPath
    if (-not (Test-Path $issPath)) {
        throw "Installer script not found: $issPath"
    }

    Write-Host $Description -ForegroundColor Cyan
    Write-Host "Using Inno Setup: $CompilerPath" -ForegroundColor DarkGray
    & $CompilerPath $issPath "/DMyAppVersion=$Version"
    if ($LASTEXITCODE -ne 0) {
        throw "Inno Setup build failed with exit code $LASTEXITCODE. Release build aborted."
    }
}

$isccPath = $null
if (-not $SkipInno) {
    $isccPath = Get-InnoSetupCompilerPath

    Invoke-InnoSetupBuild `
        -CompilerPath $isccPath `
        -ScriptPath ".\Installer\LQAUTO.iss" `
        -Description "Building full setup with install-folder selection..."

    if (-not (Test-Path .\Releases\LQAUTO-Setup.exe)) {
        throw "Installer output missing: .\Releases\LQAUTO-Setup.exe. Release build aborted."
    }
}

Write-Host "Preparing patch stage and file manifest..." -ForegroundColor Cyan
$releaseRoot = (Resolve-Path ".\Releases").Path
$patchStageDir = Join-Path $releaseRoot "patch-stage"
$patchAssetsDir = Join-Path $patchStageDir "patch-assets"
if (Test-Path $patchStageDir) {
    Remove-Item -LiteralPath $patchStageDir -Recurse -Force
}
New-Item -ItemType Directory -Force $patchAssetsDir | Out-Null

$publishRoot = (Resolve-Path ".\publish").Path
$files = New-Object System.Collections.Generic.List[object]
$changedPatchCount = 0
$reusedPatchCount = 0

Get-ChildItem -Path .\publish -Recurse -File | Sort-Object FullName | ForEach-Object {
    $relativePath = $_.FullName.Substring($publishRoot.Length + 1).Replace("\", "/")
    $hash = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()

    $previousFile = $previousFileByPath[$relativePath]
    $previousHash = if ($null -ne $previousFile -and $null -ne $previousFile.sha256) { ([string]$previousFile.sha256).ToLowerInvariant() } else { "" }

    if ($previousHash -eq $hash) {
        $reusedPatchCount++
        $assetName = ""
    } else {
        $changedPatchCount++
        # Content-addressed names avoid collisions between normalized file paths.
        # Identical files may safely share the same ZIP asset.
        $assetName = "patch-$hash"
        $patchTargetPath = Join-Path $patchAssetsDir $assetName
        Copy-Item -LiteralPath $_.FullName -Destination $patchTargetPath -Force
    }

    $files.Add([ordered]@{
        path = $relativePath
        sha256 = $hash
        size = $_.Length
        assetName = $assetName
    }) | Out-Null
}

$currentPaths = @($files | ForEach-Object { [string]$_.path })
$deletedFiles = @(
    $previousFileByPath.Keys |
        Where-Object { $currentPaths -notcontains [string]$_ } |
        Sort-Object
)

Write-Host ("Files removed from previous release: {0}" -f $deletedFiles.Count) -ForegroundColor Cyan

Write-Host ("Patch files changed: {0}; unchanged from previous release: {1}" -f $changedPatchCount, $reusedPatchCount) -ForegroundColor Cyan

if ($changedPatchCount -eq 0) {
    Set-Content -LiteralPath (Join-Path $patchAssetsDir ".empty") -Value "No changed files in this release." -Encoding utf8
}

$patchPackagePath = Join-Path $releaseRoot $patchName
Write-Host "Creating changed-files ZIP patch..." -ForegroundColor Cyan
Compress-Archive -Path (Join-Path $patchStageDir "*") -DestinationPath $patchPackagePath -CompressionLevel Optimal -Force
$patchPackageSha256 = (Get-FileHash -LiteralPath $patchPackagePath -Algorithm SHA256).Hash.ToLowerInvariant()
$patchPackageSize = (Get-Item -LiteralPath $patchPackagePath).Length

Write-Host "Writing auto-update manifest..." -ForegroundColor Cyan
$manifest = [ordered]@{
    version = $Version
    # Setup is a separate new-install artifact. Auto-update must use only the ZIP patch.
    installerUrl = ""
    patchInstallerUrl = ""
    patchInstallerSha256 = ""
    patchInstallerSize = 0
    packageUrl = $patchPackageUrl
    packageSha256 = $patchPackageSha256
    packageSize = $patchPackageSize
    patchBaseUrl = $patchBaseUrl
    notes = "LQAUTO $Version"
    files = $files
    deletedFiles = $deletedFiles
}
$manifestJson = $manifest | ConvertTo-Json -Depth 3
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
[System.IO.File]::WriteAllText((Resolve-Path ".\Releases").Path + "\version.json", $manifestJson, $utf8NoBom)

# Staging is an internal build artifact and must never be uploaded with a client release.
Remove-Item -LiteralPath $patchStageDir -Recurse -Force

Write-Host ""
Write-Host "Done." -ForegroundColor Green
Write-Host ("Upload these files in .\Releases to GitHub Release tag v{0}:" -f $Version) -ForegroundColor Yellow
Write-Host "  - version.json" -ForegroundColor Green
Write-Host "  - $patchName" -ForegroundColor Green
Write-Host "Keep for new installs only (the updater never downloads this):" -ForegroundColor Yellow
Write-Host "  - $setupName" -ForegroundColor Green
Write-Host "Do NOT upload patch-stage, source zip, publish folder, bin, obj, pdb, nupkg, RELEASES, or Velopack setup files." -ForegroundColor Yellow
