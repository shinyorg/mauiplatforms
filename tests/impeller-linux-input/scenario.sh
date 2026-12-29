#!/bin/bash
# Pointer, keyboard, clipboard and the AT-SPI tree on the Accessibility page. Results in $OUT/result.txt.
set -u
R=$OUT/result.txt
: > $R
shot 1-start
at dump 40 > $OUT/dump.txt
echo "nodes: $(wc -l < $OUT/dump.txt)" >> $R
# Pointer: press the Full name field (brought on screen through its scroll-into-view action), then type into it.
at doname 'Full name' scroll-into-view >> $R; sleep 1.5
read X Y <<< "$(at center 'Full name')"
echo "Full name at $X,$Y" >> $R
click $X $Y; sleep 1
echo "focused after click: $(at states 'Full name' | grep -o focused)" >> $R
typetext "Jane Doe"; sleep 1
echo "typed: $(at text 'Full name' | head -1)" >> $R
shot 2-typed
# Keyboard editing and the clipboard: select all, copy, read it from the system clipboard.
key ctrl+a; sleep 0.5; key ctrl+c; sleep 1
echo "copied: [$(copied)]" >> $R
# Put text on the system clipboard, then paste it over the selection.
putclip "Pasted Name"; sleep 1
key ctrl+a; sleep 0.3; key ctrl+v; sleep 1
echo "pasted: $(at text 'Full name' | head -1)" >> $R
key BackSpace; sleep 0.5
echo "backspace: $(at text 'Full name' | head -1)" >> $R
shot 3-pasted
# Pointer: press a button and see its effect in the tree.
at doname 'Toggle heading' scroll-into-view >> $R; sleep 1.5
read BX BY <<< "$(at center 'Toggle heading' 'push button')"
echo "Toggle heading at $BX,$BY" >> $R
before=$(at dump 40 | grep "A level 2 heading" | grep -o '^ *\[[a-z ]*\]' | tr -d ' ')
click $BX $BY; sleep 1.5
after=$(at dump 40 | grep "A level 2 heading" | grep -o '^ *\[[a-z ]*\]' | tr -d ' ')
echo "'A level 2 heading' role before/after press: $before/$after" >> $R
shot 4-pressed
# Wheel: the page scrolls (the Full name field moves up).
wheel 640 500 6; sleep 1.5
read X2 Y2 <<< "$(at center 'Full name')"
echo "after wheel Full name at $X2,$Y2 (was $X,$Y)" >> $R
shot 5-scrolled
cat $R
