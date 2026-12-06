$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'support/companion-fixture.ps1')
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$output = Join-Path ([IO.Path]::GetTempPath()) ('Offhand-multibox-' + [guid]::NewGuid().ToString('N') + '.exe')
$layoutTest = Join-Path ([IO.Path]::GetTempPath()) ('Offhand-multibox-ui-' + [guid]::NewGuid().ToString('N') + '.exe')
$hoverTest = Join-Path ([IO.Path]::GetTempPath()) ('Offhand-multibox-hover-' + [guid]::NewGuid().ToString('N') + '.exe')
$rosterTest = Join-Path ([IO.Path]::GetTempPath()) ('Offhand-character-roster-' + [guid]::NewGuid().ToString('N') + '.exe')
$exitTest = Join-Path ([IO.Path]::GetTempPath()) ('Offhand-multibox-exit-' + [guid]::NewGuid().ToString('N') + '.exe')
$sessionTest = Join-Path ([IO.Path]::GetTempPath()) ('Offhand-multibox-session-' + [guid]::NewGuid().ToString('N') + '.exe')
try {
    & $compiler /nologo /target:exe /main:Offhand.Companion.CompanionMultiboxSessionTest "/out:$sessionTest" /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll (& "$PSScriptRoot/../Companion/Get-ProductionSources.ps1") (Join-Path $PSScriptRoot 'CompanionMultiboxSession.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Multibox session fixture compilation failed.' }
    Invoke-CompanionFixture 'Multibox session persistence' $sessionTest
    & $compiler /nologo /define:UI_PREVIEW /target:exe /main:Offhand.Companion.CompanionMultiboxExitTest "/out:$exitTest" /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll (& "$PSScriptRoot/../Companion/Get-ProductionSources.ps1") (Join-Path $PSScriptRoot 'CompanionMultiboxExit.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Multibox exit and reopen fixture compilation failed.' }
    Invoke-CompanionFixture 'Multibox exit and reopen' $exitTest
    & $compiler /nologo /target:exe /main:Offhand.Companion.CompanionCharacterRosterTest "/out:$rosterTest" /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll (& "$PSScriptRoot/../Companion/Get-ProductionSources.ps1") (Join-Path $PSScriptRoot 'CompanionCharacterRoster.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Character roster fixture compilation failed.' }
    Invoke-CompanionFixture 'Character names from the selected installation' $rosterTest
    & $compiler /nologo /target:exe /main:Offhand.Companion.CompanionMultiboxTest "/out:$output" /r:System.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll (& "$PSScriptRoot/../Companion/Get-ProductionSources.ps1") (Join-Path $PSScriptRoot 'CompanionMultibox.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Multibox fixture compilation failed.' }
    Invoke-CompanionFixture 'Multibox window management' $output
    & $compiler /nologo /target:exe /main:Offhand.Companion.CompanionMultiboxHoverTest "/out:$hoverTest" /r:System.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll (& "$PSScriptRoot/../Companion/Get-ProductionSources.ps1") (Join-Path $PSScriptRoot 'CompanionMultiboxHover.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Multibox hover fixture compilation failed.' }
    Invoke-CompanionFixture 'Multibox borderless client resize' $hoverTest @('--resize-check')
    Invoke-CompanionFixture 'Multibox foreground transfer' $hoverTest
    & $compiler /nologo /target:exe /main:Offhand.Companion.LayoutTest "/out:$layoutTest" /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll (& "$PSScriptRoot/../Companion/Get-ProductionSources.ps1") (Join-Path $PSScriptRoot 'CompanionLayout.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Multibox UI fixture compilation failed.' }
    Invoke-CompanionFixture 'Multibox dashboard' $layoutTest @('--multibox')
} catch {
    Write-CompanionFailure $_.Exception.Message
    throw
} finally {
    if (Test-Path -LiteralPath $rosterTest) { Remove-Item -LiteralPath $rosterTest }
    if (Test-Path -LiteralPath $hoverTest) { Remove-Item -LiteralPath $hoverTest }
    if (Test-Path -LiteralPath $layoutTest) { Remove-Item -LiteralPath $layoutTest }
    if (Test-Path -LiteralPath $output) { Remove-Item -LiteralPath $output }
}
