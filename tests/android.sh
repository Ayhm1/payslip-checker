#!/bin/bash
# Installs the APK on a running emulator and uses it: first start, widget taps with the app closed, then the app again.
set -e
mkdir -p out/shots
app=com.ayhm1.payslip
shot() { adb exec-out screencap -p > "out/shots/$1.png"; }
# Empty while a new window is still opening.
screen() { adb shell uiautomator dump /sdcard/ui.xml > /dev/null || true; adb shell cat /sdcard/ui.xml || true; }
# Waits for a text on the screen, then prints its middle point.
find_text() {
  for _ in $(seq 20); do
    now=$(screen)
    # The emulator's own launcher can freeze, and its warning covers the app until it is answered.
    wait=$(echo "$now" | grep "Launcher isn" | grep -oP 'text="Wait".*?bounds="\K[^"]+' | tr -c '0-9\n' ' ')
    if [ -n "$wait" ]; then adb shell input tap $(echo "$wait" | awk '{print int(($1+$3)/2), int(($2+$4)/2)}'); sleep 2; continue; fi
    at=$(echo "$now" | grep -oP "(text|content-desc)=\"[^\"]*$1[^\"]*\".*?bounds=\"\K[^\"]+" | head -1 | tr -c '0-9\n' ' ')
    if [ -n "$at" ]; then echo "$at" | awk '{print int(($1+$3)/2), int(($2+$4)/2)}'; return; fi
    sleep 2
  done
  shot "missing-$RANDOM"; echo "Not on screen: $1" >&2; screen >&2; adb logcat -d | grep -E 'FATAL|AndroidRuntime|mono|DOTNET|Payslip|ayhm1' | tail -150 >&2; return 1
}
tap() { adb shell input tap $(find_text "$1"); }
# The same broadcast that the widget's buttons send. A second tap within 3 seconds does not count.
widget() { sleep 3; adb shell am broadcast -n $app/$app.Widget -a "$app.TAP_$1" > /dev/null; sleep 1; }
# The widget is on the second page of the home screen. A second press always goes to the first.
home() { adb shell input keyevent HOME; sleep 2; adb shell input keyevent HOME; sleep 2; adb shell input swipe 900 1100 100 1100 200; sleep 2; }
open() { adb shell am start -W -n $app/$app.MainActivity > /dev/null; }
# The connection can drop for a moment right after a start.
root() { for _ in 1 2 3 4 5; do adb root && break; sleep 5; done; adb wait-for-device; }

adb install -r out/apk/$app-Signed.apk
adb logcat -c
# The emulator's own launcher is slow and its warnings cover the app.
adb shell settings put global hide_error_dialogs 1
# Only the phone itself may send the widget's taps, so the test needs its rights.
root
open
find_text 'English'; shot 1-welcome
tap 'عربي'; find_text 'أجر الساعة'; shot 1-hourly-pay
tap 'أجر الساعة'; adb shell input text 52; adb shell input keyevent 66; find_text 'بلش شغل'
# The settings tab, by its place, because other texts name it too. The button is at its end.
adb shell input tap 150 2240; sleep 2; adb shell input swipe 500 1900 500 300; sleep 1; adb shell input swipe 500 1900 500 300; sleep 1
tap 'حط الويدجت'; sleep 3; shot 2-pin-widget
tap 'Add' ; sleep 3; adb shell input keyevent HOME; sleep 3; shot 3-home

widget shift; sleep 4; shot 4-widget-working
adb shell am force-stop $app
open
find_text 'خلّص شغل'; shot 5-app-working
for round in 1 2 3 4 5 6; do
  adb shell input keyevent HOME; widget shift; open; find_text 'بلش شغل' > /dev/null
  adb shell input keyevent HOME; widget shift; open; find_text 'خلّص شغل' > /dev/null
  echo "Round $round works"
done
home; widget shift; sleep 1; shot 6-widget-done
open; find_text 'بلش شغل'; shot 6-app-done
home; widget rest; sleep 1; shot 7-widget-rest
open; find_text 'خلّص عطلة'; shot 8-app-rest
# What was just saved must survive the app being killed at once.
adb shell am force-stop $app; open; find_text 'خلّص عطلة'

