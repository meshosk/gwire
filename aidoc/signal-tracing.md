# Path and signal tracing

The scheme editor has two mutually exclusive analysis overlays
(`SchemeEditorState.ShowSourceGroundPair` and `ShowSignalMode` turn each other off).
Both use the same connectivity: external point connections plus each part's internal
connections for its **current** active states and potentiometer positions
(see [domain-model.md](domain-model.md#the-circuit-graph-at-a-glance)). Changing a switch
state or pot position therefore changes the result immediately.

The results are illustrative, meant to show routing and rough tonal effect. They are not
an electrical simulation, and documentation or UI text should not present them as one.

## Measurement pair (source-ground path)

- `SourceGroundPair` (`Models/Pairs/SourceGroundPair.cs`) holds two editor-only terminals,
  `PowerSource` and `Ground`, each a small `CircuitPart` with one point and inline SVG.
  They live in `SchemeEditorState.SourceGroundPairs`, not in the `Circuit`, and are not
  saved. A pair is reset whenever a new scheme is set.
- A terminal can be attached to any connection point (`AttachTo`, `CanAttachTo` prevents
  cycles); when attached it follows that point (`GetPosition`).
- `CircuitTerminalRenderer` draws and drags the terminals; `CircuitPathRenderer` does a
  BFS from the power source attachment and draws every reachable connection once.

## Signal mode (coils)

Pipeline, all in `Gwire/Services`, called once per render by `CircuitSignalRenderer`:

1. `CircuitSignalTracer.TraceWithPoints(circuit)` loops over every `CoilPair` in the circuit.
2. `SignalNetwork(circuit, coil)` collects all `ElectricalConnection`s that have an
   impedance and de-duplicates ideal wires. Zero-impedance connections between the two
   terminals of *any* coil are dropped: older parts draw a coil as a wire between its
   terminals, which would otherwise short it. The adjacency list excludes the coil itself
   (so the coil cannot close its own path).
3. `SignalPathFinder.FindConnections(coil, network)` finds every connection on a simple
   path between the coil's Signal point and its Ground point (the coil's loop). No path
   means the coil is not heard and is skipped. `SignalPathOrientation.Rank` orders the
   loop from Signal to Ground (st-numbering).
4. `SignalPropagation.Calculate` spreads the signal along the ranked loop (rules below)
   using each part's `GetImpedance(frequency)` for 120 Hz, 1 kHz, and 5 kHz. No system of
   equations is solved. Points connected on one spot (a point and its `ConnectionPoints`)
   are one node of the calculation: ranking, forks and joins work on spots, connections
   within one spot carry nothing, and every point of a spot gets the spot's value. Otherwise
   the 0 Ω links between the points of a spot would form loops that split branches wrongly
   and could turn a cable backwards. It returns a `PointSignal` (role and spectrum) for every loop point
   and a `SignalFlow` (start and end value in spreading direction, and its `SignalRole`)
   for every loop connection.
5. `CircuitSignalTracer` turns this into `SignalTraceResult`: per-connection signals per
   coil at both ends (`SignalConnection.Signals` at `From`, `EndSignals` at `To`, and
   `Roles`, used for the colored ribbons) and per-point `PointSignal`s per coil (used by
   the point inspection popup, `PointSignalModal`).

### How a coil's signal spreads (required behavior)

The ribbons visualize where a coil's signal goes and how each part shapes its tone. The
signal spreads point by point, in the order it travels around the coil's loop, so it stays
visible which part changes what. Each step divides against the impedance of the circuit
after it, so the level of a point is the voltage the circuit leaves there (relative to the
coil's open voltage). For loops made of series parts and branches to Ground (volume, tone,
capacitors) this matches a full nodal calculation; only joins are approximate.

1. **Z_after** of a point is the impedance from it to Ground along the loop, computed
   backwards from Ground (0): parts in series add up, parallel branches combine as
   parallel impedances, and a branch with no impedance makes it 0.
2. **A coil's signal starts at its Signal point (`Point1`)** at
   Z_after / (Z_coil + Z_after) and ends at its own Ground point (`Point2`). This shows how
   much the whole circuit loads the coil (e.g. a tone branch takes treble here). Each coil
   uses its own Ground, also in series wiring. A coil that faces an output backwards (its
   loop from `Point1` reaches the output's Ground before the output's Signal, e.g. the second
   coil of a humbucker in series) is spread the other way, from `Point2` to `Point1`, with the
   opposite sign, so the output gets the coil's real voltage and phase.
3. **A wire or cable never changes the signal.**
4. **A part changes the signal between its own two points** by
   `ElectricalConnection.GetTransfer(frequency, Z_after)` = Z_after(To) / (Z_part + Z_after(To)),
   in complex numbers. Pot segments are resistors (their share of the track), so a volume
   pot also reacts to the load after it. A branch to Ground therefore shows its effect on
   the part **before** the point it hangs on. The ribbon narrows along the part.
5. **At a fork** every branch starts with the full level of its point (nothing splits).
6. **At a join** the level is the average of the incoming branches weighted by their
   admittance 1 / (Z_before + Z_part); if a branch has no impedance, only such branches
   count. Z_before of the join is the parallel of those branch impedances.
7. **Return path:** points with Z_after = 0 (wired to Ground) are the way back to the
   coil's Ground. A part that ends there keeps its input level. The return path
   (`SignalRole.Return`) carries what flows into it (rule 9) and is drawn with that ribbon
   over a solid line of at least `ReturnWidth` in the coil color, so the wiring stays
   visible; the popup labels it "Return to ground".
8. **Dead-end branches** and dangling loops are ignored: only the coil's loop from Signal
   to Ground is drawn. A point off Ground that is reached only from Ground (a branch that
   only joins points of the return path, for example through a switched-off pickup) carries
   nothing and is left out with its connections.
9. **Output, main path and side branches.** A coil is heard only through an output: its
   signal must pass an `OutputPair` in its loop, from the output's Signal to its Ground. A
   coil whose loop has no output is not heard (no ribbons, like a coil without a loop). The
   connections on the way from the Signal point to an output's Signal point (and the output
   itself) are the main path (`SignalRole.Level`). If every way from the Signal point to an
   output passes a point wired to Ground, nothing of the coil reaches an output and the coil
   is not heard (no ribbons, like a coil without a loop). Every other branch hanging on a main path
   point is a side branch (`SignalRole.Diverted`). The main path is spread **forward only**,
   so a value changes only where something changes it, never because of what comes later
   (rules 2, 4 and 6 above apply only without an output):
   - each main point sees the circuit before it as a source (voltage and impedance, starting
     with the coil) and only the main path after it (Z_main, side branches left out);
   - a part lowers the level by Z_main(To) / (Z_part + Z_main(To)); parallel parts to the
     same spot act as one impedance (also for the source passed on);
   - at a point with side branches, the level drops from "without them" to "with them"; the
     side branches take that difference (split by admittance), and the source passed on
     includes them. A tone capacitor at the output shows its effect at the point it hangs on;
   - joined routes combine their sources (Millman). The output gets the real level.
   Side branches and the return path carry what flows into them, like
   currents: a side branch starts with what it diverts, a level part that ends on Ground
   adds its level, a fork splits by admittance (branches with no impedance share equally)
   and a join adds up (phasors).
