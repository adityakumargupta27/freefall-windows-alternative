$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
$process = Start-Process .\FreefallNotch.exe -ArgumentList "--test" -WindowStyle Hidden -PassThru
if (-not $process.WaitForExit(30000)) { throw "Smoke test timed out." }
$output = Get-Content -LiteralPath notch-test.txt -Raw
if ($process.ExitCode -ne 0 -or $output -notmatch "Voice: open calculator" -or $output -notmatch "Offline demo complete") {
    throw "Smoke test failed. See notch-test.txt."
}
Write-Output "Synthetic speech and the Freefall offline demo passed."
