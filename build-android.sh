#!/bin/sh
# Builds the web app, puts it inside the Android project and packs the APK.
# Extra options go to the last step: -p:PhoneOnly=true leaves out the emulator and makes a smaller file.
# For Google Play add -p:AndroidPackageFormat=aab.
# Needs: dotnet workload install android, and the Android SDK (ANDROID_HOME).
set -e
cd "$(dirname "$0")"
web=src/Payslip.Android/Assets/web
rm -rf "$web" out/site
dotnet publish src/Payslip.App -c Release -o out/site
mkdir -p "$web"
cp -r out/site/wwwroot/. "$web"
# Android's packager drops folders that start with "_".
mv "$web/_framework" "$web/framework"
find "$web" \( -name '*.br' -o -name '*.gz' -o -name 'service-worker*' \) -delete
dotnet publish src/Payslip.Android -c Release -o out/apk "$@"
ls -l out/apk
