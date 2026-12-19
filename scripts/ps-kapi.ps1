[CmdletBinding()]
param([switch]$SkipAnalyzer)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSEdition -ne 'Desktop' -or $PSVersionTable.PSVersion.ToString(2) -ne '5.1') {
    throw 'Run with Windows PowerShell 5.1 (powershell.exe).'
}

$root = Split-Path -Parent $PSScriptRoot
$files = git -C $root -c core.quotepath=false ls-files -- '*.ps1'
if ($LASTEXITCODE -ne 0 -or !$files) { throw 'Cannot enumerate tracked scripts.' }

$failed = $false
foreach ($file in $files) {
    $path = Join-Path $root $file
    $bytes = [IO.File]::ReadAllBytes($path)
    if ($bytes.Length -ge 3 -and [BitConverter]::ToString($bytes, 0, 3) -eq 'EF-BB-BF') {
        Write-Error "${file}: UTF-8 BOM" -ErrorAction Continue
        $failed = $true
    }
    $errors = $null
    $null = [System.Management.Automation.Language.Parser]::ParseFile($path, [ref]$null, [ref]$errors)
    foreach ($issue in $errors) {
        Write-Error "${file}: $issue" -ErrorAction Continue
        $failed = $true
    }
    if (!$SkipAnalyzer) {
        $issues = Invoke-ScriptAnalyzer -Path $path -Severity Error
        if ($issues) {
            $issues | Format-Table -AutoSize -Wrap
            $failed = $true
        }
    }
}
if ($failed) { throw 'PowerShell validation failed.' }
