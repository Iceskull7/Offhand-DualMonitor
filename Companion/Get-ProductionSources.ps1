# Enumerate the same absolute source paths for production, tests and provenance.
Get-Content -LiteralPath (Join-Path $PSScriptRoot 'production.rsp') | ForEach-Object {
    (Get-Item -LiteralPath (Join-Path $PSScriptRoot $_) -ErrorAction Stop).FullName
}
