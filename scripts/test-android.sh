#!/usr/bin/env bash
# Runs test-android.py on simulated phones: the oldest Android that the app supports, and a current one.
# For GitHub's Linux runner, which has the Android SDK.
#   scripts/test-android.sh <apk> <folder for pictures>
set -uo pipefail
apk=$1 out=$2
export PATH="$ANDROID_HOME/cmdline-tools/latest/bin:$ANDROID_HOME/platform-tools:$ANDROID_HOME/emulator:$PATH"

# Without hardware acceleration the emulator is far too slow.
echo 'KERNEL=="kvm", GROUP="kvm", MODE="0666", OPTIONS+="static_node=kvm"' | sudo tee /etc/udev/rules.d/99-kvm.rules > /dev/null
sudo udevadm control --reload-rules && sudo udevadm trigger --name-match=kvm

failed=0
for api in ${ANDROID_TEST_APIS:-36 24}; do
  image="system-images;android-$api;google_apis;x86_64"
  sdkmanager --install emulator "$image" < /dev/null | grep -v '%' | tail -3
  avdmanager create avd --force --name "test$api" --package "$image" --device pixel_6 < /dev/null | tail -1
  emulator -avd "test$api" -no-window -no-audio -no-boot-anim -no-snapshot -gpu swiftshader_indirect -memory 3072 > "emulator$api.log" 2>&1 &
  emulator_id=$!
  if ! timeout 420 bash -c 'adb wait-for-device; until [ "$(adb shell getprop sys.boot_completed 2>/dev/null | tr -d "\r")" = 1 ]; do sleep 3; done'; then
    echo "::error::The emulator for API $api didn't start"; tail -20 "emulator$api.log"; failed=1
  else
    sleep 10
    python3 "$(dirname "$0")/test-android.py" "$apk" "$out" || failed=1
  fi
  adb emu kill > /dev/null 2>&1
  wait "$emulator_id"
done
exit $failed
