#!/bin/zsh
# Runs every test suite at the same time.
cd "${0:h}/.."; py=~/Archipelago/venv/bin/python; ok=0
$py helper/run_tests.py >.build/helper.log 2>&1 & a=$!
$py -W ignore tests/integration.py >.build/integration.log 2>&1 & b=$!
scripts/swift-tests.sh >.build/swift.log 2>&1 & c=$!
{ $py Tests/steam_entry_test.py && $py Tests/saves_test.py; } >.build/saves.log 2>&1 & d=$!
wait $d || ok=1; wait $a || ok=1; wait $b || ok=1; wait $c || ok=1
tail -1 .build/saves.log; tail -3 .build/helper.log; tail -3 .build/integration.log; tail -3 .build/swift.log
(( ok )) && echo "SOME TESTS FAILED" || echo "ALL SUITES PASSED"; exit $ok
