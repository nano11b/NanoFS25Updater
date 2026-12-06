[CmdletBinding()]
param(
    [string]$InnoCompiler,
    [string]$SignTool,
    [string]$CertificateThumbprint,
    [switch]$SkipTests
)
$ErrorActionPreference = 'Stop'
$ProjectRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
& (Join-Path $PSScriptRoot 'Build.ps1') -SkipTests:$SkipTests
if ([string]::IsNullOrWhiteSpace($InnoCompiler)) {
    $found = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($found) { $InnoCompiler = $found.Source }
    else {
        $InnoCompiler = @(
            (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe'),
            (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'),
            (Join-Path $env:ProgramFiles 'Inno Setup 7\ISCC.exe')
        ) | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    }
}
if (!$InnoCompiler -or !(Test-Path -LiteralPath $InnoCompiler -PathType Leaf)) {
    throw 'Install Inno Setup 6 or 7 or pass the path with -InnoCompiler.'
}
if ([bool]$SignTool -xor [bool]$CertificateThumbprint) {
    throw 'To sign artifacts, supply both -SignTool and -CertificateThumbprint.'
}
function Sign-Artifact([string]$File) {
    if (!$SignTool) { return }
    & $SignTool sign /sha1 $CertificateThumbprint /fd SHA256 /td SHA256 /tr https://timestamp.digicert.com $File
    if ($LASTEXITCODE -ne 0) { throw "Code signing failed for $([IO.Path]::GetFileName($File))." }
}
[xml]$versionFile = Get-Content -LiteralPath (Join-Path $ProjectRoot 'Directory.Build.props') -Raw
$version = $versionFile.Project.PropertyGroup.Version
$artifacts = Join-Path $ProjectRoot 'artifacts'
$build = Join-Path $artifacts ('release-' + [guid]::NewGuid().ToString('N'))
$publish = Join-Path $build 'publish'
$out = Join-Path $artifacts "v$version"
New-Item -Path $publish,$out -ItemType Directory -Force | Out-Null
try {
    foreach ($project in @('App','Cli')) {
        $name = "NanoFS25Updater.$project"
        dotnet publish (Join-Path $ProjectRoot "src/$name/$name.csproj") -c Release -r win-x64 --self-contained true -o $publish --nologo
        if ($LASTEXITCODE -ne 0) { throw "$project publish failed." }
    }
    Get-ChildItem -LiteralPath $publish -Filter 'NanoFS25Updater*.pdb' | Remove-Item
    $cliSymbols = Join-Path $publish 'nanofs25updater.pdb'
    if (Test-Path -LiteralPath $cliSymbols) { Remove-Item -LiteralPath $cliSymbols }
    foreach ($exe in 'NanoFS25Updater.App.exe','nanofs25updater.exe') { Sign-Artifact (Join-Path $publish $exe) }
    Copy-Item -LiteralPath (Join-Path $ProjectRoot 'LICENSE') -Destination (Join-Path $publish 'LICENSE.txt')
    Copy-Item -LiteralPath (Join-Path $ProjectRoot 'docs/USER_GUIDE.md') -Destination (Join-Path $publish 'USER_GUIDE.md')
    $assetFile = Join-Path $ProjectRoot 'src/NanoFS25Updater.App/obj/project.assets.json'
    $assets = Get-Content -LiteralPath $assetFile -Raw | ConvertFrom-Json
    $config = Get-Content -LiteralPath (Join-Path $publish 'NanoFS25Updater.App.runtimeconfig.json') -Raw | ConvertFrom-Json
    $packages = @($assets.libraries.PSObject.Properties.Name | Where-Object { $_ -like '*/*' -and $_ -notlike 'NanoFS25Updater.*' })
    foreach ($framework in $config.runtimeOptions.includedFrameworks) {
        $packages += "$($framework.name).Runtime.win-x64/$($framework.version)"
    }
    foreach ($package in ($packages | Sort-Object -Unique)) {
        $relative = $package.ToLowerInvariant()
        $source = $assets.packageFolders.PSObject.Properties.Name | ForEach-Object { Join-Path $_ $relative } |
            Where-Object { Test-Path -LiteralPath $_ -PathType Container } | Select-Object -First 1
        if (!$source) { continue }
        $licenses = Get-ChildItem -LiteralPath $source -File | Where-Object Name -Match '^(license|third.party.notices)'
        if ($licenses) {
            $licenseDirectory = Join-Path $publish ('licenses/' + $relative.Replace('/', '-'))
            New-Item -Path $licenseDirectory -ItemType Directory -Force | Out-Null
            $licenses | Copy-Item -Destination $licenseDirectory
        }
    }
    $portable = Join-Path $build 'NanoFS25Updater-Portable-win-x64.zip'
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::CreateFromDirectory($publish, $portable, [IO.Compression.CompressionLevel]::Optimal, $false)
    & $InnoCompiler /Qp "/DAppVersion=$version" "/DPublishDir=$publish" "/DBuildDir=$build" (Join-Path $ProjectRoot 'installer/NanoFS25Updater.iss')
    if ($LASTEXITCODE -ne 0) { throw 'Inno Setup compilation failed.' }
    $installer = Join-Path $build 'NanoFS25Updater-Setup-win-x64.exe'
    Sign-Artifact $installer
    $hashes = foreach ($path in $installer,$portable) {
        $hash = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
        "$hash  $([IO.Path]::GetFileName($path))"
    }
    Set-Content -LiteralPath (Join-Path $build 'SHA256SUMS.txt') -Value $hashes -Encoding ascii
    foreach ($path in $installer,$portable,(Join-Path $build 'SHA256SUMS.txt')) { Move-Item -LiteralPath $path -Destination $out -Force }
    Get-ChildItem -LiteralPath $out -File | Select-Object Name,Length,FullName
} finally {
    $target = [IO.Path]::GetFullPath($build)
    $prefix = [IO.Path]::GetFullPath($artifacts) + [IO.Path]::DirectorySeparatorChar
    if ($target.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase) -and (Split-Path $target -Leaf) -match '^release-[a-f0-9]{32}$' -and (Test-Path -LiteralPath $target)) {
        Remove-Item -LiteralPath $target -Force -Recurse
    }
}

