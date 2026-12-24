#!/bin/sh
# Runs the patcher as administrator, and stops it when the app asks or is gone.
# Usage: patcher-wrapper.sh <patcher> <app pid> <stop file> <log>
"$1" --disable-dynamic-resources >>"$4" 2>&1 </dev/null &
child=$!
trap 'kill "$child" 2>/dev/null' TERM INT HUP
while kill -0 "$child" 2>/dev/null; do
  if [ -e "$3" ] || ! kill -0 "$2" 2>/dev/null; then
    kill "$child" 2>/dev/null
    wait "$child" 2>/dev/null
    exit 0
  fi
  sleep 1
done
