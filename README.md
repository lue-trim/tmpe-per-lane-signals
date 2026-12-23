# TM:PE Per-Lane Signals

**Let road assets' built-in traffic lights follow [TM:PE](https://steamcommunity.com/sharedfiles/filedetails/?id=1637663252)'s per-direction phases — lane by lane. No Procedural Objects, no IMT binding, no node IDs to type in.**

![cover](images/cover_1280x720.png)

中文说明见 [README.zh-CN.md](README.zh-CN.md)。

## The problem

In vanilla *Cities: Skylines* a road segment only stores **one** visual traffic-light state
(two bits per segment end in `NetSegment.m_trafficLightState0/1`). When TM:PE's timed or manual
traffic lights use split arrow configurations, `CustomSegmentLight.GetVisualLightState()`
collapses left / main / right into that single state:

- any direction green → the whole prop shows green
- all directions red → red
- otherwise → yellow

That is why round ("full-ball") phases look perfectly synced, while separate left/straight/right
phases still light every signal head on the road green. The traffic logic itself is fine — only
the visuals are collapsed.

Existing workarounds (converting traffic lights to Procedural Objects and binding each light to
junction phases, e.g. *Real Signals*) work but need manual hiding of the road's own props, manual
placement, node IDs and per-phase colour tables.

## What this mod does

`TM:PE Per-Lane Signals` patches how the game renders the **lane prop signal heads that are
already part of a road asset** (`NetLaneProps.Prop` with `m_colorMode = StartState/EndState`).
For each lane it replaces the single node colour with a colour computed from that lane's own
TM:PE direction state — Left, Straight or Right — using the same colour algorithm as the
vanilla game (including yellow transitions and the pedestrian channel).

The result: on a road whose lanes each carry their own signal head (e.g. RoadBuilder roads),
every head shows the state of its own direction:

- left-turn lane head: green while TM:PE's left phase is green, red while it is red
- straight / right lanes: their own states, independently
- pedestrian-lane signal props follow the pedestrian state

Everything is automatic. You keep using TM:PE's timed traffic light tool as usual; there is no
extra panel, no binding, no per-junction setup. The mod only changes the temporary colour passed
to the renderer — no game data is modified and TM:PE's traffic logic is untouched.

## Behaviour details

- **Direction detection**: a lane's direction comes from its final lane arrows
  (`Left` / `Forward` / `Right`, including TM:PE custom lane arrows).
  Combined arrows use main → left → right priority for the first non-red state.
- **Non-drivable lanes (curb / sidewalk lanes)**: many assets (RoadBuilder included) also put
  signal heads on curb lanes. These follow the nearest signal-bearing lane that approaches the
  same junction — ordinary car lanes, bus-only lanes and tram tracks all count, and on a tie
  tram > bus > car. A signal head next to a tram track therefore shows the tram lane's own
  TM:PE light state. Swapping left/right arrow lanes still works because the nearest lane is
  resolved per junction end.
- **Mixed-direction lanes**: a lane whose arrow serves two directions (e.g. straight+left) can
  only resolve to one state, so its signal head falls back to TM:PE's combined rule. For split
  (per-direction) phases, give each lane its own single arrow.
- **Single shared head / plain roads**: if an approach has no directional lanes to map to, the
  mod falls back to TM:PE's own collapsed rule (identical to vanilla/TM:PE behaviour), so roads
  without per-lane heads stay visually unchanged.
- **Modes**: timed and manual TM:PE traffic lights both work. When no TM:PE simulation is
  running (or `timedLightsEnabled` is off), nothing is changed and vanilla lights keep their
  normal colours.
- **Works with any road asset** whose traffic lights are ordinary lane props (not only
  RoadBuilder): the fallback above handles assets with a single shared head gracefully.

### Limitation

A single prop has only one `_Color` (its r/g/b channels already mean red-or-amber / green /
pedestrian), so **one physical head cannot display three different arrow colours at once**.
Per-direction colour needs the road asset to provide separate heads per lane (RoadBuilder and
most modern road assets do). If the asset only ships one shared head for an approach, that head
follows the collapsed rule.