# A nine hour shift with the app closed and the phone restarted in between, using only the widget.
root; adb shell settings put global auto_time 0
# Later than now, because the clock must not run backwards, and in a month of its own, because the taps above may have saved a minute.
first=$(date -d "$(date +%Y-%m-01) + 1 month" +%F)
tuesday=$(date -d "$first + $(((9 - $(date -d "$first" +%u)) % 7)) days" +%F)
set_clock() { adb shell date "$(date -d "$tuesday" +%m%d)$1$(date -d "$tuesday" +%Y).$2"; }
set_clock 0700 10; widget shift; home; find_text 'الإضافي من 16:06'; shot 9-long-start
adb shell am force-stop $app
adb reboot; adb wait-for-device; adb shell 'while [ -z "$(getprop sys.boot_completed)" ]; do sleep 1; done'; sleep 15
root
adb shell settings put global auto_time 0; set_clock 1605 40; sleep 2
widget shift; adb shell wm dismiss-keyguard; home
# The app is still closed, so the widget worked out this money by itself.
find_text '₪446'; shot 10-long-end
open; find_text 'آخر وردية'; sleep 2; shot 11-long-saved
saved=$(adb shell cat /data/data/$app/files/state.json)
echo "$saved" | grep -o "\"Date\":\"$tuesday\",\"Start\":\"07:00:00\",\"End\":\"16:05:00\""

# Back closes the open day before it leaves the app.
# The message can cover the calendar until it fades. The comma tells the day from the last shift line, which names it too.
sleep 12; cell="الثلاثاء $(date -d "$tuesday" +%-d),"
adb shell input swipe 500 1800 500 900; sleep 2; tap "$cell"; sleep 2; find_text 'اشتغلت'; shot 12-day
adb shell input keyevent BACK; sleep 2; find_text 'بلش شغل'
adb shell input tap 150 2240; sleep 2; adb shell input swipe 500 1900 500 300; sleep 1; adb shell input swipe 500 1900 500 300; sleep 1
tap 'احفظ نسخة'; sleep 3; shot 13-save-backup
tap '(?i:save)'; sleep 3; shot 14-saved
size=$(adb shell 'cat /sdcard/Download/payslip-*.json | wc -c'); echo "Backup file: $size bytes"; [ "$size" -gt 100 ]
echo "Internet permission: $(adb shell dumpsys package $app | grep -c 'android.permission.INTERNET' || true)"

# The phone's dark theme, for the pictures.
adb shell cmd uimode night yes; home; shot 14-dark
widget rest; sleep 1; shot 14-dark-rest
widget rest; widget shift; sleep 1; shot 14-dark-working
open; sleep 2; adb shell input tap 900 2240; find_text 'خلّص شغل'; shot 14-dark-app
home; widget shift; adb shell cmd uimode night no

# The widget in its other sizes, for the pictures: hold it, then pull an edge of its frame.
pull() {
  read -r a b c d <<< "$(screen | grep -oP 'class="[^"]*AppWidgetHostView".*?bounds="\K[^"]+' | grep -v '\[0,0\]' | tail -1 | tr -c '0-9\n' ' ' | tr -s ' ')"
  echo "Widget at $a $b $c $d"; x=$(((a + c) / 2)); y=$(((b + d) / 2))
  adb shell input swipe $((x + 40)) $((y - 40)) $((x + 40)) $((y - 40)) 1200; sleep 1; shot "$2-frame"
  if [ "$1" = down ]; then adb shell input swipe $x $d $x $((d + 700)) 1500
  elif [ "$1" = up ]; then adb shell input swipe $x $d $x $((b + 60)) 1500
  else adb shell input swipe $a $y $((c - 120)) $y 1500; fi
  sleep 1; adb shell input tap 540 2000; sleep 2; shot "$2"
}
home
pull down 15-tall || true
widget shift; sleep 2; shot 16-tall-working
pull up 17-low || true
pull side 18-small || true
# The phone's own clock, which opens from a time field in the app's colors.
open; sleep 2; adb shell input swipe 500 1800 500 900; sleep 2
if tap "$cell" && sleep 2 && tap 'لحد'; then
  sleep 2; shot 19-time-picker; adb shell input keyevent BACK
  adb shell cmd uimode night yes; sleep 3; tap 'لحد' && sleep 2 && shot 19-time-picker-dark || true
fi
adb logcat -d | grep -E 'chromium|FATAL|AndroidRuntime|mono' | tail -20
echo PASSED
