#!/bin/sh
# Runs the patcher as administrator, and stops it when the app asks or is gone.
# Usage: patcher-wrapper.sh <patcher> <app pid> <stop file> <log>
"$1" --disable-dynamic-resources >>"$4" 2>&1 </dev/null &
child=$!
stop() {
  kill "$child" 2>/dev/null
  # macOS starts administrator programs with that signal ignored, so make sure.
  for i in 1 2 3 4 5; do
    kill -0 "$child" 2>/dev/null || break
    sleep 0.2
  done
  kill -9 "$child" 2>/dev/null
  wait "$child" 2>/dev/null
  exit 0
}
trap stop TERM INT HUP
while kill -0 "$child" 2>/dev/null; do
  if [ -e "$3" ] || ! kill -0 "$2" 2>/dev/null; then stop; fi
  sleep 1
done
