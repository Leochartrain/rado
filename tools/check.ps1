# Single verification command: build, tests, Sim purity, main scene opens without errors.
. "$PSScriptRoot\env.ps1"
$fail = 0
function Step($name, $ok) { if ($ok) { "OK    $name" } else { "ECHEC $name"; $script:fail = 1 } }
& $Dotnet build "$Root\game\Rado.csproj" -v q; Step 'compilation du jeu' ($LASTEXITCODE -eq 0)
& $Dotnet test "$Root\tests\Rado.Sim.Tests" -c Release -v q; Step 'tests de la simulation' ($LASTEXITCODE -eq 0)
$godotRefs = Get-ChildItem "$Root\src\Rado.Sim" -Recurse -Include *.cs, *.csproj | Where-Object FullName -notmatch '\\(obj|bin)\\' | Select-String 'Godot\.|using Godot'
Step 'Rado.Sim sans Godot' (-not $godotRefs)
try { Get-Content "$Root\game\text\fr.json" -Raw -Encoding utf8 | ConvertFrom-Json | Out-Null; $json = $true } catch { $json = $false }
Step 'textes valides' $json
$log = & $GodotConsole --headless --path "$Root\game" --quit-after 240 -- --seed=1 --demo | Out-String
$bad = [regex]::Matches($log, '(?m)^(SCRIPT ERROR|ERROR|Unhandled).*')
Step 'scene principale sans erreur' ($bad.Count -eq 0)
$bad | Select-Object -First 5 | ForEach-Object { $_.Value }
$log = & $GodotConsole --headless --path "$Root\game" -- --seed=1 --give --selftest --save=user://test/selftest.json | Out-String
Step 'commandes du joueur (clics et touches)' ($log -match 'SELFTEST PASS')
[regex]::Matches($log, '(?m)^SELFTEST.*FAIL.*') | ForEach-Object { $_.Value }
exit $fail
