#!/usr/bin/env pwsh
#Requires -Version 7.0

<#
.SYNOPSIS
    Tests the plugin and packs it into one installable ZIP under dist\. Publishes it on request.

.DESCRIPTION
    Runs the tests, publishes the plugin, writes the meta.json that Jellyfin's PluginManager
    reads from the plugin folder, and packs both. Without -Publish nothing leaves this machine.

    -Publish then creates the GitHub release, downloads the ZIP again and compares it, and only
    after that adds the version to manifest.json and pushes it. The order matters: a release that
    no manifest names is merely invisible, but a manifest entry without its release is a failed
    download in somebody's dashboard.

.EXAMPLE
    ./build.ps1

.EXAMPLE
    ./build.ps1 -Changelog 'What changed.' -Publish
#>

[CmdletBinding()]
param(
    # Shown in Jellyfin's plugin list next to the version, so -Publish requires it.
    [string]$Changelog = '',

    # Create the GitHub release and push manifest.json.
    [switch]$Publish
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false    # exit codes are checked by hand below

# git and dotnet write UTF-8; the console's own code page would garble it. Put back on exit.
if ([Console]::OutputEncoding -isnot [System.Text.UTF8Encoding])
{
    $savedConsoleEncodings = [Console]::InputEncoding, [Console]::OutputEncoding
    $null = Register-EngineEvent -SourceIdentifier PowerShell.Exiting -Action { [Console]::InputEncoding, [Console]::OutputEncoding = $savedConsoleEncodings }.GetNewClosure()
    $OutputEncoding = [Console]::InputEncoding = [Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)
}

$name        = 'Jellyfin.Plugin.OldTVSubtitles'
$displayName = 'Old TV Subtitles'
$projectDir  = Join-Path $PSScriptRoot $name
$distDir     = Join-Path $PSScriptRoot 'dist'
$stageDir    = Join-Path $distDir 'stage'
$invariant   = [System.Globalization.CultureInfo]::InvariantCulture

$repoOwner    = 'MarcFauser'
$repo         = "$repoOwner/jellyfin-plugin-old-tv-subtitles"
$manifestPath = Join-Path $PSScriptRoot 'manifest.json'

# Used in the package and in the manifest. The category is one of the eight that Jellyfin's own
# catalog uses; a wrong one is accepted silently and the plugin then belongs to no filter.
$about = [ordered]@{
    overview    = 'Styled subtitles (ASS/SSA) for TVs that are too old for them.'
    description = 'On TVs from before 2020, for example LG with webOS 3 or 4, Jellyfin often stops while it plays ' +
                  'styled subtitles (ASS/SSA), mostly after seeking. With this plugin the server draws them and the ' +
                  'TV only shows small pictures, with fonts, colors and positions as they should be. Other old ' +
                  'browsers get plain text. Nothing changes for any other device. Installed means on.'
    owner       = 'Marc Fauser'
    category    = 'Subtitles'
}

# --- Single source for version, targetAbi and id: the project file and Plugin.cs ------
$projectText = [System.IO.File]::ReadAllText((Join-Path $projectDir "$name.csproj"))
$pluginText  = [System.IO.File]::ReadAllText((Join-Path $projectDir 'Plugin.cs'))
$changesText = [System.IO.File]::ReadAllText((Join-Path $PSScriptRoot 'CHANGELOG.md'))

function Get-Single([string]$Text, [string]$Pattern, [string]$What)
{
    $found = [regex]::Match($Text, $Pattern)
    if (-not $found.Success)
    {
        throw "Could not read $What."
    }
    return $found.Groups[1].Value
}

$version  = Get-Single -Text $projectText -Pattern '<Version>([0-9.]+)</Version>' -What 'the version from the project file'
$newest   = Get-Single -Text $changesText -Pattern '(?m)^## \[([0-9.]+)\]' -What 'the newest version from CHANGELOG.md'
$builtOn  = Get-Single -Text $projectText -Pattern 'Include="Jellyfin\.Controller" Version="([0-9.]+)"' -What 'the Jellyfin.Controller version'
$pluginId = Get-Single -Text $pluginText -Pattern 'Guid\.Parse\("([0-9a-fA-F-]{36})"\)' -What 'the plugin id from Plugin.cs'

if ($version -ne $newest)
{
    throw "The project file says version $version, CHANGELOG.md says $newest."
}

# The server loads the plugin when its own version is at least targetAbi. The assembly loads
# when the server's assemblies are at least the version it was built against. Same number.
$targetAbi = "$builtOn.0"

Write-Host "$displayName v$version  (needs Jellyfin $builtOn or later)" -ForegroundColor Cyan

# --- Everything that can stop a publish, checked before anything is built ---------------
$published = @()
if ($Publish)
{
    if ([string]::IsNullOrWhiteSpace($Changelog))
    {
        throw 'Publishing needs -Changelog. Jellyfin shows it next to the version.'
    }

    $login = gh api user --jq .login
    if ($LASTEXITCODE -ne 0 -or $login -ne $repoOwner)
    {
        throw "gh is logged in as '$login', the release belongs to $repoOwner."
    }

    $changes = @(git -C $PSScriptRoot status --porcelain)
    if ($LASTEXITCODE -ne 0 -or $changes.Count -gt 0)
    {
        throw "The release has to correspond to a commit. Not committed:`n  $($changes -join "`n  ")"
    }

    # The release sets its tag on this commit, so GitHub has to know it already.
    $head = git -C $PSScriptRoot rev-parse HEAD
    $null = gh api "repos/$repo/commits/$head" --silent 2>&1
    if ($LASTEXITCODE -ne 0)
    {
        throw "GitHub does not have commit $head. Push it first."
    }

    # A published ZIP is never replaced: servers compare version numbers only and would keep the
    # old file under the same number.
    $null = gh release view "v$version" --repo $repo 2>&1
    if ($LASTEXITCODE -eq 0)
    {
        throw "Release v$version already exists. Raise the version."
    }

    if (Test-Path -LiteralPath $manifestPath)
    {
        # An unreadable manifest stops the run. Starting over with an empty one would drop every
        # older version from the plugin list. System.Text.Json first, because ConvertFrom-Json
        # accepts an array that has been cut off.
        $manifestText = [System.IO.File]::ReadAllText($manifestPath)
        try
        {
            [System.Text.Json.JsonDocument]::Parse($manifestText).Dispose()
            $published = @((ConvertFrom-Json $manifestText)[0].versions)
        }
        catch
        {
            throw "manifest.json cannot be read: $($_.Exception.Message) Restore it with: git checkout -- manifest.json"
        }
    }
}

# --- Tests ----------------------------------------------------------------------------
$env:TESTINGPLATFORM_TELEMETRY_OPTOUT = '1'
Push-Location $PSScriptRoot    # dotnet test finds its runner through global.json in the current folder
try
{
    dotnet test --solution "$name.slnx" -c Release
    if ($LASTEXITCODE -ne 0)
    {
        throw 'The tests failed, so nothing was packed.'
    }
}
finally
{
    Pop-Location
}

# --- Publish --------------------------------------------------------------------------
if (Test-Path -LiteralPath $distDir)
{
    Remove-Item -LiteralPath $distDir -Recurse -Force
}

dotnet publish (Join-Path $projectDir "$name.csproj") -c Release -o $stageDir --nologo
if ($LASTEXITCODE -ne 0)
{
    throw 'dotnet publish failed.'
}

# The server ships Jellyfin's assemblies itself; a copy next to the plugin would shadow them.
Get-ChildItem -LiteralPath $stageDir -Recurse -File | Where-Object Name -NotLike "$name.*" | Remove-Item -Force

# The timestamp is that of the last commit that touched the plugin, so an unchanged source
# gives the same ZIP again and an installed copy can be compared with a rebuilt one.
$stamp = [datetime]::UtcNow
$commitTime = git -C $PSScriptRoot log -1 --format=%cI -- $name 2>$null
if ([string]::IsNullOrWhiteSpace($commitTime) -or (git -C $PSScriptRoot status --porcelain -- $name))
{
    Write-Warning 'The plugin source is not committed as it is. This package corresponds to no commit.'
}
else
{
    $stamp = [datetimeoffset]::Parse($commitTime, $invariant).UtcDateTime
}

$meta = [ordered]@{
    guid        = $pluginId
    name        = $displayName
    overview    = $about.overview
    description = $about.description
    owner       = $about.owner
    category    = $about.category
    version     = $version
    targetAbi   = $targetAbi
    status      = 0         # PluginStatus.Active
    # Off, as in the sibling plugins: a new version is installed by hand, never by the server.
    autoUpdate  = $false
    changelog   = ''
    timestamp   = $stamp.ToString("yyyy-MM-dd'T'HH':'mm':'ss'Z'", $invariant)
    assemblies  = @("$name.dll")
}
[System.IO.File]::WriteAllText((Join-Path $stageDir 'meta.json'), ($meta | ConvertTo-Json), [System.Text.UTF8Encoding]::new($false))
Get-ChildItem -LiteralPath $stageDir -File | ForEach-Object { $_.LastWriteTimeUtc = $stamp }

$zip = Join-Path $distDir "$($name)_$version.zip"
Compress-Archive -Path (Join-Path $stageDir '*') -DestinationPath $zip
Remove-Item -LiteralPath $stageDir -Recurse -Force

# --- Check the package itself, not the folder it was made from ------------------------
$archive = [System.IO.Compression.ZipFile]::OpenRead($zip)
try
{
    $entries = @($archive.Entries.FullName)
    $strays  = @($entries | Where-Object { $_ -ne 'meta.json' -and $_ -notlike "$name.*" })
    if ($strays.Count -gt 0)
    {
        throw "The package contains files that are not ours: $($strays -join ', ')"
    }

    # Jellyfin loads exactly what "assemblies" names. A missing one is an installed plugin that does nothing.
    $reader = [System.IO.StreamReader]::new($archive.GetEntry('meta.json').Open())
    try { $packed = ConvertFrom-Json $reader.ReadToEnd() } finally { $reader.Dispose() }
    foreach ($assembly in $packed.assemblies)
    {
        if ($entries -notcontains $assembly)
        {
            throw "meta.json names $assembly, which is not in the package."
        }
    }
}
finally
{
    $archive.Dispose()
}

Write-Host ''
Write-Host "Package: $zip" -ForegroundColor Green
Write-Host "SHA-256: $((Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant())"
Write-Host "Content: $($entries -join ', ')"

if (-not $Publish)
{
    return
}

# --- Release ----------------------------------------------------------------------------
gh release create "v$version" $zip --repo $repo --target $head --title "v$version" --notes $Changelog
if ($LASTEXITCODE -ne 0)
{
    throw 'gh release create failed. manifest.json is unchanged, so nothing points to a missing file.'
}

# Fetched the way Jellyfin does it, without a login. The local file says nothing about the upload.
$sourceUrl = "https://github.com/$repo/releases/download/v$version/$(Split-Path -Leaf $zip)"
$copy      = Join-Path $distDir 'downloaded.zip'
Invoke-WebRequest -Uri $sourceUrl -OutFile $copy -MaximumRetryCount 5 -RetryIntervalSec 3
if ((Get-FileHash -LiteralPath $copy).Hash -ne (Get-FileHash -LiteralPath $zip).Hash)
{
    throw "$sourceUrl is not the file that was uploaded. manifest.json is unchanged."
}
Write-Host "Release v$version downloaded again, identical." -ForegroundColor Green

# --- Manifest: what Jellyfin reads from the repository URL ------------------------------
$entry = [ordered]@{
    version   = $version
    targetAbi = $targetAbi
    sourceUrl = $sourceUrl
    checksum  = (Get-FileHash -LiteralPath $zip -Algorithm MD5).Hash.ToLowerInvariant()    # Jellyfin compares MD5
    changelog = $Changelog
    timestamp = $meta.timestamp
}

# Only the versions are carried over from the last manifest. The rest is written anew each time,
# so a corrected text takes effect. -InputObject with @() is what gives a flat array: through the
# pipeline it becomes a single object, and Jellyfin reads neither that nor a nested array.
$package = [ordered]@{
    guid        = $pluginId
    name        = $displayName
    overview    = $about.overview
    description = $about.description
    owner       = $about.owner
    category    = $about.category
    imageUrl    = "https://raw.githubusercontent.com/$repo/main/logo.svg"
    versions    = @($entry) + $published
}
$bytes = [System.Text.UTF8Encoding]::new($false).GetBytes((ConvertTo-Json -InputObject @($package) -Depth 6) + "`n")

# Written next to it and moved into place, so a crash cannot leave a cut-off manifest behind.
$pending = "$manifestPath.tmp"
$stream  = [System.IO.FileStream]::new($pending, [System.IO.FileMode]::Create, [System.IO.FileAccess]::Write, [System.IO.FileShare]::None)
try
{
    $stream.Write($bytes, 0, $bytes.Length)
    $stream.Flush($true)
}
finally
{
    $stream.Dispose()
}
[System.IO.File]::Move($pending, $manifestPath, $true)

git -C $PSScriptRoot add -- manifest.json
git -C $PSScriptRoot commit -m "Release v$version" -- manifest.json
if ($LASTEXITCODE -ne 0)
{
    throw 'git commit failed. The release exists, manifest.json is written but not committed.'
}

# The empty helper clears the configured ones for this one call, so the push uses gh's account.
git -C $PSScriptRoot -c credential.helper= -c 'credential.helper=!gh auth git-credential' push origin HEAD:main
if ($LASTEXITCODE -ne 0)
{
    throw 'git push failed. The release exists, manifest.json is committed but not published.'
}

Write-Host ''
Write-Host "Repository URL: https://raw.githubusercontent.com/$repo/main/manifest.json" -ForegroundColor Green
