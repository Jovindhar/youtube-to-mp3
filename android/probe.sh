#!/bin/bash
# TEMPORARY: not for main.
adb logcat -c
./gradlew connectedDebugAndroidTest; code=$?
echo "== PROBE"; adb logcat -d -s PROBE:I | cut -c1-900
shot() { adb exec-out screencap -p > /tmp/s.png; convert /tmp/s.png -resize 400x -colors 64 /tmp/$1.png 2>/dev/null || cp /tmp/s.png /tmp/$1.png; echo "SHOT-BEGIN $1"; base64 -w 1000 /tmp/$1.png; echo "SHOT-END"; }
tap() { adb shell uiautomator dump /sdcard/u.xml >/dev/null; b=$(adb shell cat /sdcard/u.xml | grep -oP "text=\"$1\"[^>]*bounds=\"\K[^\"]*" | head -1 | tr '[],' '   '); set -- $b; echo "tap $1 $2 $3 $4"; [ -n "$1" ] && adb shell input tap $((($1+$3)/2)) $((($2+$4)/2)); }
keytool -genkeypair -keystore /tmp/t.jks -storepass probe123 -alias app -keyalg RSA -dname CN=t
KEYSTORE_FILE=/tmp/t.jks KEYSTORE_PASSWORD=probe123 ./gradlew assembleRelease 2>&1 | tail -3
adb install -r app/build/outputs/apk/release/app-x86_64-release.apk
adb logcat -c
adb shell "am start -W -n io.github.jovindhar.youtubetomp3/.MainActivity -a android.intent.action.SEND -t text/plain --es android.intent.extra.TEXT 'https://youtu.be/jNQXAC9IVRw https://youtu.be/YQHsXMglC9A'"
sleep 4; shot start
tap "Wait"; sleep 1; tap "Options"; sleep 2; shot options; tap "Done"; sleep 1
tap "Download MP3s"; sleep 3; tap "Allow"; sleep 4; shot begun
adb shell input keyevent HOME; sleep 2; adb shell cmd statusbar expand-notifications; sleep 2; shot notification; adb shell cmd statusbar collapse
sleep 60; adb shell cmd statusbar expand-notifications; sleep 2; shot after; adb shell cmd statusbar collapse
adb shell am start -W -n io.github.jovindhar.youtubetomp3/.MainActivity; sleep 3; shot end
adb logcat -d -s AndroidRuntime:E ActivityManager:W | grep -A15 -i youtubetomp3 | head -60
adb shell content query --uri content://media/external/audio/media --projection _display_name:artist:album:relative_path
exit $code
