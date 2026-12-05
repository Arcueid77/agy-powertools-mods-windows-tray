param([string] $PackagePath)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).ProviderPath
$manifest = Get-Content -Raw -Encoding UTF8 -LiteralPath (Join-Path $root 'plugin.json') | ConvertFrom-Json
if (!$PackagePath) {
    $PackagePath = Join-Path $root ('dist\' + $manifest.name + '-v' + $manifest.version + '-windows-x64.zip')
}
$zip = (Resolve-Path -LiteralPath $PackagePath).ProviderPath
$stage = Join-Path ([IO.Path]::GetTempPath()) ('agy-windows-tray-test-' + [Guid]::NewGuid().ToString('N'))
$fixturePath = Join-Path $stage 'fixture\Antigravity.exe'
[void][IO.Directory]::CreateDirectory((Split-Path -Parent $fixturePath))
$framework = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319'
$arguments = @('/nologo','/noconfig','/langversion:5','/target:winexe','/platform:x64','/warnaserror+')
$arguments += ('/reference:' + (Join-Path $framework 'System.Windows.Forms.dll')), ('/reference:' + (Join-Path $framework 'System.dll'))
$arguments += ('/out:' + $fixturePath), (Join-Path $root 'tests\Fixture.cs')
& (Join-Path $framework 'csc.exe') @arguments
if ($LASTEXITCODE -ne 0) { throw 'Could not compile the fixture.' }
Expand-Archive -LiteralPath $zip -DestinationPath $stage
$package = Join-Path $stage $manifest.name
& python (Join-Path $root 'tests\smoke.py') $package $fixturePath $stage
if ($LASTEXITCODE -ne 0) { throw "Packaged runtime smoke test failed. Fixture files $stage" }
