#!/bin/bash
# Inside the D-Bus session: start the app, run the scenario, stop the app.
set -u
cd /app
./SampleSkia.Linux >"$OUT/app.log" 2>&1 &
export APID=$!
shot() { import -window root "$OUT/$1.png"; echo "shot $1" >>"$OUT/app.log"; }
at() { python3 /a11y/at.py "$@" 2>&1; }
export -f shot at
sleep ${STARTUP:-8}
source "$1"
kill $APID 2>/dev/null
wait $APID
echo "exit $?" >>"$OUT/app.log"
