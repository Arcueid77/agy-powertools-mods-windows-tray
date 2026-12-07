param([string] $OutputDirectory = (Join-Path $PSScriptRoot '..\dist'))

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).ProviderPath
$manifest = Get-Content -Raw -Encoding UTF8 -LiteralPath (Join-Path $root 'plugin.json') | ConvertFrom-Json
$framework = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw 'The Windows x64 .NET Framework C# compiler is required.' }
$output = [IO.Path]::GetFullPath($OutputDirectory)
$stage = Join-Path $output ('.build-' + [Guid]::NewGuid().ToString('N'))
$package = Join-Path $stage $manifest.name
[void][IO.Directory]::CreateDirectory($package)
$exe = Join-Path $package 'AgyWindowsTray.exe'

try {
    $references = foreach ($name in @('System','System.Core','System.Drawing','System.Windows.Forms','System.Runtime.Serialization','System.Xml')) {
        '/reference:' + (Join-Path $framework ($name + '.dll'))
    }
    $sources = Get-ChildItem -LiteralPath (Join-Path $root 'src') -Filter '*.cs' -File | Sort-Object Name
    $sourcePaths = @($sources | ForEach-Object { $_.FullName })
    $arguments = @('/nologo','/noconfig','/codepage:65001','/langversion:5','/target:winexe','/platform:x64','/optimize+','/warn:4','/warnaserror+')
    $arguments += ('/win32manifest:' + (Join-Path $root 'src\app.manifest')), ('/out:' + $exe)
    & $compiler @arguments @references @sourcePaths
    if ($LASTEXITCODE -ne 0) { throw 'C# compilation failed.' }
    if ((Get-Item -LiteralPath $exe).VersionInfo.FileVersion -ne ($manifest.version + '.0')) {
        throw 'plugin.json and AssemblyInfo.cs versions differ.'
    }

    foreach ($file in @('plugin.json','LICENSE','README.md','manage.ps1','sidecars\tray\sidecar.json','sidecars\tray\main.mjs')) {
        $target = Join-Path $package $file
        [void][IO.Directory]::CreateDirectory((Split-Path -Parent $target))
        Copy-Item -LiteralPath (Join-Path $root $file) -Destination $target
    }
    $epoch = [DateTime]::new(2000, 1, 1, 12, 0, 0, [DateTimeKind]::Utc)
    Get-ChildItem -LiteralPath $package -Recurse -File | ForEach-Object { $_.LastWriteTimeUtc = $epoch }
    Get-ChildItem -LiteralPath $package -Recurse -Directory | ForEach-Object { $_.LastWriteTimeUtc = $epoch }
    (Get-Item -LiteralPath $package).LastWriteTimeUtc = $epoch
    $fileName = $manifest.name + '-v' + $manifest.version + '-windows-x64.zip'
    $stagedZip = Join-Path $stage $fileName
    Compress-Archive -LiteralPath $package -DestinationPath $stagedZip -CompressionLevel Optimal
    $zip = Join-Path $output $fileName
    if (Test-Path -LiteralPath $zip) {
        $previousZip = Join-Path $stage 'previous.zip'
        [IO.File]::Replace($stagedZip, $zip, $previousZip)
    }
    else { [IO.File]::Move($stagedZip, $zip) }
    $hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
    [IO.File]::WriteAllText($zip + '.sha256', "$hash  $fileName" + [Environment]::NewLine, [Text.Encoding]::ASCII)
    [pscustomobject]@{ Zip = $zip; SHA256 = $hash; Version = $manifest.version; Platform = 'win-x64' } | ConvertTo-Json -Compress
}
finally {
    foreach ($file in @('AgyWindowsTray.exe','plugin.json','LICENSE','README.md','manage.ps1','sidecars\tray\sidecar.json','sidecars\tray\main.mjs')) {
        $target = Join-Path $package $file
        if (Test-Path -LiteralPath $target -PathType Leaf) { Remove-Item -LiteralPath $target }
    }
    foreach ($subdir in @('sidecars\tray','sidecars')) {
        $dirPath = Join-Path $package $subdir
        if ((Test-Path -LiteralPath $dirPath) -and !(Get-ChildItem -LiteralPath $dirPath -Force)) { Remove-Item -LiteralPath $dirPath }
    }
    if ($stagedZip -and (Test-Path -LiteralPath $stagedZip -PathType Leaf)) { Remove-Item -LiteralPath $stagedZip }
    if ($previousZip -and (Test-Path -LiteralPath $previousZip -PathType Leaf)) { Remove-Item -LiteralPath $previousZip }
    if (!(Get-ChildItem -LiteralPath $package -Force)) { Remove-Item -LiteralPath $package }
    if (!(Get-ChildItem -LiteralPath $stage -Force)) { Remove-Item -LiteralPath $stage }
}
