# Load Manager: notes for assistants

- **Read first:** `..\DesignHub\docs\SUITE.md`: all seven repos, how they fit, the branches, the build, and **the
  owner's rules** (local commits only, no installs, stay in the project folders, never click the owner's windows).
- **Branch:** `dev/ui-pass-2`.
- **Projects:**
  - `LoadManager`, the engine (no UI):
    - `LoadSection`: the `Loads` section of the project file: level loads, zones, wall tops, the walls' dead load.
    - `GravityLoadPath`. What carries what is found from the geometry, level by level from the roof down: a beam is
      held up by every wall and column under it anywhere along it, and at an end with neither, by a beam it lands on
      partway along, else a beam whose end is there (`SupportsOf`, `BeamLoad.Supports`, each named "start", "end" or
      "at 12.5 ft"). Its reactions are its free body's (`BuildingModel.Statics.BeamStatics`, owner 2026-11-10): two
      supports by statics, an end past them a cantilever (a back support pulled up is said so); three or more a continuous
      beam, EI the same along it; a beam that cannot stand (fewer than two supports, or beams propping each other up over nothing) is the model's error `BeamNotHeldUp` (`BuildingModel.Statics.BeamSupports`, `ModelChecks`), and with any model error nothing is calculated (`Result.ModelErrors`, `FoundationCheck.NotChecked`; the window's red bar and its list, each error shown on its level when clicked; owner 2026-11-10). Beams are solved carried-before-carrier; beams bearing on each other round a loop (reciprocal
      framing) are solved together, going round until nothing changes (`SolveBeams`); a loop resting only on each
      other's ends is a mechanism, said so and not traced. The floors and flat roofs are framed by the model's framing areas (`Plates`: one plate per way the framing runs on a diaphragm, its joists running through the areas framed that way and ending where it turns; owner 2026-11-10/11); each area takes the loads of its **use** (`LoadSection.Uses`, `AreaUse`: a name and its D, L, Lr, S, entered once in Floor and roof loads): the one picked for it on the Loads plan (`AreaUses`, `SetAreaUse`: click the area, Shift+click several, one undo step), else the use named as the area is (its BM `Name`, any case), else the level's (`LoadOn`); each use loads its own part of the span, as a zone does (`Strip`); a load zone still wins inside it. Two plates meeting on a wall add their strips there, place by place (`LoadProfile.Plus`), never the larger, and a joist that cannot stand is the model's error `JoistNotHeldUp` (`BuildingModel.Statics.Joists`). A beam running along the joists or rafters carries half a
      spacing each side (`ModelDefaults.FloorJoistSpacing`, `RafterSpacing`), taken from the lines across the framing,
      **never from a member it carries** (owner 2026-11-10: a girder takes nothing off its beams; `Tributaries`). So does a
      wall along the framing (owner 2026-11-11: an edge wall takes its edge joist or rafter; `AlongStrips`). **No area load
      is dropped:** a row with no line across it goes to the nearest line along (`Leftovers`), and each plate's area load is
      checked against what its lines carry (`AreaCheck`, `Result.AreaChecks`, within 0.5%): one off is an error in the
      side panel (`AreaAccountSide`), the issues (`AreaNotCarried`) and `GravityBalance` (the hub's Fails). `AreaAccountTests`.
    - `WindUplift` / `RoofWind`.
    - `LateralSection` (now in `BuildingModel.Core`, `BuildingModel.Model`; 2026-11-06): the shear walls' forces on the foundation and each point's connector, written by the Shear Wall Calculator. Every plan draws them on the Ground plan (the shared sketch).
    - The foundation tab shows the Ground plan (the lowest level), not Level 2.
    - `FoundationAnalysis` and `LoadCombinations`: ASD and strength, every wind case, the envelope.
  - `LoadManager.Wpf`: the controls.
  - `LoadManager.App`: `LoadManagerApp.exe`.
  - `LoadManager.Tests`.
- **The rules this app stands on:**
  - Loads live only here (the `Loads` section), never in the BuildingModel classes.
  - The wind is the wind calculator's own `WindCases`, by name, one combination per case, never a range. The shear walls'
    forces come once for each way they share a wind (`<name> (rigid)`, `<name> (flexible)`, `LateralSection.WindOf`): each
    is its own wind case here, with that wind's roof pressures (`FoundationAnalysis.WindCasesOf`).
  - On save the app re-reads the file and replaces only `Loads`. Other apps' changes are kept.
  - **The plan's selection is the shared sketch's** (`InitPicking` in `MainWindow.Loads.cs`): walls from the model, the
    zones (`zone:<i>`) and foundation points (`point:<from>`) as its own objects. Several walls: one top load for all;
    several zones: delete them all. Never add a picking of its own.
  - **One Load Manager per project:** it holds the `loads` project lock (`ProjectLock` in `BuildingModel.Core`). Someone else's project opens view only (`viewOnly`: `Edit` puts the loads back, the side panel read only, no saves).
- **The foundation with no window:** `FoundationCheck` (LoadManager core): `RoofWindOf` (the wind from `WindCheck`),
  `Analyze` (the load path, the uplift, `FoundationAnalysis`), `Run` (all of it, with given shear wall forces). The window
  uses `RoofWindOf` and `Analyze`; the hub uses `Run`. Uplift is a flag for the foundation design, not a fault. Stale shear
  wall forces: `ModelFingerprint.ChangedFromModel(lateral.BasedOn, b)`.
- **Free bodies are WISE, for the gravity and the wind alike, and the body is the selection** (owner): `FreeBody.OfBody`
  of the selected members. W the weight; E the loads applied (the floors, the roof, the wind: never dropped); S the
  foundation; I where the body is cut: the reaction of every member connected to it that is not selected (a wall under
  it or standing on it, a beam end, a column base). A connection between two selected members is a pair inside the body
  (`Inside`): its halves cancel, out of the sums, drawn only with the internal forces shown. Every force knows the member
  at its other end (`Other`; the load path records it: `ConcentratedLoad.Source` and `Onto`, `WallTopLoad.AboveParts`).
  The wind's side (`Connections`, `Shears`) is per wind case, from SWC's `Lateral` (`ConnectionPairs` in
  `BuildingModel.Core`). `ConnectionBalance` checks every member and the whole structure in every case (ΣF, ΣM about three
  axes: `FreeBody.WindOutOfBalance`, one rule for the check and the window); `FoundationCheck.Run` includes it. In the
  window: Ctrl or Shift + click members in the 3D foundation for one body; View > Internal forces is the plans' and the
  free bodies' one setting. In a wind case (`OfBody(..., uplift, windCase)`) a free body has the gravity, the roof's wind
  in that case (its uplift pass) and the shear walls' connections in it, so its combinations with W balance too
  (`Imbalance`, `ConnectionsUp`); in the window, the case picked under Wind is the combinations' W. Gravity free bodies check
  ΣFz and ΣM too (`FreeBody.OutOfBalance`), every member and the whole structure by `GravityBalance` (in `FoundationCheck.Run`).
  **The joists carry what stands on bare framing** (owner 2026-11-12): `GravityLoadPath.Joisted`. A wall across them is a
  point on each joist it crosses (the lever rule between neighbours), a column or a post on the joist under it or the two
  either side; each joist by `BeamStatics` (continuous, EI constant), its reactions landing as from the level (`Source` the
  level ID). A bearing wall along them is the model's `WallNeedsBeam` error. A level's joists are one member, the level's
  ID (`FreeBody.OfJoists`; `Result.Joists`, `OnJoists`), checked by `GravityBalance`, opened from the side panel.
  **A floor system by others gets its loads allocated** (owner 2026-11-30: "allocate the loads ... trace the values all the
  way down"): everything landing on floor trusses or I-joists (`JoistLoad.ByOthers`) is listed in `Result.Allocated`
  (`AllocatedLoad`: a point, or a line with its profile, where it lands, from what) for their maker, and still goes down by
  the trusses' statics. A wall along such trusses is a line load on the truss under it, or shared by the two either side
  (`JoistLoad.Lines`; no `WallNeedsBeam` there). A roof brace landing on an attic's floor (`RoofTargetKind.Floor`, the
  model's rule U2a) is a point on that floor's joist or truss at its level's turn (`ontoFloors`); an attic floor at a sloped
  roof's own level is its own member, `GravityLoadPath.AtticOf(levelId)` (the level's ID there is the roof). A drawing of
  the allocated lines and points is still to make (ROADMAP).
  **The framing's own weight is always added** (owner 2026-11-12, no switch): `FramingWeight.PsfOn` (a joist's or flat-roof
  rafter's weight over the spacing, from the model's size and the framing's species: `NDS_WoodLibrary`'s
  `SpeciesInfo.WeightPlf`, G at 19 %) on every dead psf of a framed level (the level's, the zones', the uses'), in the
  gravity and uplift passes alike. The dead load entered is the rest (sheathing, finishes, ceiling). Hand tests write it in
  (`(10 + F) * width`).
  **The roof is a member** (owner 2026-11-11, gravity and wind): `FreeBody.RoofMember` (the roof level's id). Its body
  (`OfRoof`) has its loads E (`GravityLoadPath.PlateLoads`, kind by kind at their resultants) and each wall's and beam's
  share I, up, placed on plan (`PlanStart`, `PlanEnd`); a top wall or beam has the same I, down, `Other` the roof (never E).
  In a wind case those pairs carry the roof's wind too: the ties ("(the ties)"). Where rafters cross a wall or beam, its
  share is a point at each rafter (`RafterShares`: the lever rule between neighbours, so the points add up to the line and
  keep its moment, every kind and wind case); elsewhere a line. The 3D view does not pick the roof: the side panel's
  **The roof's free body** (or **Add the roof**) opens it, its deck drawn see-through, its forces where they are on plan.
  Upper beam ends and column bases carrying hold-downs: the net force on each support at worst (`UpperUplift`, step 5;
  SWC sizes their connection for the hold-downs alone: conservative, the owner's choice for now). Every diaphragm too
  (step 6): its own wind (`Lateral.Diaphragms`), the walls' shears under it and from above as pairs (`ShearPairs`, in
  `BuildingModel.Core`), ΣFx, ΣFy and ΣMz in the rigid cases (`ConnectionBalance.DiaphragmOutOfBalance`). The Foundation page steps up through the levels
  (the level bar; `OnFoundationPlan`: the footings drawn on the foundation's own plan only); a level's diaphragm clicked shows its
  free body in the side panel, one case at a time (`DiaphragmPanel`, `ConnectionBalance.DiaphragmForces`), the plan drawing the
  same case (`SketchCanvas.FreeBodyCase`). What carries
  each pair, in words, comes from the connection details (`WoodFraming.Connections`, `ConnectionsSection.Describer`: the
  file's "Connections", or a fresh design's passed to `FoundationCheck.Run` / `ConnectionBalance.Run`); the details are
  not the model's.
- **Start page:** `--page loads|foundation|foundation3d` after the project's path (the hub's steps), `ShowPage`.
  `--select <id>` opens the plan at a member (`SelectMember`). Building > Edit building… saves, opens the Building
  Model (copied next to the exe) on the project, waits and reads the building again.
- **Roof ties** (`WindUplift`, `RoofTie`; owner): the C&C uplift where it is higher than the MWFRS uplift at the same wall
  or beam, else the MWFRS (`Governs`); place by place along it too (`Along`, `RoofTieStep`: cut where any of them changes).
- **Build:** `MSBuild LoadManager.sln -restore`.
- **Test:** `vstest LoadManager.Tests\bin\Debug\net472\LoadManager.Tests.dll`.
- **The suite's TODO list** is `..\ShearWallCalculator\ROADMAP.md`.
