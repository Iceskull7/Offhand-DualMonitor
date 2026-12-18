param([string]$OutputPath = (Join-Path $PSScriptRoot 'Offhand.exe'))
$ErrorActionPreference = 'Stop'

$compiler = Join-Path $env:SystemRoot 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
if (!(Test-Path -LiteralPath $compiler)) {
    $compiler = Join-Path $env:SystemRoot 'Microsoft.NET/Framework/v4.0.30319/csc.exe'
}
if (!(Test-Path -LiteralPath $compiler)) { throw 'Microsoft .NET Framework C# compiler was not found.' }

$sources = & "$PSScriptRoot/Get-ProductionSources.ps1"
$OutputPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputPath)
$manifest = Join-Path $PSScriptRoot 'Source/app.manifest'
$icon = Join-Path $PSScriptRoot '../Media/offhand-logo.ico'
$logo = Join-Path $PSScriptRoot '../Media/offhand-logo-small.png'
if (!(Test-Path -LiteralPath $icon)) { $icon = Join-Path $PSScriptRoot 'Media/offhand-logo.ico' }
if (!(Test-Path -LiteralPath $logo)) { $logo = Join-Path $PSScriptRoot 'Media/offhand-logo-small.png' }
$options = @('/nologo', '/target:winexe', '@Locales\resources.rsp', '/optimize+', '/platform:anycpu',
    "/out:$OutputPath", "/win32icon:$icon", "/win32manifest:$manifest",
    "/resource:$logo,Offhand.Companion.Resources.offhand-logo.png",
    '/r:System.dll', '/r:System.Core.dll', '/r:System.Drawing.dll',
    '/r:System.Web.Extensions.dll', '/r:System.Windows.Forms.dll')

Write-Host "Compiling $($sources.Count) Companion source files to $OutputPath"
# The locale response file lists resource paths relative to Companion.
Push-Location -LiteralPath $PSScriptRoot
try {
    $log = & $compiler @options @sources
    $code = $LASTEXITCODE
} finally {
    Pop-Location
}
$log | ForEach-Object { Write-Host $_ }
if ($code -ne 0) {
    if ($env:GITHUB_ACTIONS -eq 'true') {
        $message = (@($log) -join "`n").Trim()
        if (!$message) { $message = "The C# compiler exited with code $code." }
        $escaped = $message.Replace('%', '%25').Replace("`r", '%0D').Replace("`n", '%0A')
        Write-Host "::error title=Companion build failed::$escaped"
    }
    exit $code
}
