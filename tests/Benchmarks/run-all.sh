#!/bin/sh
# Every platform in turn, one at a time so they don't skew each other, then the report.
cd "$(dirname "$0")"
OUT=${1:-results/$(date +%F)}
for p in ios-sim android web macos; do
  python3 bench.py --platform $p --out "$OUT" > "$OUT.$p.log" 2>&1 || echo "$p failed (see $OUT.$p.log)"
done
python3 report.py "$OUT"
