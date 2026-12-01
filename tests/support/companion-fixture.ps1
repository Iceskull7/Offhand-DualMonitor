# Include the native assertion in the Actions annotation, even when the runner hides its log.
function Write-CompanionFailure([string]$Message) {
    if ($env:GITHUB_ACTIONS -eq 'true') {
        $messageText = ($Message -replace '[\x00-\x1f\x7f]+', ' ').Trim()
        if ($messageText.Length -gt 1200) { $messageText = $messageText.Substring(0, 1200) }
        Write-Host ('::error::' + $messageText.Replace('%', '%25'))
    }
}

function Invoke-CompanionFixture([string]$Name, [string]$Executable, [string[]]$FixtureArguments) {
    # Windows PowerShell wraps redirected stderr in ErrorRecord objects.
    $ErrorActionPreference = 'Continue'
    $lines = @(& $Executable @FixtureArguments 2>&1 | ForEach-Object { $_.ToString() })
    $code = $LASTEXITCODE
    $lines | ForEach-Object { Write-Host $_ }
    if ($code -ne 0) {
        $detail = ($lines | Where-Object { $_.Trim() -and $_ -notmatch '^PASS:' } | Select-Object -First 8) -join ' '
        throw "$Name failed (exit $code). $detail"
    }
}
