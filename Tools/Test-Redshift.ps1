[CmdletBinding()]
param(
    [ValidateSet('All', 'EditMode', 'PlayMode')]
    [string] $Mode = 'All',

    [string] $ProjectPath = (Join-Path $PSScriptRoot '..'),

    [string] $UnityPath,

    [string] $Filter,

    [ValidateRange(30, 3600)]
    [int] $TimeoutSeconds = 900
)

$ErrorActionPreference = 'Stop'
$ProjectPath = (Resolve-Path -LiteralPath $ProjectPath).Path
$versionFile = Join-Path $ProjectPath 'ProjectSettings/ProjectVersion.txt'
$version = (Select-String -LiteralPath $versionFile -Pattern '^m_EditorVersion: (\S+)$').Matches[0].Groups[1].Value

if (-not $UnityPath) {
    $UnityPath = Join-Path $env:ProgramFiles "Unity/Hub/Editor/$version/Editor/Unity.exe"
}
if (-not (Test-Path -LiteralPath $UnityPath -PathType Leaf)) {
    throw "Unity $version was not found at '$UnityPath'. Specify -UnityPath."
}

$resultsFolder = Join-Path $ProjectPath ('Library/RedshiftTests/' + [Guid]::NewGuid().ToString('N'))
New-Item -Path $resultsFolder -ItemType Directory | Out-Null
$modes = if ($Mode -eq 'All') { 'EditMode', 'PlayMode' } else { $Mode }
$failed = $false

foreach ($testMode in $modes) {
    $resultsPath = Join-Path $resultsFolder "$testMode.xml"
    $logPath = Join-Path $resultsFolder "$testMode.log"
    $editorArgs = @(
        '-batchmode', '-nographics', '-projectPath', ('"{0}"' -f $ProjectPath),
        '-runTests', '-testPlatform', $testMode, '-assemblyNames', "Redshift.Tests.$testMode",
        '-testResults', ('"{0}"' -f $resultsPath), '-logFile', ('"{0}"' -f $logPath)
    )
    if ($Filter) {
        if ($Filter.Contains('"')) { throw 'The test filter cannot contain double quotes.' }
        $editorArgs += '-testFilter', ('"{0}"' -f $Filter)
    }

    $editor = Start-Process -FilePath $UnityPath -ArgumentList $editorArgs -WindowStyle Hidden -PassThru
    if (-not $editor.WaitForExit($TimeoutSeconds * 1000)) {
        Stop-Process -InputObject $editor -ErrorAction SilentlyContinue
        Write-Warning "$testMode exceeded $TimeoutSeconds seconds. See $logPath"
        $failed = $true
        break
    }
    if (-not (Test-Path -LiteralPath $resultsPath -PathType Leaf)) {
        Write-Warning "$testMode produced no test report (Unity exit $($editor.ExitCode)). See $logPath"
        $failed = $true
        break
    }

    $report = [xml](Get-Content -LiteralPath $resultsPath -Raw)
    $run = $report.'test-run'
    Write-Host "$testMode $($run.result) ($($run.passed) passed, $($run.failed) failed, $($run.skipped) skipped)"
    if (($editor.ExitCode -ne 0) -or ([int]$run.passed -eq 0) -or ($run.result -ne 'Passed')) {
        $failed = $true
        $report.SelectNodes('//test-case[@result="Failed"]') | ForEach-Object {
            Write-Warning ("{0}: {1}" -f $_.fullname, $_.SelectSingleNode('failure/message')?.InnerText)
        }
    }
}

Write-Host "Test reports and editor logs in $resultsFolder"
if ($failed) { exit 1 }
