export HOME=/tmp/home; mkdir -p $HOME
orca --disable=speech --disable=braille --debug-file=$OUT/orca-debug.txt >$OUT/orca.log 2>&1 &
OPID=$!
sleep 8
xdotool mousemove 640 300; sleep 0.3
xdotool key Tab; sleep 1.5
xdotool key Tab; sleep 1.5
xdotool key Tab; sleep 1.5
xdotool key space; sleep 2
shot s5-orca
kill $OPID
