# Single verification command: build, tests, Sim purity, texts, main scene, real player input.
# The slow steps do not depend on each other: they run at the same time.
. "$PSScriptRoot\env.ps1"
$fail = 0
function Step($name, $ok) { if ($ok) { "OK    $name" } else { "ECHEC $name"; $script:fail = 1 } }
$tmp = Join-Path $env:TEMP "rado-check-$PID"
New-Item -ItemType Directory -Force $tmp | Out-Null
function Launch($name, $exe, $arguments) {
    $p = Start-Process $exe -ArgumentList $arguments -PassThru -NoNewWindow -RedirectStandardOutput "$tmp\$name.out" -RedirectStandardError "$tmp\$name.err"
    $null = $p.Handle # keeps ExitCode readable
    $p
}
function Output($name) { (Get-Content "$tmp\$name.out", "$tmp\$name.err" -Raw -Encoding utf8) -join "`n" }

& $Dotnet build "$Root\game\Rado.csproj" -v q; Step 'compilation du jeu' ($LASTEXITCODE -eq 0)
& $Dotnet build "$Root\tests\Rado.Sim.Tests" -c Release -v q | Out-Null; Step 'compilation des tests' ($LASTEXITCODE -eq 0)
& $GodotConsole --headless --path "$Root\game" --import 2>&1 | Out-Null

$game = "--headless --path `"$Root\game`""
$tests = Launch 'tests' $Dotnet "test `"$Root\tests\Rado.Sim.Tests`" -c Release --no-build -v q"
$scene = Launch 'scene' $GodotConsole "$game --quit-after 240 -- --seed=1 --demo"
$self  = Launch 'self' $GodotConsole "$game -- --seed=1 --give --selftest --save=user://test/selftest.json"

$godotRefs = Get-ChildItem "$Root\src\Rado.Sim" -Recurse -Include *.cs, *.csproj | Where-Object FullName -notmatch '\\(obj|bin)\\' | Select-String 'Godot\.|using Godot'
Step 'Rado.Sim sans Godot' (-not $godotRefs)
try { Get-Content "$Root\game\text\fr.json" -Raw -Encoding utf8 | ConvertFrom-Json | Out-Null; $json = $true } catch { $json = $false }
Step 'textes valides' $json

$scene.WaitForExit(); $self.WaitForExit(); $tests.WaitForExit()
Step 'tests de la simulation' ($tests.ExitCode -eq 0)
[regex]::Matches((Output 'tests'), '(?m)^.*(\[FAIL\]|Failed!|Passed!).*') | ForEach-Object { $_.Value }
$bad = [regex]::Matches((Output 'scene'), '(?m)^(SCRIPT ERROR|ERROR|Unhandled).*')
Step 'scene principale sans erreur' ($bad.Count -eq 0)
$bad | Select-Object -First 5 | ForEach-Object { $_.Value }
$log = Output 'self'
Step 'commandes du joueur (clics et touches)' ($log -match 'SELFTEST PASS')
if ($log -notmatch 'SELFTEST PASS') { $log | Out-File "$Root\captures\self-echec.log" -Encoding utf8 }
[regex]::Matches($log, '(?m)^(SELFTEST.*FAIL|SCRIPT ERROR|TIMEOUT|ERROR: System).*') | ForEach-Object { $_.Value }
Remove-Item $tmp -Recurse -Force
exit $fail
