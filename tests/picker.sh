#!/bin/bash
# Pictures of the phone's own clock, calendar and list, opened from the app, and taps on a day right after coming back.
source <(sed '/^adb install/,$d' tests/android.sh)
set +e
adb install -r out/apk/$app-Signed.apk
adb shell settings put global hide_error_dialogs 1
root; open; tap 'عربي'; tap 'أجر الساعة'; adb shell input text 52; adb shell input keyevent 66; find_text 'بلش شغل'
adb shell settings put global auto_time 0
day=$(date -d tomorrow +%F); at() { adb shell date "$(date -d "$day" +%m%d)$1$(date -d "$day" +%Y).$2"; }
names=(الاثنين الثلاثاء الأربعاء الخميس الجمعة السبت الأحد); cell="${names[$(date -d "$day" +%u)-1]} $(date -d "$day" +%-d),"
at 0700 10; widget shift; at 1605 40; sleep 2; widget shift; sleep 2
spinner() { adb shell input tap $(screen | grep -oP 'class="android.widget.Spinner"[^>]*?bounds="\K[^"]+' | sed -n "$1p" | tr -c '0-9\n' ' ' | awk '{print int(($1+$3)/2), int(($2+$4)/2)}'); }
back() { adb shell input keyevent BACK; sleep 2; }
night() { adb shell cmd uimode night "$1"; sleep 3; }

for n in 1 2 3 4 5 6; do
  adb shell input keyevent HOME; widget shift; open; sleep 2; adb shell input swipe 500 1800 500 900; sleep 2
  at=$(find_text "$cell"); adb shell input tap $at; sleep 2; shot "day-$n"
  if screen | grep -q 'وردية تانية'; then echo "Day $n opened by $at"; back; else echo "Day $n NOT opened by $at"; fi
done

adb shell input tap $(find_text "$cell"); sleep 2
for t in no yes; do night $t; spinner 1; sleep 3; shot "time-$t"; back; done
night no; tap 'كرّرها'; sleep 2; adb shell input swipe 500 1800 500 1200; sleep 2; shot repeat
for t in no yes; do night $t; spinner 3; sleep 3; shot "date-$t"; back; done
back; night no; adb shell input tap 150 2240; sleep 2; shot terms
for t in no yes; do night $t; spinner 1; sleep 3; shot "list-$t"; back; done
echo PASSED
