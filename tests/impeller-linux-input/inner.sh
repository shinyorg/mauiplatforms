#!/bin/bash
# Inside the D-Bus session: start the app, run the scenario, stop the app.
set -u
cd /app
./${APP:-SampleImpeller.Linux} >"$OUT/app.log" 2>&1 &
export APID=$!
if [ "$MODE" = x11 ]; then
  shot() { import -window root "$OUT/$1.png"; }
  click() { xdotool mousemove "$1" "$2" click 1; }
  wheel() { xdotool mousemove "$1" "$2"; for i in $(seq 1 "$3"); do xdotool click 5; done; }
  typetext() { xdotool type --delay 40 "$1"; }
  key() { xdotool key "$1"; }
  copied() { xclip -o -selection clipboard 2>&1; }
  putclip() { printf '%s' "$1" | xclip -i -selection clipboard; }
else
  shot() { grim "$OUT/$1.png"; }
  # Each vncdo call is one VNC connection; wayvnc adds its virtual pointer and keyboard to the seat for it, so every
  # call starts with a short pause for GTK to bind them (and the window loses keyboard focus between calls).
  vnc() { vncdo -s 127.0.0.1::5900 "$@"; }
  click() { vnc move "$1" "$2" pause 0.2 click 1; }
  wheel() { vnc move "$1" "$2" pause 0.3 $(for i in $(seq 1 "$3"); do printf "click 5 pause 0.1 "; done); }
  typetext() { vnc pause 0.3 type "$1"; }
  # vncdotool's key names: ctrl-a, bsp ...
  key() { case "$1" in BackSpace) vnc pause 0.3 key bsp ;; *) vnc pause 0.3 key "${1/+/-}" ;; esac; }
  copied() { wl-paste -n 2>&1; }
  putclip() { printf '%s' "$1" | wl-copy; }
fi
at() { python3 /kit/at.py "$@" 2>&1; }
export -f shot vnc click wheel typetext key copied putclip at
sleep ${STARTUP:-10}
bash /kit/${SCENARIO:-scenario.sh}
kill $APID 2>/dev/null
wait $APID
echo "exit $?" >>"$OUT/app.log"
