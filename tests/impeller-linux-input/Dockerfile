# The Impeller Linux host's input check (docs/impeller/plans/linux-wayland.md): X11 (Xvfb + xdotool) and Wayland (headless
# sway; wayvnc gives sway's seat a persistent virtual pointer and keyboard, driven through vncdotool, because
# headless sway has no input devices and wtype's short-lived keyboard is gone before GTK binds it), clipboards on both, and the AT-SPI tree through pyatspi.
FROM ubuntu:24.04
ENV DEBIAN_FRONTEND=noninteractive
RUN apt-get update && apt-get install -y --no-install-recommends \
    libgtk-4-1 libgl1-mesa-dri libegl1 libgles2 libgl1 libegl-mesa0 \
    xvfb xauth x11-utils xdotool xclip imagemagick \
    sway wtype grim wl-clipboard xwayland wayvnc python3-pip \
    fontconfig fonts-dejavu-core fonts-noto-core fonts-noto-cjk fonts-noto-color-emoji \
    libicu74 ca-certificates dbus dbus-x11 at-spi2-core libglib2.0-bin gsettings-desktop-schemas \
    python3 python3-gi python3-pyatspi gir1.2-atspi-2.0 \
    && rm -rf /var/lib/apt/lists/* \
    && pip3 install --break-system-packages vncdotool
