# Builds and runs the self test, all parts at the same time. Shows only what matters: errors, failed tests, duration.
# powershell -NoProfile -ExecutionPolicy Bypass -File tests\Check.ps1            everything
# powershell -NoProfile -ExecutionPolicy Bypass -File tests\Check.ps1 Keys,Tidy  only these parts, while working on something
# Screenshots: %TEMP%\PhotoSorterCheck\shots, full output of each part: %TEMP%\PhotoSorterCheck\<part>.txt
param([string]$Parts = 'Core,Basics,Folders,Keys,Similar,Dissolve,Cleanup,Reference,View,Tidy')
$clock = [Diagnostics.Stopwatch]::StartNew()
[Console]::OutputEncoding = New-Object Text.UTF8Encoding $false
$v2 = Split-Path $PSScriptRoot; $exe = Join-Path $v2 'obj\Release\PhotoSorter.exe'
$out = Join-Path ([IO.Path]::GetTempPath()) 'PhotoSorterCheck'; $shots = Join-Path $out 'shots'
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory $shots | Out-Null

# The copy to bin fails while the user has the program open. That is fine, Start.cmd takes the new one over.
$sources = @(Get-ChildItem (Join-Path $v2 'src') -Recurse -File) + (Get-Item (Join-Path $v2 'PhotoSorter.csproj'))
$newest = ($sources | Measure-Object LastWriteTime -Maximum).Maximum
if ((Test-Path $exe) -and (Get-Item $exe).LastWriteTime -gt $newest) { 'Build: up to date' }
else {
    $log = & cmd /c "`"$v2\build.cmd`"" 2>&1 | ForEach-Object { "$_" }
    $errors = $log | Where-Object { $_ -match 'error (?!MSB3027|MSB3021)' } | Select-Object -Unique -First 10
    if ($errors -or -not (Test-Path $exe) -or (Get-Item $exe).LastWriteTime -le $newest) { 'BUILD FAILED'; $errors; if (-not $errors) { $log | Select-Object -Last 10 }; exit 1 }
    'Build: OK ({0:0} s)' -f $clock.Elapsed.TotalSeconds
}

$runs = $Parts -split ',' | ForEach-Object {
    $p = Start-Process powershell -WindowStyle Hidden -PassThru -RedirectStandardOutput "$out\$_.txt" -RedirectStandardError "$out\$_.err" -ArgumentList "-NoProfile -ExecutionPolicy Bypass -STA -File `"$PSScriptRoot\SelfTest.ps1`" -Part $_ -Exe `"$exe`" -ShotFolder `"$shots`" -VideoFolder `"$PSScriptRoot\videos`""
    [void]$p.Handle # keeps the exit code
    [pscustomobject]@{ Name = $_; Process = $p }
}
$bad = 0; $start = Get-Date
foreach ($r in $runs) {
    if (-not $r.Process.WaitForExit([Math]::Max(1000, 120000 - [int]((Get-Date) - $start).TotalMilliseconds))) {
        $r.Process.Kill(); $bad++; "$($r.Name): HANGS, stopped after 2 minutes. Last lines:"; Get-Content "$out\$($r.Name).txt" -Encoding UTF8 -Tail 3; continue
    }
    $text = @(Get-Content "$out\$($r.Name).txt" -Encoding UTF8); $err = @(Get-Content "$out\$($r.Name).err" -Encoding UTF8)
    $ok = $r.Process.ExitCode -eq 0 -and $text[-1] -eq 'ALL PASSED'
    '{0,-10} {1,3} passed, {2:0} s{3}' -f $r.Name, @($text -match '^PASS').Count, ($r.Process.ExitTime - $r.Process.StartTime).TotalSeconds, $(if ($ok) { '' } else { '  FAILED' })
    if (-not $ok) { $bad++; $text | Where-Object { $_ -match '^FAIL|^      ' }; $shown = ($err | Select-Object -First 5) -join "`n"; if ($shown -and $shown -eq $last) { '      same error as above' } else { $shown }; $last = $shown }
}
'{0} after {1:0} s' -f $(if ($bad) { "$bad PARTS FAILED" } else { 'ALL PASSED' }), $clock.Elapsed.TotalSeconds
exit [int]($bad -gt 0)
