#!/bin/bash
# The Apple jobs, run on the MacBook by SharedKit's mac/run.sh (see mac/remote.sh for the environment).
#   mac_ci.sh <macos|mac|ios|test>
# test runs macos, mac and ios in turn.
set -euo pipefail

cd "$(dirname "$0")/.."
root=$PWD
mkdir -p .scratch
job=${1:?usage: mac_ci.sh <job>}
. "$SHAREDKIT/mac/xcode.sh" 27.2

macos() {
  swift build
  # Over SSH the login keychain is locked, so MacCertificatesTests only pass in a Terminal on the Mac's own screen
  # (all 15 did on 2026-12-03).
  echo "SKIPPED MacCertificatesTests (locked keychain over SSH)"
  swift test --parallel --skip MacCertificatesTests
}

# Runs a command in a Terminal window of the logged-in session and waits for it; prints the tail of its output.
in_gui_session() {
  local dir=$HOME/ci/gui/LazyPDF
  mkdir -p "${dir%/*}"
  rm -f "$dir.done" "$dir.log"
  {
    echo '#!/bin/bash'
    echo "export DEVELOPER_DIR=$(printf %q "$DEVELOPER_DIR")"
    echo "cd $(printf %q "$root")"
    echo "$(printf '%q ' "$@") > $(printf %q "$dir.log") 2>&1"
    echo "echo \$? > $(printf %q "$dir.done")"
    echo "exit"
  } > "$dir.command"
  chmod +x "$dir.command"
  open -a Terminal "$dir.command"
  local waited=0 rc=1
  until [ -f "$dir.done" ]; do
    sleep 5
    waited=$((waited + 5))
    if [ $waited -ge 1800 ]; then echo "No result from the GUI session after 30 minutes" >&2; break; fi
  done
  if [ -f "$dir.done" ]; then rc=$(cat "$dir.done"); fi
  cp "$dir.log" "$root/.scratch/gui-session.log" && tail -n 40 "$dir.log"
  rm -f "$dir.command" "$dir.done" "$dir.log"
  rmdir "${dir%/*}" 2>/dev/null || true
  return "$rc"
}

mac() {
  xcodegen generate --spec mac/project.yml
  local out=$root/.scratch/mac-build
  xcodebuild build \
    -project mac/LazyPDFMacApp.xcodeproj \
    -scheme LazyPDFMacApp \
    -configuration Release \
    -destination generic/platform=macOS \
    -derivedDataPath "$out" \
    CODE_SIGN_IDENTITY=- \
    CODE_SIGNING_REQUIRED=NO \
    CODE_SIGN_INJECT_BASE_ENTITLEMENTS=NO
  local app="$out/Build/Products/Release/Lazy PDF.app"
  plutil -lint "$app/Contents/Info.plist"
  /usr/libexec/PlistBuddy -c "Print :CFBundleIdentifier" "$app/Contents/Info.plist" | grep -qx com.lazypdf.lazypdf
  test -f "$app/Contents/Resources/tr.lproj/Kit.strings"
  codesign -d --entitlements :- "$app"

  local ui=$root/.scratch/mac-ui
  xcodebuild build-for-testing \
    -project mac/LazyPDFMacApp.xcodeproj \
    -scheme LazyPDFMacApp \
    -configuration Release \
    -destination platform=macOS \
    -derivedDataPath "$ui" \
    OTHER_SWIFT_FLAGS=-DLAZYPDF_UITESTS \
    CODE_SIGN_IDENTITY=- \
    CODE_SIGNING_REQUIRED=NO \
    CODE_SIGN_INJECT_BASE_ENTITLEMENTS=NO
  # XCUITest needs this account's own GUI session: over SSH it fails with "User interaction required" or times out
  # enabling automation mode. Whoever holds the console, this account's session has its own screen, and the tests
  # run in a Terminal window there. Without developer mode (sudo DevToolsSecurity -enable, once, by an admin) it
  # times out even there.
  if ! pgrep -u "$(id -un)" -x loginwindow >/dev/null; then
    echo "SKIPPED the Mac UI tests: $(id -un) has no GUI session on the Mac"
  elif ! DevToolsSecurity -status | grep -q "currently enabled"; then
    echo "SKIPPED the Mac UI tests: developer mode is off on the Mac (sudo DevToolsSecurity -enable, once)"
  else
    in_gui_session xcodebuild test-without-building \
      -project mac/LazyPDFMacApp.xcodeproj \
      -scheme LazyPDFMacApp \
      -configuration Release \
      -destination platform=macOS \
      -derivedDataPath "$ui" \
      -only-testing:LazyPDFMacUITests \
      CODE_SIGN_IDENTITY=- \
      CODE_SIGNING_REQUIRED=NO \
      CODE_SIGN_INJECT_BASE_ENTITLEMENTS=NO
  fi
}

ios() {
  local udid
  udid=$(bash "$SHAREDKIT/mac/sim.sh" "Lazy PDF CI" "iPhone 17" 26.5)
  trap "xcrun simctl shutdown $udid || true" EXIT
  xcrun simctl bootstatus "$udid" -b
  xcodegen generate --spec ios/project.yml
  local build=$root/.scratch/ios-build
  xcodebuild build-for-testing \
    -project ios/LazyPDFiOS.xcodeproj \
    -scheme LazyPDFiOS \
    -configuration Release \
    -destination "platform=iOS Simulator,id=$udid" \
    -derivedDataPath "$build" \
    CODE_SIGN_IDENTITY=- \
    CODE_SIGNING_REQUIRED=NO \
    ENABLE_TESTABILITY=YES
  test -f "$build/Build/Products/Release-iphonesimulator/LazyPDF.app/tr.lproj/Kit.strings"
  for suite in LazyPDFiOSUITests LazyPDFiOSTests; do
    xcodebuild test-without-building \
      -project ios/LazyPDFiOS.xcodeproj \
      -scheme LazyPDFiOS \
      -configuration Release \
      -destination "platform=iOS Simulator,id=$udid" \
      -derivedDataPath "$build" \
      -only-testing:$suite \
      CODE_SIGN_IDENTITY=- \
      CODE_SIGNING_REQUIRED=NO
  done
}

case $job in
  macos|mac|ios) "$job" ;;
  test) macos; mac; ios ;;
  *) echo "unknown job: $job" >&2; exit 2 ;;
esac
