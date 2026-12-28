#!/usr/bin/env bash
# Starts a simulated phone and runs test-android.py on it. For GitHub's Linux runner, which has the Android SDK.
#   scripts/test-android.sh <Android API level> <apk> <folder for pictures>
set -uo pipefail
api=$1 apk=$2 out=$3
export PATH="$ANDROID_HOME/cmdline-tools/latest/bin:$ANDROID_HOME/platform-tools:$ANDROID_HOME/emulator:$PATH"
export ANDROID_AVD_HOME="$HOME/.android/avd"
mkdir -p "$ANDROID_AVD_HOME"

# Without hardware acceleration the emulator is far too slow.
echo 'KERNEL=="kvm", GROUP="kvm", MODE="0666", OPTIONS+="static_node=kvm"' | sudo tee /etc/udev/rules.d/99-kvm.rules > /dev/null
sudo udevadm control --reload-rules && sudo udevadm trigger --name-match=kvm

image="system-images;android-$api;google_apis;x86_64"
sdkmanager --install emulator "$image" < /dev/null | grep -v '%' | tail -3
avdmanager create avd --force --name test --package "$image" --device pixel_6 < /dev/null | tail -1
emulator -avd test -no-window -no-audio -no-boot-anim -no-snapshot -gpu swiftshader_indirect -memory 3072 > emulator.log 2>&1 &
if ! timeout 300 bash -c 'adb wait-for-device; until [ "$(adb shell getprop sys.boot_completed 2>/dev/null | tr -d "\r")" = 1 ]; do sleep 3; done'; then
  echo "::error::The emulator didn't start"
  tail -20 emulator.log
  exit 1
fi
sleep 10
python3 "$(dirname "$0")/test-android.py" "$apk" "$out"
result=$?
adb emu kill > /dev/null 2>&1
exit $result
