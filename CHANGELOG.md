# Changelog

## 1.0.1 — 2026-12-23

- Fix: rename the in-game mod name from `TM:PE Per-Lane Signals` to `TMPE Per-Lane Signals`.
  TM:PE's compatibility checker treats any mod whose `Name` contains the literal `TM:PE` as a
  duplicate TM:PE install and shows an "incompatible mod detected" dialog at the main menu.
- No behaviour change; rendering logic is identical to 1.0.0.

## 1.0.0 — 2026-12-23

- First public release.
- Makes lane-mounted traffic-light props (`NetLaneProps.Prop`, `m_colorMode != Default`)
  display TM:PE's per-direction states (left / straight / right) automatically.
- Uses the road asset's own signal heads; no Procedural Objects or IMT placement/binding required.
- Per-lane direction comes from the lane's final arrow flags; curb/pedestrian-lane props fall
  back to the nearest same-approach drivable lane, and roads with no directional lanes fall
  back to TM:PE's collapsed visual state.
- Works in timed and manual TM:PE traffic-light mode; passive when no TM:PE simulation runs
  (vanilla lights keep their own colours).
- TM:PE is accessed through a reflection bridge; no compile-time dependency on TrafficManager.dll.
