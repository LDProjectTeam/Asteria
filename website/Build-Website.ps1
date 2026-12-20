[CmdletBinding()]
param([switch]$UsePublishedRelease)
$ErrorActionPreference = 'Stop'
$siteRoot = $PSScriptRoot
$projectRoot = Split-Path $siteRoot -Parent
$distPath = Join-Path $siteRoot 'dist'
$installerDir = Join-Path $projectRoot 'artifacts/installer'
$appProject = Join-Path $projectRoot 'src/Asteria.App/Asteria.App.csproj'
$setupScript = Join-Path $projectRoot 'installer/Asteria.iss'

function Copy-WebsiteFiles {
    if (Test-Path -LiteralPath $distPath) {
        $resolvedDist = (Resolve-Path -LiteralPath $distPath).Path
        $resolvedSite = (Resolve-Path -LiteralPath $siteRoot).Path
        if (-not $resolvedDist.StartsWith($resolvedSite + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
            throw "Refusing to clear output outside the website directory: $resolvedDist"
        }
        Remove-Item -LiteralPath $resolvedDist -Recurse -Force
    }
    $siteFiles = @(Get-ChildItem -LiteralPath $siteRoot -Recurse -File -Force | Where-Object {
        $_.Name -notin @('Build-Website.ps1', 'Serve-Website.ps1', 'Test-Website.ps1', 'README.md', 'SEO.md')
    })
    New-Item -ItemType Directory -Path $distPath | Out-Null
    foreach ($sourceFile in $siteFiles) {
        $relativePath = $sourceFile.FullName.Substring($siteRoot.Length).TrimStart([char[]]@([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar))
        $destinationPath = Join-Path $distPath $relativePath
        New-Item -ItemType Directory -Force -Path (Split-Path $destinationPath -Parent) | Out-Null
        Copy-Item -LiteralPath $sourceFile.FullName -Destination $destinationPath
    }
}

if ($UsePublishedRelease) {
    $published = Get-Content -LiteralPath (Join-Path $siteRoot 'releases.json') -Raw | ConvertFrom-Json
    if ($published.current.installer -notlike 'https://github.com/*/releases/download/*') {
        throw 'Expected a published installer URL in releases.json.'
    }
    Copy-WebsiteFiles
    & (Join-Path $siteRoot 'Test-Website.ps1') -SiteRoot $distPath
    Write-Host "Website built to $distPath using published release $($published.current.version)"
    return
}

$projectXml = [xml](Get-Content -LiteralPath $appProject -Raw)
$version = [string]$projectXml.Project.PropertyGroup.Version
if ([string]::IsNullOrWhiteSpace($version)) { throw 'App version not found in Asteria.App.csproj.' }
$setupText = Get-Content -LiteralPath $setupScript -Raw
if ($setupText -notmatch '(?m)^\s*#define AppVersion "([^"]+)"') { throw 'Installer version not found in Asteria.iss.' }
if ($Matches[1] -ne $version) { throw "Version mismatch: app=$version, installer=$($Matches[1])." }
$installerName = "Asteria-Setup-$version-win-x64.exe"
$installerPath = Join-Path $installerDir $installerName
if (-not (Test-Path -LiteralPath $installerPath -PathType Leaf)) { throw "Installer not found: $installerPath" }
$installer = Get-Item -LiteralPath $installerPath

$history = @(Get-ChildItem -LiteralPath $installerDir -File -Filter 'Asteria-Setup-*-win-x64.exe' | ForEach-Object {
    if ($_.BaseName -match '^Asteria-Setup-(\d+\.\d+\.\d+)-win-x64$') {
        [pscustomobject]@{ Version = $Matches[1]; File = $_ }
    }
} | Sort-Object { [version]$_.Version } -Descending | Select-Object -First 10 | ForEach-Object {
    [pscustomobject]@{
        version = $_.Version
        filename = $_.File.Name
        sizeBytes = $_.File.Length
        fileModifiedUtc = $_.File.LastWriteTimeUtc.ToString('yyyy-MM-ddTHH:mm:ssZ')
    }
})

$artifactSpecs = @(
    [pscustomobject]@{ Key = 'installer'; Name = $installerName; Path = $installerPath },
    [pscustomobject]@{ Key = 'msi'; Name = "Asteria-$version-win-x64.msi"; Path = (Join-Path $projectRoot "artifacts/msi/Asteria-$version-win-x64.msi") },
    [pscustomobject]@{ Key = 'portable'; Name = "Asteria-Portable-$version-win-x64.zip"; Path = (Join-Path $projectRoot "artifacts/portable/Asteria-Portable-$version-win-x64.zip") },
    [pscustomobject]@{ Key = 'migrator'; Name = 'Asteria-Migrator.exe'; Path = (Join-Path $projectRoot 'artifacts/migrator/Asteria-Migrator.exe') },
    [pscustomobject]@{ Key = 'checksums'; Name = 'SHA256SUMS.txt'; Path = (Join-Path $projectRoot 'artifacts/SHA256SUMS.txt') }
)
$downloads = [ordered]@{}
foreach ($spec in $artifactSpecs) {
    if (Test-Path -LiteralPath $spec.Path) {
        $artifact = Get-Item -LiteralPath $spec.Path
        $downloads[$spec.Key] = [pscustomobject]@{
            filename = $spec.Name
            sizeBytes = $artifact.Length
            url = "downloads/$($spec.Name)"
        }
    }
}

$current = [pscustomobject]@{
    version = $version
    installer = "downloads/$installerName"
    filename = $installerName
    sizeBytes = $installer.Length
    fileModifiedUtc = $installer.LastWriteTimeUtc.ToString('yyyy-MM-ddTHH:mm:ssZ')
    releaseDate = $null
    architecture = 'x64'
    os = 'Windows 10 build 18362 or later; Windows 11'
    downloads = $downloads
}
$manifest = [pscustomobject]@{
    generatedFrom = 'src/Asteria.App/Asteria.App.csproj and artifacts/installer'
    current = $current
    history = $history
    historyCount = @(Get-ChildItem -LiteralPath $installerDir -File -Filter 'Asteria-Setup-*-win-x64.exe').Count
}
Copy-WebsiteFiles

$downloadsPath = Join-Path $distPath 'downloads'
New-Item -ItemType Directory -Path $downloadsPath | Out-Null
foreach ($spec in $artifactSpecs) {
    if (Test-Path -LiteralPath $spec.Path) {
        Copy-Item -LiteralPath $spec.Path -Destination (Join-Path $downloadsPath $spec.Name) -Force
    }
}
$distManifestPath = Join-Path $distPath 'releases.json'
$manifest | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $distManifestPath -Encoding utf8

$distManifest = Get-Content -LiteralPath $distManifestPath -Raw | ConvertFrom-Json
$builtInstaller = Get-Item -LiteralPath (Join-Path $downloadsPath $installerName)
if ($distManifest.current.version -ne $version -or $builtInstaller.Length -ne $installer.Length) {
    throw 'Production output verification failed.'
}
foreach ($entry in $downloads.Values) {
    $downloaded = Join-Path $downloadsPath $entry.filename
    if (-not (Test-Path -LiteralPath $downloaded)) {
        throw "Missing download in production output: $($entry.filename)"
    }
    if ((Get-Item -LiteralPath $downloaded).Length -ne $entry.sizeBytes) {
        throw "Size mismatch in production output: $($entry.filename)"
    }
}

$requiredSeoFiles = @(
    'robots.txt',
    'sitemap.xml',
    'en/index.html',
    'en/download.html',
    'en/changelog.html',
    'en/support.html',
    'uk/index.html',
    'uk/download.html',
    'uk/changelog.html',
    'uk/support.html',
    'assets/asteria-og.jpg',
    'assets/asteria-logo.png',
    'assets/asteria-icon-192.png'
)
foreach ($relative in $requiredSeoFiles) {
    if (-not (Test-Path -LiteralPath (Join-Path $distPath $relative) -PathType Leaf)) {
        throw "Missing SEO file in production output: $relative"
    }
}
Write-Host "SEO files verified in production output."
Write-Host "Website built to $distPath"
Write-Host "Asteria $version installer: $([math]::Round($installer.Length / 1MB, 1)) MiB"
Write-Host "Installer archive entries found: $($manifest.historyCount)"
