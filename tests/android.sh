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
  diagnose; shot "missing-$RANDOM"; echo "Not on screen: $1" >&2; screen >&2; adb logcat -d -t 200 >&2; return 1
}
diagnose() {
  pid=$(adb shell pidof $app); echo "pid $pid" >&2
  adb logcat -d | grep -E " $pid |chromium|cr_|freez" | grep -v uiautomator | tail -60 >&2
  adb forward tcp:9333 localabstract:webview_devtools_remote_$pid >&2
  timeout 40 node -e '
    (async()=>{const l=await (await fetch("http://localhost:9333/json")).json();console.log(l.map(x=>x.url+" "+x.description));
    const w=new WebSocket(l[0].webSocketDebuggerUrl);let n=0;const wait={};w.onmessage=m=>{const d=JSON.parse(m.data);wait[d.id]?.(d)};await new Promise(r=>w.onopen=r);
    for(const e of ["document.hidden","document.visibilityState","typeof app.backOnScreen","localStorage.getItem(\"payslip-state\")","Android.taps()","app.backOnScreen().then(()=>\"done\",e=>\"\"+e)","document.querySelector(\".hero\").innerText"]){const r=await Promise.race([new Promise(r=>{wait[++n]=r;w.send(JSON.stringify({id:n,method:"Runtime.evaluate",params:{expression:e,awaitPromise:true,returnByValue:true}}))}),new Promise(r=>setTimeout(()=>r("TIMEOUT"),4000))]);console.log(e,"=>",JSON.stringify(r.result??r).slice(0,400))}
    process.exit()})()' >&2 || true
  adb root >&2; sleep 2; adb shell kill -3 $pid; sleep 2; adb shell 'cat $(ls -t /data/anr/* | head -1)' | grep -A14 -E '"main"|JavaBridge' | head -60 >&2
}
tap() { adb shell input tap $(find_text "$1"); }
# The same broadcast that the widget's buttons send.
widget() { adb shell am broadcast -n $app/$app.Widget -a "$app.TAP_$1" > /dev/null; sleep 1; }
open() { adb shell am start -W -n $app/$app.MainActivity > /dev/null; }

adb install -r out/apk/$app-Signed.apk
adb logcat -c
# The emulator's own launcher is slow and its warnings cover the app.
adb shell settings put global hide_error_dialogs 1
open
find_text 'أجر الساعة'; shot 1-first-start
tap 'حط كبسة'; sleep 3; shot 2-pin-widget
tap 'Add' ; sleep 3; adb shell input keyevent HOME; sleep 3; shot 3-home

widget shift; sleep 4; shot 4-widget-working
adb shell am force-stop $app
open
find_text 'خلص نهاري'; shot 5-app-working
for round in 1 2 3 4 5 6; do
  adb shell input keyevent HOME; widget shift; open; find_text 'بلش اليوم' > /dev/null
  adb shell input keyevent HOME; widget shift; open; find_text 'خلص نهاري' > /dev/null
  echo "Round $round works"
done
adb shell input keyevent HOME; widget shift; sleep 1; shot 6-widget-done
open; find_text '(?:أقل من دقيقة|تسجلت)'
adb shell input keyevent HOME; widget rest; sleep 1; shot 7-widget-rest
open; find_text 'نهاية العطلة'; shot 8-app-rest
# What was just saved must survive the app being killed at once.
adb shell am force-stop $app; open; find_text 'نهاية العطلة'
tap 'شروطي'; sleep 1; adb shell input swipe 500 1800 500 400; sleep 1
tap 'احفظ نسخة'; sleep 3; shot 9-save-backup
tap '(?i:save)'; sleep 3; shot 10-saved
size=$(adb shell 'cat /sdcard/Download/payslip-*.json | wc -c'); echo "Backup file: $size bytes"; [ "$size" -gt 100 ]
echo "Internet permission: $(adb shell dumpsys package $app | grep -c 'android.permission.INTERNET' || true)"
adb logcat -d | grep -E 'chromium|FATAL|AndroidRuntime|mono' | tail -20
echo PASSED
