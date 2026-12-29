#!/bin/bash
# The desktop's accessibility settings reach the app while it runs: GNOME's text size, animations and high contrast set
# through GSettings (run with GSETTINGS_BACKEND=keyfile so the app and gsettings share them), then the label that
# follows the text size is measured again. Run with IMPELLER_A11Y_DEBUG=1 to log what the host read.
set -u
R=$OUT/settings.txt
size() { python3 /kit/at.py dump 40 | grep -E "may follow|stays at 16" | sed 's/^ *//'; }
echo "before:" > $R; size >> $R
gsettings set org.gnome.desktop.interface text-scaling-factor 1.5
gsettings set org.gnome.desktop.interface enable-animations false
gsettings set org.gnome.desktop.a11y.interface high-contrast true
sleep 2
echo "after text-scaling-factor 1.5, enable-animations false, high-contrast true:" >> $R; size >> $R
shot settings
cat $R
