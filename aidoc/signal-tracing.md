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
- The path leaves out a potentiometer segment that has the whole track resistance, because the wiper
  is then fully on the other side (`CircuitPathRenderer.GetNeighbors`): at 0 % only W–B is connected,
  at 100 % only A–W, in between both. Each section of a balance potentiometer is judged separately.
- A new potentiometer type follows this rule without changes when it derives from `Potentiometer` and
  its `GetElectricalConnections()` sets `Resistance` and `Potentiometer` on every segment. The segment
  resistance is compared with `Potentiometer.Resistance`, so that has to be the whole track of a section.

## Signal mode (coils)

Pipeline, all in `Gwire/Services`, called once per render by `CircuitSignalRenderer`:

1. `CircuitSignalTracer.TraceWithPoints(circuit)` loops over every `CoilPair` in the circuit.
2. `SignalNetwork(circuit, coil)` collects all `ElectricalConnection`s that have an
   impedance and de-duplicates ideal wires. Connections with no impedance (cables, wires,
   closed contacts, and the links between a point and its `ConnectionPoints`) are `Wires`;
   they merge their points into one node (`Nodes` maps every point to the point that
   represents its node). Connections with an impedance are `Parts`; they connect nodes in
   the adjacency list, which excludes the coil itself (so the coil cannot close its own path).
3. `SignalPathFinder.FindStartPin(coil, network, outputs)` decides whether the coil is shown
   and returns its start pin and the output its signal goes through (rule 1); a coil with none is skipped.
   `SignalPathFinder.FindConnections(coil, network)` finds every part on a simple path
   between the nodes of the coil's two pins (the coil's loop), as pairs of nodes.
   `SignalPathOrientation.Rank` orders the loop's nodes from the start pin to the other pin
   (st-numbering).
4. `SignalPropagation.Calculate` spreads the signal along the ranked loop (rules below)
   using each part's `GetImpedance(frequency)` for 120 Hz, 1 kHz, and 5 kHz. For each
   band the levels of all loop nodes are solved together, as one small system of equations.
   It returns a `PointSignal` (spectrum) for every point of a loop node
   and a `SignalFlow` (start and end value) for every loop part, oriented from the start pin
   toward the other pin, and for every kept cable of a loop node (rule 1), oriented along the path (rule 2).
5. `CircuitSignalTracer` turns this into `SignalTraceResult`: per-connection signals per
   coil at both ends (`SignalConnection.Signals` at `From`, `EndSignals` at `To`, used for the
   colored ribbons) and per-point `PointSignal`s per coil (used by the point inspection popup,
   `PointSignalModal`).

### How a coil's signal spreads (required behavior)

The ribbons visualize where a coil's signal goes and how each part changes it. The signal
spreads node by node, in the order it travels around the coil's loop, so it stays visible
which part changes what.

1. **Through an output.** A coil is shown only if its signal goes through an output
   (`OutputPair`). The check works on 0 Ω nodes for the current switch states and pot
   positions. For each output separately and for each of the coil's two pins: is there a path
   pin → … → output Signal pin (`Point1`) → through the output → output Ground pin (`Point2`)
   → … → the coil's other pin, in which no node repeats and which does not go through the coil
   itself (between the pins it goes only over other parts)? Exactly one pin passes: that pin is
   the start pin, where the signal leaves the coil. No pin passes, or both pins pass: not shown.
   With more outputs the first output (circuit order) for which exactly one pin passes decides;
   the coil is shown if any output passes. Dead-end branches are ignored.
   Inside a loop node only cables between its terminals (points where a loop part attaches,
   plus the start pin in the start node and the other pin in the end node) are kept; dangling
   cables are pruned leaf by leaf and get no signal and no ribbon.
