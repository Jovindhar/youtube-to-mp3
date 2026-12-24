# Picard's own window: first with one song, then with all of them while it is open
click() { eval "$(xdotool getwindowgeometry --shell "$app")"; xdotool mousemove $((X + $1)) $((Y + $2)) click 1; }
app=$(xdotool search --name "YouTube to MP3" | tail -1)
click 150 287; sleep 1; click 72 629
for i in $(seq 1 40); do sleep 1; xdotool search --name "MusicBrainz Picard" > /dev/null 2>&1 && break; done; sleep 8; say "Picard's window after $i s"; shot picard1
xdotool search --name "^MusicBrainz Picard" windowmove 0 0; sleep 1; xdotool windowraise "$app"; sleep 1; click 400 500; sleep 1; click 72 629; sleep 12; shot picard2
