. $PSScriptRoot/lib.ps1; . $PSScriptRoot/media.ps1
curl.exe -sSL -o "$d\picard.exe" https://github.com/metabrainz/picard/releases/latest/download/MusicBrainz-Picard-3.0.6.exe
$ini = [regex]::Match((Get-Content -Raw "$PSScriptRoot\..\src\Core\SongFixer.cs"), '(?s)PicardSettings = """(.*?)"""').Groups[1].Value -replace '(?m)^ +', ''
Set-Content -Encoding ascii "$d\p.ini" $ini; Say ($ini -replace '\s+', ' ')
$cases = @(@('Adele', 'Someone Like You', 285), @('The Weeknd', 'Blinding Lights', 200), @('Queen', 'Bohemian Rhapsody', 355), @('Michael Jackson', 'Billie Jean', 294),
  @('Mark Ronson', 'Uptown Funk', 270), @('Ed Sheeran', 'Shape of You', 234), @('Nirvana', 'Smells Like Teen Spirit', 301), @('Burna Boy', 'Last Last', 173),
  @('Rick Astley', 'Never Gonna Give You Up', 213), @('Coldplay', 'Yellow', 269), @('Davido', 'Fall', 240), @('Toto', 'Africa', 295), @('Yo Maps', 'So Mone', 230), @('Eminem', 'Lose Yourself', 326))
New-Item -ItemType Directory "$d\w" | Out-Null; $n = 10
foreach ($c in $cases) { $n++; & $ff -loglevel error -y -f lavfi -i "aevalsrc=0.2*sin($(300 + $n)*2*PI*t)*sin($n*t)+0.1*random(0):s=22050:d=$($c[2])" -ac 1 -b:a 32k -metadata "artist=$($c[0])" -metadata "title=$($c[1])" "$d\w\$n.mp3" }
$env:QT_QPA_PLATFORM = 'offscreen'
$p = Launch "$d\picard.exe" (@('-c', "$d\p.ini", '-s', '-M', '-N', '-P', '--no-crash-dialog', '-e', 'LOAD') + (Get-ChildItem "$d\w").FullName + @('-e', 'LOOKUP', 'UNCLUSTERED', '-e', 'SAVE_MODIFIED', '-e', 'QUIT', 'FORCE'))
Say "exited $($p.WaitForExit(240000))"; Tags "$d\w"
