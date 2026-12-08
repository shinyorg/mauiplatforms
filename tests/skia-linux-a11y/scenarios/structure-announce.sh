at listen 30 > $OUT/events6.txt &
LPID=$!
sleep 1
shot s6-start
at dump 30 > $OUT/dump6.txt
echo "--- include hidden row (offscreen: scrolls in, then acts)" >> $OUT/actions6.txt
at do "Include the hidden row" 0 >> $OUT/actions6.txt
sleep 1.5
at dump 30 | grep -n "Hidden button\|Exclude the row\|Never read" >> $OUT/actions6.txt
echo "--- announce" >> $OUT/actions6.txt
at do "Announce" 0 >> $OUT/actions6.txt
sleep 2
shot s6-end
wait $LPID
