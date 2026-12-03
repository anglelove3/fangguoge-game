$godot = "D:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe"
$proj = "D:\游戏创作\开始懂了（基于放过哥的故事）"
$scenes = Get-ChildItem -Path "$proj\scenes" -Recurse -Filter *.tscn | ForEach-Object {
    "res://" + $_.FullName.Substring($proj.Length + 1).Replace("\", "/")
}
$fail = 0
foreach ($s in $scenes) {
    $tmp = [System.IO.Path]::GetTempFileName()
    cmd /c "`"$godot`" --headless --path `"$proj`" `"$s`" --quit-after 100 > `"$tmp`" 2>&1"
    $errs = Get-Content $tmp | Where-Object {
        $_ -match "^(ERROR|SCRIPT ERROR)" -and $_ -notmatch "resources still in use|ObjectDB instances leaked"
    }
    Remove-Item $tmp -ErrorAction SilentlyContinue
    if ($errs) {
        $fail++
        Write-Host "FAIL $s"
        $errs | Select-Object -First 3 | ForEach-Object { Write-Host "   $_" }
    } else {
        Write-Host "OK   $s"
    }
}
Write-Host "=== $($scenes.Count) scenes, $fail failed ==="