## Requirements

- *Cities: Skylines* 1 (Steam, latest patch)
- [TM:PE 11.9.4.1 STABLE](https://steamcommunity.com/sharedfiles/filedetails/?id=1637663252)
  (other 11.x versions very likely work; TM:PE is read via reflection, see below)
- [CitiesHarmony](https://steamcommunity.com/sharedfiles/filedetails/?id=2040656402) 2.0.x
  (Harmony DLL referenced for patching)

No dependency on any road asset, prop pack or intersection mod. Traffic light props (e.g. the
Clus *Traffic Lights* pack often used with RoadBuilder) are **not** included.

## Installation

1. Subscribe on Steam Workshop (or download the release DLL).
2. Enable **TMPE Per-Lane Signals** in Content Manager → Mods (local mods must be enabled
   manually; with Skyve, enable it in your playset). The in-game name deliberately says
   `TMPE` without a colon: TM:PE's compatibility checker flags any mod whose name contains
   the literal `TM:PE` as a duplicate TM:PE install.
3. Load your city. No further setup.

If you manage workshop content with Skyve playsets, make sure the prop packs used by your roads
are included in the active playset, otherwise the road's signal props will be missing for the
game itself (log: `Unknown prefab: <id>.<name>`).

## How it works (technical)

- Harmony prefix on `NetLane.RenderInstance(ushort segmentID, uint laneID, NetInfo.Lane laneInfo,
  ref Color startColor, ref Color endColor, bool invert)`.
- For each lane with a non-`Default`-colour prop, it resolves which segment end that lane
  approaches, finds the responsible lane (the lane itself, or the nearest signal-bearing lane on
  the same approach — car, bus-only or tram, with tram > bus > car as the tie-break), reads the
  TM:PE light for that lane's vehicle type (`CustomSegmentLight.LightLeft / LightMain /
  LightRight` and `CustomSegmentLights.PedestrianLightState`, via `GetCustomLight(laneIndex)`),
  then rebuilds the colour like `RoadBaseAI.GetTrafficLightNodeState` does. Two-way lanes
  (e.g. a shared centre tram track) count as approaching both ends.
- TM:PE is accessed purely through cached reflection (no compile-time reference to
  `TrafficManager.dll`). If TM:PE classes are not found or a member is missing, the mod stays
  passive and vanilla visuals are left untouched; it logs one line to
  `Cities_Data/TMPEPerLaneSignals.log`.
- Caching: TM:PE state is sampled once per segment end every 2 frames and simulation checks
  once per node every 20 frames; hot-path work is limited to lanes that actually carry
  colour-mode props.

## Build

Requires a .NET SDK (Roslyn `csc.dll`) and the game's `Cities_Data/Managed` assemblies plus
`CitiesHarmony.Harmony.dll` (net35, from CitiesHarmony 2.0.4).

```bash
MANAGED="/path/to/Cities_Skylines/Cities_Data/Managed" \
CHARMONY="/path/to/CitiesHarmony.Harmony.2.0.4/lib/net35/CitiesHarmony.Harmony.dll" \
./build.sh
```

The output is `dist/TMPEPerLaneSignals.dll`.

## Tested with

- TM:PE 11.9.4.1 STABLE, RoadBuilder (BlankRoadBuilder) roads with the Clus *Traffic Lights*
  prop pack, in the asset editor.
- Verified cases: T-junctions with three directional phases; cross intersections mixing a round
  phase with an arrow phase (both orders); swapped arrow lane positions (right-turn lane on the
  left); a sidewalk signal replaced by a generic pedestrian signal prop (follows the nearest
  same-direction lane); plain non-RoadBuilder roads fall back to the default merged rule.

## Credits

- TM:PE (Traffic Manager: President Edition) by the Cities: Skylines Modding community — traffic
  light phase source; this mod only reads its states.
- This mod does not include any game, TM:PE or prop-pack assets.

## License

[MIT](LICENSE) © 2026 lue-trim (卤鹅菌)
