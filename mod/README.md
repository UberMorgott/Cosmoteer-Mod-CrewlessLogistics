# Crewless Logistics 0.6.3

Cosmoteer mod for game 0.30.5. `CrewlessLogistics.Belts.dll` (loaded by Yet Another Mod Loader, Workshop 3577650065) injects **Electrical Network** switches and sockets into powered parts at game load while the native network moves batteries, and also runs conveyor belts. Install Yet Another Mod Loader via its `Installer.bat`, trust the library (DLL) when asked, and restart the game (after updates, restart; if asked to trust the library again, confirm and restart once more). Without the loader/DLL, cables and belts appear as parts, but devices get no Electrical Network switch/sockets and belts are plain floor.

## Belts

- Two-lane conveyor belts (crew-walkable, auto-curve, side-loading), a 1x2 splitter, a directional connector with a resource filter (Auto by default) and a belt crossing over a Heat Pipe or electrical cable. Found in the Storage and Power tabs.
- Multiplayer: everyone needs the same mod, mod loader and game version.

## Devices

- Enable **Electrical Network** on each participating reactor, capacitor and consumer. The remembered switch defaults off. Thermal overclock is separate.
- All 47 vanilla powered consumers, three reactor sizes and the capacitor are integrated, along with powered parts, reactors and power storages from other mods that use standard battery storage (injected at game load by `CrewlessLogistics.Belts.dll`).
- Electrical ports follow permitted physical perimeter edges. Native prohibited construction zones and reserved barrel/exhaust cells are excluded. Original doors and crew access are preserved.
- Consumers are receiving terminals. Capacitors and reactors relay the electrical network through native bidirectional buses. An empty reactor with generation off can relay energy when its electrical switch is on; it still cannot receive cells into its reserve.

## Cables

- Armored cable: black vanilla armor, four automatic connections, vanilla heat pipe durability (1000 HP, armor look only), no crew passage. Cost: 4 coils and 2 steel.
- Crew crossing: white floor with native metal fins and crew passage, two opposite cable ports, perpendicular doors and native 80% crew speed. Rotate to change cable direction.
- Detailed navy cylinders and metallic clamps reuse the original vanilla pipe geometry. Rounded green glass sits beneath a metal grille; the old thin axial stripe is removed. Metal end clamps remain unlit. Exterior roofs show plain vanilla hull.
- The glass lamps light when an enabled connected reactor or capacitor exposes at least one complete standard cell. This availability query does not consume energy.
- Cable art is plain PNG sprites baked from the vanilla pipe art, drawn on vanilla render layers with no custom shader. The lamp is a native additive light sprite switched by source availability.
- Thermal pipes and electrical cables remain separate networks. Two ordinary cable styles and one independent thermal/electrical crossover are registered.

## Energy

- One network unit is one whole cell. Vanilla storage still uses 1000 internal units per cell.
- A partial deficit waits until an entire cell fits. Native integer IO selects recipients and accounts for each withdrawn and delivered cell.
- Consumers fill before capacitors. Reactors supply consumers first; capacitors supply only while no reachable reactor holds a whole cell. Reactor-to-reactor and capacitor-to-capacitor charging are filtered out.
- Engine-room delivery skips recipients whose Electrical Network switch is off.
- Rocket module aliases and scaled engine-room crew distribution are not exposed as overlapping or multiplied capacity. Boost charging lockout and original crew paths remain native.

## Loading and testing

After updating, restart the game; if Yet Another Mod Loader asks to trust the library again, confirm and restart once more. Enable Electrical Network on every device in the test circuit (on reactors look for **Electrical Network**; **Thruster Power Distribution** is a separate switch on Engine Rooms). Isolate crew battery delivery when checking the network itself.

Test a reactor and several consumers, then place one or two capacitors inline. Check continued consumer supply, capacitor recharge, reactor disconnection, cable cut/reconnect, rotated crossings, both floor/roof views, and an independent thermal branch.

Device sockets are added at game load by `CrewlessLogistics.Belts.dll` to every registered part with a recognized battery schema, vanilla or modded; the developer install command is `Install-Mod.ps1`. DLL-created parts, custom energy resources and unknown storage behavior are skipped with a reason in `Logs\CrewlessLogistics.Belts.log`.

Native regression checks exercise real parser, storage, IO, topology and CPU preview helpers using synthetic ownership and manually stepped scheduling. They do not establish full game rendering, scheduling, persistence, destruction or multiplayer behavior.

The editor's shifted internal electrical spokes and compatible-device markers are suppressed. Exact native primary placement markers and physical cable artwork remain; permanent room socket dots are removed. Diagnostic electric cable routes are hidden. The mixed crossing retains a centered native thermal indicator.

## More

- Version history: `CHANGELOG.md` in the source repository.
- Source, issue tracker and bug reports: <https://github.com/UberMorgott/Cosmoteer-Mod-CrewlessLogistics>
- Cable and icon sprites in `assets/` are derived from Cosmoteer game art for modding purposes.
