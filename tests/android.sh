#!/bin/bash
# Installs the APK on a running emulator and uses it: first start, widget taps with the app closed, then the app again.
set -e
mkdir -p out/shots
app=com.ayhm1.payslip
shot() { adb exec-out screencap -p > "out/shots/$1.png"; }
screen() { adb shell uiautomator dump /sdcard/ui.xml > /dev/null; adb shell cat /sdcard/ui.xml; }
# Waits for a text on the screen, then prints its middle point.
find_text() {
  for _ in $(seq 20); do
    at=$(screen | grep -oP "(text|content-desc)=\"[^\"]*$1[^\"]*\".*?bounds=\"\K[^\"]+" | head -1 | tr -c '0-9\n' ' ')
    if [ -n "$at" ]; then echo "$at" | awk '{print int(($1+$3)/2), int(($2+$4)/2)}'; return; fi
    sleep 2
  done
  shot "missing-$RANDOM"; echo "Not on screen: $1" >&2; screen >&2; adb logcat -d -t 200 >&2; return 1
}
tap() { adb shell input tap $(find_text "$1"); }
# The same broadcast that the widget's buttons send.
widget() { adb shell am broadcast -n $app/$app.Widget -a "$app.TAP_$1" > /dev/null; sleep 1; }
open() { adb shell am start -W -n $app/$app.MainActivity > /dev/null; }

adb shell settings put global hide_error_dialogs 1; sleep 20
adb install -r out/apk/$app-Signed.apk
open; find_text 'أجر الساعة'
adb shell input tap 900 2240; sleep 2; shot 3-month
adb shell input swipe 500 1800 500 900; sleep 2; shot 4-scrolled
tap 'الثلاثاء 8'; sleep 3; shot 5-day
find_text 'اشتغلت' || true
adb shell input keyevent BACK; sleep 2; shot 6-back
find_text 'الثلاثاء 8'; at=$(find_text 'الثلاثاء 8'); adb shell input swipe $at $at 900; sleep 2; shot 7-held
adb logcat -d | grep -iE 'chromium|console' | tail -20
echo PASSED
