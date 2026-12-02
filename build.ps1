param([string]$OutputDirectory = (Join-Path $PSScriptRoot 'dist'))

$ErrorActionPreference = 'Stop'

$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
if (-not (Test-Path -LiteralPath $compiler)) {
    throw 'The .NET Framework 4.x C# compiler is required.'
}

$output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
$assets = Join-Path $output 'img'
New-Item -ItemType Directory -Force -Path $assets | Out-Null
$sources = Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src') -Filter '*.cs' |
    ForEach-Object { $_.FullName }
$exe = Join-Path $output 'EmojiGenerator.exe'
$manifest = Join-Path $PSScriptRoot 'src\app.manifest'
$wpf = Join-Path (Split-Path -Parent $compiler) 'WPF'
$automationClient = Join-Path $wpf 'UIAutomationClient.dll'
$automationTypes = Join-Path $wpf 'UIAutomationTypes.dll'
$windowsBase = Join-Path $wpf 'WindowsBase.dll'

& $compiler /nologo /target:winexe /optimize+ /codepage:65001 "/out:$exe" "/win32manifest:$manifest" `
    /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Xml.Linq.dll `
    /reference:System.Web.Extensions.dll "/reference:$automationClient" "/reference:$automationTypes" "/reference:$windowsBase" $sources
if ($LASTEXITCODE -ne 0) {
    throw 'Build failed.'
}

foreach ($image in 'Rem_happy.jpg', 'Rem_sad.jpg') {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot "img\$image") -Destination $assets
}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'browser-extension') -Destination $output -Recurse -Force
Write-Output $exe
