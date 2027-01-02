# Linux input check (Impeller and Skia GTK 4 hosts)

Runs a Linux gallery head in a container on **X11** (Xvfb, xdotool, xclip) and **Wayland** (headless sway; wayvnc gives
the seat a virtual pointer and keyboard, driven with vncdotool, because headless sway has no input devices and wtype's
short-lived keyboard is gone before GTK binds it; wl-clipboard), with the AT-SPI tree read through pyatspi (`at.py`).

- `scenario.sh` (default): on the Accessibility page, press the Full name field, type, Ctrl+A / Ctrl+C (read back from
  the system clipboard), put text on the system clipboard and Ctrl+V it, Backspace, press Toggle heading (its role
  changes in the AT-SPI tree), wheel-scroll. Results in `out/<mode>/result.txt`, screenshots next to it.
- `scenario-settings.sh`: sets GNOME's text-scaling-factor, enable-animations and high-contrast through GSettings while
  the app runs (`GSETTINGS_BACKEND=keyfile`) and measures the label that follows the text size again; with
  `IMPELLER_A11Y_DEBUG=1` (`SKIA_A11Y_DEBUG=1`) the host logs what it read.

```bash
docker build -t impeller-linux-input tests/impeller-linux-input
dotnet publish samples/SampleImpeller/SampleImpeller -f net11.0 -c Debug -r linux-arm64 --self-contained -o publish
docker run --rm -v $PWD/publish:/app -v $PWD/tests/impeller-linux-input:/kit -v $PWD/out:/out impeller-linux-input bash /kit/run.sh x11
docker run --rm -v $PWD/publish:/app -v $PWD/tests/impeller-linux-input:/kit -v $PWD/out:/out impeller-linux-input bash /kit/run.sh wayland
# settings:  -e GSETTINGS_BACKEND=keyfile -e IMPELLER_A11Y_DEBUG=1 -e SCENARIO=scenario-settings.sh
# the Skia head: publish samples/SampleSkia/SampleSkia -f net11.0 and add -e APP=SampleSkia -e SKIA_PAGE=Accessibility -e STARTUP=14
```

Results on 2026-12-29 (arm64, Ubuntu 24.04, GTK 4.14, Mesa llvmpipe): everything above passes on both X11 and Wayland
for Impeller; the settings scenario passes for Impeller and Skia on both (on X11 GTK itself only sees GNOME's
enable-animations through an XSETTINGS daemon, so the host reads it from GSettings too). Not covered here: IME
(text-input-v3 with IBus/Fcitx), touch and touchpad gestures, primary selection, Orca's speech, a real GPU.
