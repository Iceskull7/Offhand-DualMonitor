[CmdletBinding(DefaultParameterSetName = 'Source')]
param(
    # Allows the same regression to verify the Config.lua extracted from a QA archive.
    [string]$ConfigPath,
    [Parameter(ParameterSetName = 'Source')]
    [string]$SourceDirectory,
    [Parameter(Mandatory, ParameterSetName = 'Binary')]
    [string]$CompanionPath
)
$ErrorActionPreference = 'Stop'
if (!$ConfigPath) { $ConfigPath = Join-Path $PSScriptRoot '../Core/Config.lua' }
$ConfigPath = (Resolve-Path -LiteralPath $ConfigPath -ErrorAction Stop).Path
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$lua = (Get-Command lua -ErrorAction Stop).Source
$testExe = Join-Path ([IO.Path]::GetTempPath()) ('Offhand-recovery-' + [guid]::NewGuid().ToString('N') + '.exe')
try {
    $sources = @((Join-Path $PSScriptRoot 'CompanionForeverRecovery.cs'), (Join-Path $PSScriptRoot 'CompanionClientExecutableFixture.cs'))
    $fixtureArgs = @($lua, $ConfigPath)
    if ($PSCmdlet.ParameterSetName -eq 'Binary') {
        $binary = (Resolve-Path -LiteralPath $CompanionPath).Path
        $sources += '/define:PACKAGED_COMPANION'
        $fixtureArgs += $binary
        Write-Output ("Testing Companion {0}, SHA-256 {1}" -f [Diagnostics.FileVersionInfo]::GetVersionInfo($binary).FileVersion, (Get-FileHash -LiteralPath $binary).Hash)
    } else {
        if ($SourceDirectory) {
            # Released source snapshots before the Multibox partials contain four production files.
            $names = @('Program.cs','LayoutDocument.cs','WorkspaceLayoutService.cs','FlexibleWorkspaceEditor.cs')
            if (Test-Path -LiteralPath (Join-Path $SourceDirectory 'MultiboxDashboard.cs')) {
                $names += 'MultiboxDashboard.cs','MultiboxMonitorMap.cs','MultiboxWindows.cs'
            }
            if (Test-Path -LiteralPath (Join-Path $SourceDirectory 'CharacterNames.cs')) {
                $names += 'CharacterNames.cs','CharacterRoster.cs','CharacterNamesDialog.cs'
            }
            if (Test-Path -LiteralPath (Join-Path $SourceDirectory 'MultiboxSession.cs')) {
                $names += 'MultiboxSession.cs'
            }
            if (Test-Path -LiteralPath (Join-Path $SourceDirectory 'MultiboxGeometry.cs')) {
                $names += 'MultiboxGeometry.cs','MultiboxSpan.cs'
            }
            if (Test-Path -LiteralPath (Join-Path $SourceDirectory 'MultiboxSquad.cs')) {
                $names += 'MultiboxLaunchOrder.cs','MultiboxSquad.cs','MultiboxSquadDialog.cs','MultiboxSquadPlanner.cs'
            }
            $sources += $names | ForEach-Object { (Get-Item -LiteralPath (Join-Path $SourceDirectory $_)).FullName }
        } else {
            $sources += & "$PSScriptRoot/../Companion/Get-ProductionSources.ps1"
        }
    }
    & $compiler /nologo /target:exe /main:Offhand.Companion.ForeverRecoveryTest "/out:$testExe" /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll @sources
    if ($LASTEXITCODE -ne 0) { throw 'Companion recovery fixture compilation failed' }
    $fixtureArgs += (Join-Path $PSScriptRoot 'fixtures/companion-layout-recovery.lua')
    & $testExe @fixtureArgs
    if ($LASTEXITCODE -ne 0) { throw 'Companion recovery regression failed' }
} finally {
    if (Test-Path -LiteralPath $testExe) { Remove-Item -LiteralPath $testExe }
}
