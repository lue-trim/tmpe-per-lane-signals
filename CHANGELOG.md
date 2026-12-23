# Changelog

## 1.0.3 — 2026-12-23

- Fix: support expanded 65K node/segment IDs (More Nodes/Segments etc.). The per-node / per-segment
  caches were sized with the vanilla `NetManager.MAX_*_COUNT` (32768/36864); a valid segment ID
  above 36864 (e.g. in Asset Editor or a large city) caused `IndexOutOfRangeException` inside
  `TmpeBridge.ReadStates`, which made the mod disable its rendering hook for the session.
  Caches are now sized for 65536 IDs and all lookups are bounds-checked against both the cache and
  the live `NetManager` buffers.
- Docs/Workshop: new cover (per-lane phase example: left & right green, straight & tram red) and a
  tip recommending separate single-direction arrows per lane when using split phases.

## 1.0.2 — 2026-12-23

- Fix: signal heads near tram / bus-only lanes now follow those lanes instead of skipping them
  for the nearest ordinary car lane. Lane matching covers car lanes, bus-only lanes and tram
  tracks (priority on ties: tram > bus > car) and reads the TM:PE light for the matched lane's
  vehicle type (`GetCustomLight(laneIndex)`), so a separate tram/bus signal from TM:PE is shown
  correctly. Two-way (`Direction.Both`) lanes count as approaching both junction ends.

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
