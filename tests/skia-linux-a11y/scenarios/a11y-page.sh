at listen 40 > $OUT/events.txt &
LPID=$!
sleep 1
shot s2-a11y
at dump 30 > $OUT/dump-a11y.txt
echo "--- toggle heading" >> $OUT/actions.txt
at do "Toggle heading" 0 >> $OUT/actions.txt
sleep 1.5
shot s2-toggled
at dump 30 > $OUT/dump-a11y-toggled.txt
echo "--- wifi" >> $OUT/actions.txt
at do "Wi-Fi" 0 >> $OUT/actions.txt
sleep 1.5
at dump 30 | grep -i "wi-fi" >> $OUT/actions.txt
echo "--- full name text" >> $OUT/actions.txt
at settext "Full name" "Jane Doe" >> $OUT/actions.txt
sleep 1
at text "Full name" >> $OUT/actions.txt
at inserttext "Full name" 4 " Q." >> $OUT/actions.txt
sleep 1
at setselection "Full name" 0 4 >> $OUT/actions.txt
sleep 1
at text "Full name" >> $OUT/actions.txt
shot s2-text
echo "--- tab focus" >> $OUT/actions.txt
xdotool mousemove 640 400 click 1; sleep 0.5
xdotool key Tab; sleep 1; xdotool key Tab; sleep 1; xdotool key Tab; sleep 1
shot s2-tabbed
wait $LPID
