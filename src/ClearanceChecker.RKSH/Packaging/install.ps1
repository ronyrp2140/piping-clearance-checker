# Optional installation by the user. This is never run by build, tests or packaging.
$ErrorActionPreference='Stop'
try {
    if(Get-Process Roamer -ErrorAction SilentlyContinue){throw 'Close Navisworks yourself before installing.'}
    $source=Join-Path $PSScriptRoot 'ClearanceChecker.RKSH.bundle'
    foreach($row in (Import-Csv (Join-Path $PSScriptRoot 'SHA256SUMS.csv'))){if((Get-FileHash (Join-Path $PSScriptRoot $row.File)).Hash -ne $row.SHA256){throw "Package hash mismatch: $($row.File)"}}
    $parent=Join-Path $env:APPDATA 'Autodesk\ApplicationPlugins'
    $target=Join-Path $parent 'ClearanceChecker.RKSH.bundle'
    if(Test-Path -LiteralPath $target){throw "An existing Clearance Checker is present at $target. Close Navisworks, move that existing bundle into a safe backup folder, then run this installer again. Keep the backup until the new version is verified."}
    New-Item -ItemType Directory -Force $parent|Out-Null
    Copy-Item -LiteralPath $source -Destination $target -Recurse
    Write-Host 'Installed. Open Manage 2027 > Piping Review > Clearance Checker.'
} catch {Write-Host $_.Exception.Message;exit 1}
