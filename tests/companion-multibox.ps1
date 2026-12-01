$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'support/companion-fixture.ps1')
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$output = Join-Path ([IO.Path]::GetTempPath()) ('Offhand-multibox-' + [guid]::NewGuid().ToString('N') + '.exe')
$layoutTest = Join-Path ([IO.Path]::GetTempPath()) ('Offhand-multibox-ui-' + [guid]::NewGuid().ToString('N') + '.exe')
$source = Join-Path $PSScriptRoot '..\Companion\Source'
try {
    & $compiler /nologo /target:exe /main:Offhand.Companion.CompanionMultiboxTest "/out:$output" /r:System.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll (Join-Path $source 'Program.cs') (Join-Path $source 'LayoutDocument.cs') (Join-Path $source 'WorkspaceLayoutService.cs') (Join-Path $source 'FlexibleWorkspaceEditor.cs') (Join-Path $PSScriptRoot 'CompanionMultibox.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Multibox fixture compilation failed.' }
    Invoke-CompanionFixture 'Multibox window management' $output
    & $compiler /nologo /target:exe /main:Offhand.Companion.LayoutTest "/out:$layoutTest" /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll (Join-Path $source 'Program.cs') (Join-Path $source 'LayoutDocument.cs') (Join-Path $source 'WorkspaceLayoutService.cs') (Join-Path $source 'FlexibleWorkspaceEditor.cs') (Join-Path $PSScriptRoot 'CompanionLayout.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Multibox UI fixture compilation failed.' }
    Invoke-CompanionFixture 'Multibox dashboard' $layoutTest @('--multibox')
} catch {
    Write-CompanionFailure $_.Exception.Message
    throw
} finally {
    if (Test-Path -LiteralPath $layoutTest) { Remove-Item -LiteralPath $layoutTest }
    if (Test-Path -LiteralPath $output) { Remove-Item -LiteralPath $output }
}
