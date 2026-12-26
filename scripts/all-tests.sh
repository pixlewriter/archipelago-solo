#!/bin/zsh
# Runs every test suite at the same time.
cd "${0:h}/.."; py=~/Archipelago/venv/bin/python; ok=0
$py helper/run_tests.py >.build/helper.log 2>&1 & a=$!
integration() {  # each part has its own copy of Peacock
  local bad=0 jobs=() t p
  for t in "Switching SaveAndContinue" SleepingRoom SoloHints NoMixing; do $py -W ignore Tests/integration.py ${=t} >".build/integration ${t%% *}.log" 2>&1 & jobs+=$!; done
  for p in $jobs; do wait $p || bad=1; done
  tail -qn1 .build/integration\ *.log; return $bad
}
integration >.build/integration.log 2>&1 & b=$!
scripts/swift-tests.sh >.build/swift.log 2>&1 & c=$!
{ $py Tests/steam_entry_test.py && $py Tests/saves_test.py; } >.build/saves.log 2>&1 & d=$!
wait $d || ok=1; wait $a || ok=1; wait $b || ok=1; wait $c || ok=1
tail -1 .build/saves.log; tail -3 .build/helper.log; tail -3 .build/integration.log; tail -3 .build/swift.log
(( ok )) && echo "SOME TESTS FAILED" || echo "ALL SUITES PASSED"; exit $ok
