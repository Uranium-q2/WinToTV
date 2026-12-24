# Builds and runs the tests. EngineTest records this PC's screen to a temporary file, which is then deleted.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$out = Join-Path $env:TEMP "WinToTV-tests-$PID"; New-Item -ItemType Directory $out | Out-Null
$failed = 0
try {
    foreach ($t in 'EngineTest', 'DiscoveryTest') {
        & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /platform:x64 /out:$out\$t.exe /r:System.Xml.Linq.dll,System.Windows.Forms.dll,System.Drawing.dll src\*.cs tests\$t.cs
        if ($LASTEXITCODE) { throw "$t did not build." }
    }
    foreach ($mode in '1920 1080 30', '1920 1080 60', '1280 720 30') { "--- $mode"; & $out\EngineTest.exe $out\out.ts $mode.Split(' '); $failed += $LASTEXITCODE }
    '--- discovery (needs a TV on this network)'; & $out\DiscoveryTest.exe; $failed += $LASTEXITCODE
} finally { Remove-Item -Recurse $out }
exit $failed
