at listen 14 > $OUT/events7.txt &
LPID=$!
sleep 1
xdotool mousemove 150 165 click 1; sleep 1
xdotool type --delay 60 "picks"; sleep 0.5
xdotool key BackSpace; sleep 1
at text "Filter the demos in this tab" > $OUT/actions7.txt
shot s7-typed
wait $LPID
