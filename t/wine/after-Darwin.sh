# Picard's own window, opened from the app
$WINE 'C:\dump.exe' 'C:\dump.txt' 'Open in Picard' > /dev/null 2>&1; grep -c CLICKED "$c/dump.txt"
for i in $(seq 1 20); do sleep 3; windows | grep -E "\[Qt|Unhandled|Failed" && break; done; say "Picard's window after about $((i * 4)) s"
sleep 10; shot picard1; windows | cut -c1-400 | head -20