2. **Cables carry, parts change.** Points connected by cables or closed contacts (0 Ω) are
   one node. A cable never changes the signal; it shows the value of its node. A coil whose
   `Point1` and `Point2` are one node is shorted and not shown. There is no exception for
   older parts that draw a coil as a wire between its terminals; such a coil is shorted.
   A cable points along the path: inside a node it runs from where the signal leaves a part
   into the node (the point-level `To` end of an incoming part, or the start pin in the start
   node) to where it enters the next part (the point-level `From` end of an outgoing part, or
   the other pin in the end node). For every such entry and exit of a node, each cable on the
   shortest path between them (BFS over the node's kept cables) gets that direction; a cable
   keeps the first direction it gets. Kept cables on no such path keep their own `From`/`To`.
3. **Direction.** The signal always flows from the coil's start pin (rule 1) to its other
   pin, one way, whatever is grounded. The calculation runs from the start pin; when the start pin is
   `Point2` the sign is flipped (in addition to `Winding` × `Polarity`), so the phase stays
   real and a coil wired in reverse gives the opposite phase.
4. **Strength.** The value is the signal strength in dB per band (120 Hz, 1 kHz, 5 kHz),
   relative to the coil's open voltage. 0 dB = everything the coil gives. It is measured from the
   Ground pin (`Point2`) of the output the signal goes through (rule 1), so the value at the
   output's Signal pin is what the output gets, also when the coil's other pin is not on ground
   (coils in series).
5. **A part changes the signal only at its output.** Its ribbon starts with the value of
   its input node and ends with the value of its output node, so the change shows after it. The
   values come from the whole loop at once: in every node the currents in and out are equal, and the
   coil is a source of its open voltage in series with its impedance.
6. **Forks and joins.** At a fork every branch starts with the node's value. At a join the
   incoming routes combine into the node's one value, which continues into everything after it.
   What the routes share after the join loads the coil once, not once per route.
7. **Consumed signal.** The node of the output's Ground pin, and every loop node the signal reaches
   only through it, is silent: the signal was used up. The way back to the coil is still drawn
   (rule 8). A node also reachable another way keeps its value.
8. **Display.** A ribbon is a solid line in the coil color; its width follows dB, averaged
   over the spectrum: 0 dB is the normal full width, thinnest line at
   -40 dB (`SignalSpectrum.SilentDecibels`) and below (no longer hidden). A value above 0 dB
   is shown as it is, the ribbon gets wider, no cap. Red from -30 dB (`FaintDecibels`) to
   -40 dB. A ribbon silent at both ends (every band at -40 dB or below, e.g. the way back from
   the output to the coil) is drawn 5 px wide (`SilentWidth`) without narrowing, with moving dark
   dots instead of the white flow dashes. The popup shows dB per band. Parallel parts between the same two points share one
   ribbon; it ends at the level of their end point. Where a ribbon crosses over a ribbon drawn
   earlier, a short white outline (`OutlineWidth`, 5 px each side) is drawn under it at the crossing
   (`SignalPathGeometry.GetCrossings`); ribbons meeting at a point get none.

The flow animation of a part runs from the start pin toward the other pin. A cable inside one
node is animated along the path, from where the signal enters the node toward where it leaves (rule 2).

`SignalSpectrum` keeps complex phasors internally so out-of-phase coils cancel when
combined with `Combine`; `Bass`/`Mids`/`Treble` are magnitudes.

Element models used by the calculation: every coil is its `Resistance` in series with its
`Inductance` (`CoilPair.GetImpedance`, default a typical single coil, 6 kΩ and 2.5 H, set per coil pair in the part editor), resistors are real, capacitors are `-j/(2πfC)`, potentiometer segments are
resistors proportional to the wiper position (for a balance potentiometer see [domain-model.md](domain-model.md#key-types)), and wires/closed contacts are 0 Ω.

## When changing this area

- Keep path highlighting and signal mode on the same connectivity source
  (`GetElectricalConnections` / `GetConnectedPoints`), otherwise they will disagree. The only
  intended difference is the potentiometer segment left out of the measurement path (see above);
  signal mode needs its resistance for the calculation.
- `SignalNetwork`, `SignalPathFinder`, `SignalPathOrientation`, and `SignalPropagation`
  are `internal`; the public entry point is `CircuitSignalTracer`.
- There are no unit tests. Verify by building and checking known schemes in the app,
  and ask the user before running the build (see AGENTS.md).
