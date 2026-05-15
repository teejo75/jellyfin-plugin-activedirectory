[CmdletBinding()]
param(
    [string]$Configuration = 'Release',
    [string]$OutputRoot    = (Join-Path $PSScriptRoot 'dist'),
    [ValidateSet('win','linux','osx')][string]$Runtime = 'win',
    [string]$VersionOverride
)

$ErrorActionPreference = 'Stop'
$ProgressPreference    = 'SilentlyContinue'

$projDir   = Join-Path $PSScriptRoot 'Jellyfin.Plugin.ActiveDirectory'
$proj      = Join-Path $projDir 'Jellyfin.Plugin.ActiveDirectory.csproj'
$buildYaml = Join-Path $PSScriptRoot 'build.yaml'

# Pull version from build.yaml (single source of truth) unless overridden.
$version = $VersionOverride
if (-not $version) {
    $line = Select-String -Path $buildYaml -Pattern '^\s*version:\s*"([^"]+)"' | Select-Object -First 1
    if (-not $line) { throw "Could not parse version from $buildYaml" }
    $version = $line.Matches[0].Groups[1].Value
}

Write-Host "==> Version: $version"
Write-Host "==> Runtime: $Runtime"

# Publish (full dependency closure including platform-specific runtime DLLs).
Write-Host "==> dotnet publish $proj"
& dotnet publish $proj -c $Configuration --nologo | Out-Host
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed' }

$publishDir = Join-Path $projDir "bin\$Configuration\net9.0\publish"
if (-not (Test-Path $publishDir)) { throw "Publish output not found at $publishDir" }

# Stage layout: flat dir matching what Jellyfin expects inside the plugin folder.
$folderName = "ActiveDirectoryAuthentication_$version"
$stage = Join-Path $OutputRoot $folderName
if (Test-Path $stage) { Remove-Item -Recurse -Force $stage }
New-Item -ItemType Directory -Force -Path $stage | Out-Null

# Always include: the plugin DLL itself.
Copy-Item (Join-Path $publishDir 'Jellyfin.Plugin.ActiveDirectory.dll') $stage -Force
Copy-Item (Join-Path $publishDir 'Jellyfin.Plugin.ActiveDirectory.xml') $stage -Force -ErrorAction SilentlyContinue

# For System.DirectoryServices.Protocols, the root file in publish/ is the
# reference assembly (throws PlatformNotSupportedException at runtime).
# Replace it with the real implementation from runtimes/<rid>/lib/net9.0/.
# Jellyfin's plugin loader walks the folder recursively and would otherwise
# load both the ref assembly AND the runtime variant, causing a duplicate-
# load error.
$runtimeDll = Join-Path $publishDir "runtimes\$Runtime\lib\net9.0\System.DirectoryServices.Protocols.dll"
if (-not (Test-Path $runtimeDll)) {
    throw "Expected runtime DLL not found: $runtimeDll"
}
Copy-Item $runtimeDll (Join-Path $stage 'System.DirectoryServices.Protocols.dll') -Force

# meta.json — keep in sync with build.yaml.
function Get-YamlField($path, $field) {
    $m = Select-String -Path $path -Pattern "^\s*${field}\s*:\s*`"?([^`"]*)`"?\s*$" | Select-Object -First 1
    if ($m) { return $m.Matches[0].Groups[1].Value.Trim() }
    return ''
}

$meta = [ordered]@{
    category    = Get-YamlField $buildYaml 'category'
    changelog   = Get-YamlField $buildYaml 'changelog'
    description = Get-YamlField $buildYaml 'description'
    guid        = Get-YamlField $buildYaml 'guid'
    name        = Get-YamlField $buildYaml 'name'
    overview    = Get-YamlField $buildYaml 'overview'
    owner       = Get-YamlField $buildYaml 'owner'
    targetAbi   = Get-YamlField $buildYaml 'targetAbi'
    timestamp   = (Get-Date -AsUTC -Format 'yyyy-MM-ddTHH:mm:ssZ')
    version     = $version
}
($meta | ConvertTo-Json) | Out-File (Join-Path $stage 'meta.json') -Encoding utf8

# Zip
New-Item -ItemType Directory -Force -Path $OutputRoot | Out-Null
$buildStamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$zipPath = Join-Path $OutputRoot "jellyfin-plugin-activedirectory_${version}_${Runtime}_${buildStamp}.zip"
if (Test-Path $zipPath) { Remove-Item -Force $zipPath }
Compress-Archive -Path $stage -DestinationPath $zipPath -CompressionLevel Optimal

Write-Host "==> Staged: $stage"
Write-Host "==> Zip:    $zipPath"
