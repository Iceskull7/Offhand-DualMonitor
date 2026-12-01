# Keep PowerShell compilation and provenance in sync with build.bat's csc response file.
Get-Content -LiteralPath (Join-Path $PSScriptRoot 'production.rsp') | ForEach-Object {
    (Get-Item -LiteralPath (Join-Path $PSScriptRoot $_) -ErrorAction Stop).FullName
}
