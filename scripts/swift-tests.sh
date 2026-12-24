#!/bin/zsh
# Runs the Swift tests and prints only errors, failures and the result.
cd "${0:h}/.."; log=.build/last-test.log; mkdir -p .build
swift test "$@" >$log 2>&1; code=$?
sed $'s/\x1b\\[[0-9;]*m//g' $log | grep -E '^/.*(error|warning):|recorded an issue|^. +(↳|Test run)|Test run with|crash|Fatal' | cut -c1-400 | sort -u | head -50
exit $code
