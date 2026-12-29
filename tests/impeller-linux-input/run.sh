#!/bin/bash
# Container entry. Usage: run.sh x11|wayland
# x11: Xvfb + xdotool + xclip. wayland: headless sway (wlroots) + wayvnc's virtual pointer and keyboard (vncdo) + wl-clipboard.
# Both: a D-Bus session (the AT-SPI bus starts from it), the gallery on the Accessibility page, then /kit/scenario.sh.
set -u
export MODE=$1 OUT=/out/$1
mkdir -p $OUT
export XDG_RUNTIME_DIR=/tmp/xdg; mkdir -p -m 700 $XDG_RUNTIME_DIR
export LIBGL_ALWAYS_SOFTWARE=1 NO_AT_BRIDGE=0 IMPELLER_PAGE=${IMPELLER_PAGE:-Accessibility}
if [ "$MODE" = x11 ]; then
  Xvfb :99 -screen 0 1280x860x24 -nolisten tcp >"$OUT/server.log" 2>&1 &
  SPID=$!
  sleep 1.5
  export DISPLAY=:99 GDK_BACKEND=x11
else
  cat > /tmp/sway.conf <<'CONF'
output HEADLESS-1 resolution 1280x860 position 0 0
default_border none
seat seat0 fallback true
CONF
  WLR_BACKENDS=headless WLR_RENDERER=pixman WLR_LIBINPUT_NO_DEVICES=1 sway -c /tmp/sway.conf >"$OUT/server.log" 2>&1 &
  SPID=$!
  sleep 2
  export WAYLAND_DISPLAY=$(ls $XDG_RUNTIME_DIR | grep -m1 '^wayland-[0-9]*$') GDK_BACKEND=wayland
  export SWAYSOCK=$(ls $XDG_RUNTIME_DIR/sway-ipc.* | head -1)
  wayvnc 127.0.0.1 5900 >"$OUT/wayvnc.log" 2>&1 &
  sleep 1
fi
dbus-run-session -- bash /kit/inner.sh
kill $SPID 2>/dev/null