10. **Display in decibels**, the scale on which the ear hears changes
   (`SignalSpectrum.ToDecibels`). A level ribbon is full at 0 dB and empty at
   `SignalSpectrum.SilentDecibels` (-40 dB, masked by the other bands and not heard); a side
   branch ribbon uses the same scale for what it diverts. The popup shows dB per band
   ("Diverted from output" for side branches, "Combined signal" only over levels); a value
   turns red gradually from `FaintDecibels` (-30 dB) to fully red at -40 dB. Levels below `MinimumVisibleLevel` (the silent -40 dB) are not drawn, and
   a level connection is drawn only when both of its ends are above it. Parallel parts
   between the same two points share one ribbon: on a level it ends at the level of their end
   point, on a side branch or the return path it carries the sum of their flows.
   Levels can exceed 0 dB near the coil's resonance; the ribbon width is capped there.
11. The flow animation runs in the spreading direction, from Signal toward Ground.

`SignalSpectrum` keeps complex phasors internally so out-of-phase coils cancel when
combined with `Combine`; `Bass`/`Mids`/`Treble` are magnitudes.

Element models used by the calculation: every coil is its `Resistance` in series with its
`Inductance` (`CoilPair.GetImpedance`, default a typical single coil, 6 kΩ and 2.5 H, set per coil pair in the part editor), resistors are real, capacitors are `-j/(2πfC)`, potentiometer segments are
resistors proportional to the wiper position, and wires/closed contacts are 0 Ω.

## When changing this area

- Keep path highlighting and signal mode on the same connectivity source
  (`GetElectricalConnections` / `GetConnectedPoints`), otherwise they will disagree.
- `SignalNetwork`, `SignalPathFinder`, `SignalPathOrientation`, and `SignalPropagation`
  are `internal`; the public entry point is `CircuitSignalTracer`.
- There are no unit tests. Verify by building and checking known schemes in the app,
  and ask the user before running the build (see AGENTS.md).
