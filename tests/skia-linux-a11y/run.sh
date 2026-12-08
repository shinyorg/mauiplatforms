#!/bin/bash
# Container entry: Xvfb + a D-Bus session (the AT-SPI bus is activated from it), the gallery, then a scenario.
# Usage: run.sh <scenario.sh> [KEY=VALUE ...]
set -u
export OUT=/out
mkdir -p $OUT
export XDG_RUNTIME_DIR=/tmp/xdg; mkdir -p $XDG_RUNTIME_DIR; chmod 700 $XDG_RUNTIME_DIR
Xvfb :99 -screen 0 1280x860x24 +extension GLX -nolisten tcp >"$OUT/xvfb.log" 2>&1 &
XPID=$!
sleep 1.5
export DISPLAY=:99 GDK_BACKEND=x11 LIBGL_ALWAYS_SOFTWARE=1 NO_AT_BRIDGE=0
for kv in "${@:2}"; do export "$kv"; done
dbus-run-session -- bash /a11y/inner.sh "$1"
kill $XPID
