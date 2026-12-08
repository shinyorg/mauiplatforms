# The Linux host's container (docs/skia/linux.md) plus an AT-SPI client (pyatspi) and Orca.
FROM ubuntu:24.04
ENV DEBIAN_FRONTEND=noninteractive
RUN apt-get update && apt-get install -y --no-install-recommends \
    libgtk-4-1 libgl1-mesa-dri libegl1 libgles2 libgl1 mesa-utils \
    xvfb xauth x11-utils xdotool imagemagick \
    fontconfig fonts-dejavu-core fonts-noto-core fonts-noto-color-emoji \
    libicu74 ca-certificates dbus dbus-x11 at-spi2-core \
    python3 python3-gi python3-pyatspi gir1.2-atspi-2.0 \
    orca \
    && rm -rf /var/lib/apt/lists/*
