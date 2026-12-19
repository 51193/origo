# Changelog

All notable user-observable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

> See [AGENTS.md](AGENTS.md) for the development loop and [docs/release-process.md](docs/release-process.md) for Changelog and release rules. Changes are recorded only after passing the full loop (source -> tests -> run/fix/retest -> changelog -> documentation -> commit -> post-commit `scripts/bash/ci.sh` -> post-commit `scripts/bash/lint-commits.sh`).
>
> Repository-only tooling, documentation, and contributor-workflow changes are tracked in git commit and pull-request history rather than this file.

---

## [Unreleased]
### Added

- **3D Match-3 Sample Demo (`samples/Match3Demo/Origo.Match3Demo`)** — added a playable
  3D Match-3 roguelike demo (`Origo.Match3Demo`, `Origo.Match3Demo.Logic`,
  `Origo.Match3Demo.Logic.Tests`) showcasing faceted 3D crystal gemstone
  entities with filigree bezels, custom prismatic dispersion shaders, and
  mouse-follow drag physics, score/combo-scaled camera shake and burst VFX,
  a Godot 4.7 Forward+ Vulkan physically-based Rembrandt chiaroscuro lighting
  pipeline (4K PCSS soft shadows, SSAO, real-time SSIL indirect bounce,
  4x MSAA, ACES Filmic HDR glow, eclipse-synced sky/box-projected indoor
  `ReflectionProbe`, restrained volumetric fog, and subtle menu-only macro DoF),
  a narrative first-person 3D diegetic Gothic study Main Menu (moonlit cathedral
  arched window with carved stone-and-bronze boss rosettes, lancet ribs, sill
  taper candles, brass lunar spyglass and decanter, shadowed cathedral window
  `SpotLight3D` carving architectural light shafts with subtle elevated dust
  motes, and a centered, phase-locked A0–A15 Blood-Eclipse exterior vista shader
  transitioning from silver moonlight through a crisp partial lunar umbra &
  flapping bats, spire watchfires & scarlet ash rain, to a pitch-black obsidian
  total blood eclipse corona with crimson storm sheet-lightning, bookshelves,
  warm flickering shadowed wall sconces, desk chamberstick, and asymmetric
  right-desk brass vigil stub candle shifting continuously to incandescent
  blood-ember flames as Ascension climbs, seated hearth bounce sculpting the
  vertical front drapes and drawers, physically-based Charlie/Sheen double-sided
  gold-embroidered crimson damask velvet table shroud casting real lift shadows
  with hover-arch keyhole reveal, and interactive desk heirlooms for New Run,
  Resume sculpted mahogany silver crossbow case, Continue Chronicle Grimoire
  with brass corner guards and silk bookmark, Load Save unfurling tabletop
  lectern scrolls, a 15-pip 3D Blood-Moon Eclipse Orrery dial with procedural
  lunar-crater/live-eclipse moonstone shader, sweeping pointer needle,
  mouse-wheel/click stepping, and a two-page open Gothic Grimoire 15-tier Blood
  Pact Codex showing conquered seals, ZH/EN Illuminated Folio & Quill, and Quit
  brass candle snuffer) with zero-black-screen velvet
  cloth-peel and forward-leaning Bezier camera-arc transitions into gameplay
  and bilingual ZH/EN localization persisted via `SystemBlackboard`, a top-down
  2D Blood Moon Gothic Sanctum Plaza arena with a central carved stone Sanctum
  Bastion inlaid with a rotating arcane rune circle, 360-degree converging
  late-game Vampire-Survivors-style undead monster tides (up to 72 concurrent
  foes, tempo-calibrated at 0.68x movement speed with proportionally scaled
  hero/arsenal damage and measured visual gait/projectile pacing for generous
  Match-3 reaction space, zero-collision smooth horde flow with golden-angle
  micro-spread, critically damped springs, and greedy HP-bar de-overlap
  keeping mercenaries, bosses, and shields cleanly legible) mixed with
  knockback-resistant Elites, knockback-adapting swarms, and 3 in-arena-clamped
  Chapter Bosses featuring rotating imperial blood-gold occult floor sigils and
  a dedicated ornate top-of-plaza Boss health bar (9-stage campaign + Endless
  Mode), 6 base weapons with
  Vampire-Survivors-style Blood-Moon Forge super-weapon evolutions and 2
  Prismatic god-weapons, 6 relic accessories, 4 Gothic mercenaries with
  heraldic miniature pigments, double-ring sacred enamel pedestals, and
  gem-color Match-3 synergy (plus Amethyst full-squad bursts), sculpted 4-prong
  wrought-iron corner braziers with procedural turbulent GLSL fire shaders
  physically illuminating a Sobel normal-mapped PBR cobblestone plaza and
  eclipse-synced character catchlights,
  coplanar bronze-framed enemy HP bars, sub-stepped
  damped recoil springs, silhouette rim outlines, off-edge enemy walk-in,
  impact-latched combat sync, anti-jitter firing-stance animations and bespoke
  Gothic projectile VFX, a bilaterally symmetrical chamfered PBR 3D hinged
  tabletop collector's box with lengthwise-grain walnut framing, carved front
  relief drawers with cathedral bronze borders and pendant bail-ring pulls,
  centered keyhole escutcheon and ring-pull, riveted exterior
  and interior brass strap hinges, crimson damask interior door linings with
  inlaid gold astrolabe filigree, and continuous flanking study table props
  (bestiary chart with blood-fuller forged silver dagger and brass loupe,
  compact-overhead chamberstick with bolts, moonlit silver-bound field ledger,
  smoked-garnet elixir phial, recessed hairline antique-brass desk-mat frame,
  brass compass and coins), rotating cast-brass compass-rose lock
  clasp, mipmapped PBR/GI lighting with Gothic window mullions, billowing
  curtain shadows, a sculpted 3D Gothic mechanical gem dispenser chute along
  the top board rim with twin counter-rotating horological escapement gears,
  eclipse-synced pilot jewels, per-column guide teeth, shader slot-emergence
  clipping, and per-column emergence-only eclipse-tinted slot lights (lighting
  strictly the active dispensing columns while passing through the chute lip,
  shifting smoothly from warm gold at A0 to blood crimson at A15), a
  non-blocking early-onset proximity heavy-eyelids danger cue (awakening gently
  from `5.35u` with a smooth progressive ramp) featuring wide Gaussian-blurred
  eyelid margins, 17-tap concentric optical bokeh defocus, an ultra-soft
  defocused eyelash bokeh veil with subtle optical double-shadow ghosting, and
  dreamy blurred double-vision paired with a saturated radial arterial-crimson
  Sanctum hit flash, cumulative 16-tier Blood-Moon Ascension
  (`A0`–`A15`) with Slay-the-Spire-style mechanic modifiers (A2 4-shield
  Sanctum, A3 opening pre-locks, A4 +15% shop/8g reroll, A6 Elite Iron Poise,
  A7 shared draft reroll, A8 2-layer wrought-iron & amethyst curses, A9 Lv.5
  evolve + execute, A10 incandescent obsidian-crimson Bloodstone obstacles
  rewarding +3g & -1.5s CD on shatter, A11 inner-ring Scarlet Frenzy, A12
  3D blood-wax sealed shop bay with high-contrast museum surcharge badge, A13
  translucent hexagonal Chromatic Ward Elites, A14 Boss Phase-2 abilities, and
  A15 Stage 9 Double-Lord Encore),
  and an edge-weighted wandering champagne-gold faceted gem glint preserving
  uniform jewel saturation across all 64 tiles, a diegetic 4x3 (12-bay)
  fixed-slot 3D Black Market Shop illuminated by 3 shadow-casting museum
  gallery `SpotLight3D` fixtures mounted on antique-brass picture lamps with
  soft lower-shelf bounce, drifting golden cabinet dust motes, carved rosewood
  shelf plaques, engraved brass category headers, recessed collector alcoves,
  bespoke painterly circular relic/mercenary medallions,
  randomized row stock, lock persistence, Sanctum Elixir Max-HP reinforcement,
  explicit free Blood-Moon Forge evolution CTA, color-coded mercenary formation
  toggles, and explicit purchase-state reasons inside the opened box, a
  procedural Gothic audio engine with 26 synthesized sound effects and mute
  toggle, a 46-augment Hextech-style draft system with bespoke circular
  medallion art, tactile stone/vellum Silver / Gold / Prismatic Art Deco Gothic
  frames with a contoured iridescent Prismatic aura, semantic color-coded
  descriptions, independent per-slot rerolls, multi-stage prerequisite chains,
  live board expansion (8x8 → 9x9 → 10x10), compact 3-button combat toolbar
  with wave progress and visual Sanctum HP pips, mid-battle pause (`P`/`Esc` +
  HUD button), and mouse-only active skills (smart auto-cast toggle, right-click
  gem instant-cast, and optional `Q`/`W`/`E` hotkeys),
  multi-match special tiles (`LineH`, `LineV`, `Bomb3x3`, `ColorBomb`) with
  instant-clear sequential BFS chain waves, 3-phase ColorBomb Astrolabe VFX,
  bespoke gem-transformation animations, physical-fall animation barrier, a
  five-invariant mathematical balance framework (`Match3Balance`, Normal and
  Blood Moon difficulty tiers persisted via `SystemBlackboard`, subcritical
  cascade damping, cascade-layer trigger normalization, three-bucket damage
  scaling with Boss leaky-bucket DPS soft-cap and freeze resilience, bounded
  gold faucets with escalating scroll pricing, weighted independent slot
  rerolls, and headless Procedural Persona CI balance gates), comprehensive
  live behavioral telemetry (`Match3Telemetry` + `Match3TelemetryRecorder`
  JSONL logger) with a standalone zero-dependency Python funnel and
  difficulty-calibration analytics report tool
  (`samples/Match3Demo/tools/analyze_telemetry.py`), an automated 8-scene
  visual audit capture harness (`Match3VisualAuditRunner`), cross-entity score
  observation, session flow state machine, deferred spawning, and anytime /
  mid-cascade Save/Load.

- **Evolution Demo organ visuals, live neural graph, observation tools, and
  Origo showcase upgrades** — `EvolutionWorldView` now tracks dynamic viewport
  sizing and renders organ silhouettes (armor plates, spike spears and
  batteries, digestive/toxin cores, eyes, sprint wakes), distinct shapes for
  soft/tough/toxic food, selected-creature sense and spike-aim overlays, and
  deterministic `FastNoiseLite` pond bathymetry. The inspector embeds a live
  `NeuralGraphView`, and players gain Follow Camera (`F`), Ecological View
  filters (`V`), Star-Creature spotlight cycling (`Tab`), cursor-targeted pond
  tools (`1`–`6`: inspect, drop soft/tough/toxic food, mutate, cull), an
  Enrichment on/off toggle and Campaign reset in `UnlockOverlay`, background
  `DiversitySparkline` sampling, `EvolutionEventObserver` chronicle notices,
  and an in-game Origo console drawer (`~`) with custom `pond_*` commands.

- **Evolution Demo framework contract alignment** — saves and shutdown flush
  state and profiler handles through `BeforeSave`/`BeforeQuit` hooks,
  `OvergrowthStrategy` explicitly orders `After` `evolution.world`, entities
  spawn from `scene_aliases.map` and `snd_templates.map`, UI and console
  commands route through `WorldControlStrategy`, and each ecology box persists
  its deterministic XorShift128+ random streams in `SessionBlackboard`.

- **Entity data removal and key inspection (`ISndDataAccess` / `IBlackboard`)** —
  added `RemoveData(string)` (notifying observers with `(oldValue, TypedData.Null)`),
  `ContainsData(string)`, and `GetDataKeys()` on `ISndDataAccess`, and
  `Remove(string)` and `ContainsKey(string)` on `IBlackboard` (implemented across
  `Blackboard`, `PersistentBlackboard`, and `ReadOnlyBlackboard`).

- **Strategy presence queries (`ISndStrategyAccess` / `ISndActiveStrategyAccess`)** —
  added `HasStrategy(string)` on `ISndStrategyAccess` and
  `HasActiveStrategy(string)` on `ISndActiveStrategyAccess` so game code can
  check mounted strategies directly without maintaining mirror data keys.

- **Structured logger on strategy, state-machine, and runtime contexts** —
  exposed `ILogger Logger` on `ISndContextRuntime`, `IStrategyContext`,
  `IBeforeSaveContext`, `IBeforeQuitContext`, and `IStateMachineContext` so
  strategies and state-machine hooks can emit structured logs without engine
  dependencies.

- **Generic `TypedData.From<T>` and `SndMetaFluentBuilder.SetData<T>`** —
  added `TypedData.From<T>(T)` and `SndMetaFluentBuilder.SetData<T>(string, T)`
  so callers can populate `SndMetaData` with any non-null registered inline or
  reference type (including Godot `Vector3` and `Color`) before spawning.

- **Deferred session entity spawning (`ISessionRun.RequestSpawn` / `RequestSpawnMany`)** —
  added `RequestSpawn(SndMetaData)` and `RequestSpawnMany(params SndMetaData[])`
  on `ISessionRun` as the deferred counterpart to `RequestKillEntity`, safe to
  call during entity `Process`. Queued spawns drain at frame end after
  `KillPendingAllSessions` and before system deferred actions (such as saves),
  preventing name collisions on same-frame replacement and ensuring newly
  spawned entities are included in same-frame snapshots.
- **`ISndContextContent` facet** — `ISndContext.Content` exposes template
  cloning, static file access, and the entry configuration path;
  `ctx.Content.Template` / `.FileAccess` / `.EntryConfigPath` replace the
  former flat members. `ISndContext` now exposes only `Bootstrap()`,
  `Shutdown()`, and the four typed facets.

- **`ISndContextPersistence` facet** — `ISndContext.Persistence` exposes save
  operations, save-related lifecycle entry points, save-internal file access,
  and the save root paths; `ctx.Persistence.Save` / `.Lifecycle` /
  `.ArchiveFileAccess` / `.SaveRootPath` / `.InitialSaveRootPath` replace the
  former flat members.

- **`ISndContextState` facet** — `ISndContext.State` exposes the blackboards,
  progress state machines, and the state-machine context;
  `ctx.State.Blackboard` / `.StateMachines` / `.StateMachineContext` replace
  the former flat members.

- **`ISndContextRuntime` facet** — `ISndContext.Runtime` exposes the deferred
  action queue and console submission; `ctx.Runtime.Deferred` /
  `ctx.Runtime.ConsoleAccess` replace the former flat members.

- **Evolution Demo swaps ecology boxes instead of deleting the old foreground** —
  `RequestSwapForegroundLevel` persists the old foreground, remounts it as a
  background session with `syncProcess`, and mounts the target background as
  the new foreground. The box UI uses the swap path, so switching foreground
  preserves both boxes and their state. The previous destructive
  `RequestSwitchForegroundLevel` remains for ordinary non-box level switches.
- **Evolution Demo analysis reports living lineage structure** — the genome
  analysis tool now derives per-save living lineage counts, founder lineages,
  gen0 share, largest-lineage share, normalized lineage entropy, new/lost
  lineages, prior-lineage survival, and turnover from the saved lineage ids.
  The timeline and metrics JSON carry the sequence, `--lineages-csv` writes one
  row per living lineage per save with founder/gen0 flags, and the HTML report
  includes lineage/cohort tables. The game now saves `evo.rootLineage`, which is
  inherited unchanged through mutation-lineage changes, and
  `evo.spawnOrigin` (founder, child, enrichment, innovation, overgrowth); the
  tool reports stable root-lineage structure and spawn-origin counts alongside
  the mutation-lineage view, and `--root-lineages-csv` writes one row per
  living root. New generation-0 lineage ids are a founder-injection proxy; the
  docs call out that ordinary lineage ids are mutation clusters, while root
  lineage is the stable ancestry view.
- **Evolution Demo records death causes** — starvation, lethal spike predation,
  and maximum-age deaths are persisted as cumulative controller counters. The
  analysis timeline, metrics JSON, and HTML report expose the counts and shares;
  older saves report no death counters rather than fabricating zeroes.
- **Evolution Demo records per-root deaths** — the controller persists cumulative
  cause totals by root lineage. `--root-mortality-csv`, `rootMortalitySequence`,
  and `rootMortality` expose root × cause data; interval columns and
  `--root-survival-csv` track living/extinct roots across saves, so a root can
  be followed from living ancestry to starvation, predation, or aging deaths.
- **Evolution Demo content gates are box-scoped** — genome founder/mutation gates
  are now explicit `GenomeContentGate` instances owned by a `GameplayRuntime`;
  `BoxUnlockProfile` and `GameplayMode.Profile` define fixed per-box unlock sets
  without process-global filter state. The demo call sites pass the owning box
  gate for founders and mutations.
- **Evolution Demo runs ecology boxes as sessions** — the foreground pond and a
  background meadow are separate `ISessionRun` instances with their own
  `GameplayRuntime`, `EcologyBox`, unlock profile, controller, pipeline, and save
  payload. Box profiles are stored on both the session blackboard and controller;
  strategies resolve the owning box runtime; load/new-game reconciles the live
  session topology. The demo smoke requires two live boxes whose controllers
  both advance.
- **Evolution Demo analysis is box-aware** — saves are read only with
  `box.id`/`box.profile`, `genome --box <id>` selects one ecology box from a
  multi-box save, mixed-box input is rejected, and metrics JSON carries a
  `box` object plus per-save `boxId`/`boxProfile`. `--pool` no longer merges
  distinct boxes.
- **Evolution Demo exposes box management** — the `Eco Boxes` HUD button and
  `G` open the ecology-box panel, which lists every box, switches foreground,
  pauses/resumes one or all boxes, deletes background boxes, creates
  all-enabled, no-predation, or empty manual-start boxes, and seeds or moves
  the selected creature into a chosen target. Keyboard shortcuts remain
  optional accelerators.
- **Evolution Demo simplifies the HUD** — the top-left status now shows the
  essential simulation time, population, generation, food, foreground box, and
  run state; box management is the first HUD action under `Eco Boxes`.
- **Evolution Demo supports manually seeded boxes** — `box.manualStart` skips
  default founders for a normal box; the caller seeds it through `Seed` or
  `BoxMigration`. This is the arena model: a regular box with the all-enabled
  profile and a hand-picked initial population, sharing reproduction, food,
  collision, migration, save, and analysis paths.
- **Evolution Demo gives each box an isolated root namespace** — every box
  owns a persisted `box.rootBase`; founders and injected roots are allocated in
  that namespace while descendants and migrants keep their source root id.
  Root birth/death maps can therefore use int ids without cross-box collisions,
  and the root origin box remains recorded alongside the id.
- **Evolution Demo migrates creatures between ecology boxes** — `BoxMigration`
  validates the destination profile against every expressed organ, action, and
  sensor, then transfers the genome, phenotype, energy, age, lineage, root
  lineage, meal/kill counters, and root-origin box. The source entity is removed;
  root origin is preserved separately from the local root id to avoid cross-box
  collisions. The smoke migrates a pond creature to the meadow, saves and loads
  the result, and verifies the genome and root origin are unchanged.
- **Evolution Demo records births by root lineage** — cumulative ordinary and
  overgrowth births are persisted per stable root; analysis emits
  `rootBirthsSequence`/`rootBirths`, adds births and net growth to root
  survival rows, and exposes them to manifest metrics.
- **Evolution Demo analysis reports root survival hazard** — per-save
  living/new/lost roots, interval hazard and retention, plus extinct-root
  lifetime and extinction-share summaries. Root survival CSV also carries
  interval births and interval net growth.
- **Evolution Demo analysis compares runs by regime** — the new `batch`
  command reads per-run metrics JSON and writes a cross-run HTML/CSV/JSON
  comparison of high/low population regimes, root diversity, mortality shares,
  top-root dominance, top-root survival, root extinction, and a Wilson
  interval for the high-density share.
- **Evolution Demo analysis auto-discovers manifests and event rates** — a
  `manifest` command scans run trees and sidecar labels to write a portable
  experiment manifest; `--event-rates-csv` derives interval rates from any
  selected cumulative controller counters.
- **Evolution Demo analysis accepts versioned experiment manifests** — batch
  runs can carry arbitrary labels and select metrics by JSON paths, so future
  mechanics can be compared with `--group-by` without adding mechanism-specific
  report code. Numeric metrics aggregate min/median/max, booleans aggregate
  proportions with Wilson intervals, and derived ratios use manifest
  arithmetic expressions.
- **Evolution Demo campaign tests can isolate content controls** — planned,
  idle, cheapest, and greedy policies honor
  `ORIGO_DEMO_CAMPAIGN_ENRICHMENT=0` and
  `ORIGO_DEMO_CAMPAIGN_PREDATION=0` while leaving the rest of the plan
  intact. This supports controlled 2x2 experiments without bypassing the
  real unlock gates.
- **Evolution Demo campaign tests model different players** — the headless
  campaign runner can now spend Evolution Points through named player models:
  `planned` (save for the next capacity/survival goal), `idle` (long-interval
  batch shopping), `cheapest` (buy the cheapest core ability), and `greedy`
  (buy-everything control). A fresh benchmark starts at zero
  points/unlocks, purchases go through the normal cost/prerequisite/milestone
  gates, one policy decision is logged with points before/after, and the
  strategy is included in `DEMO_CAMPAIGN`/`DEMO_BENCHMARK_OK`. Campaign
  design/playtest docs and compact strategy baselines now live under
  `samples/EvolutionDemo/Origo.EvolutionDemo/Docs/`.

- **Evolution Demo analysis adds food-access, origin, and diet observability** —
  the genome analysis tool now reports food inventory by type (soft/tough/
  toxic/corpse), live patch count/radius/coverage, per-creature food access
  (pickup/sense/300/600 counts and nearest food/source distance), generation-0
  founder share, and exact living/experienced/controller diet composition. The
  timeline CSV adds these columns plus interval population/birth/kill/death
  estimates; `--timeline-percentiles` adds p50/p90/p95 for key features, and
  `--features-csv` writes one row per analyzed creature with every feature and
  its cluster. The HTML report, metrics JSON (including controller counters),
  and warnings now expose the same ecology numbers, including a stale
  `world.config` patch-count warning and a genotype-enrichment caveat. Diet
  means remain over all creatures (zero-meal creatures contribute 0), so the
  new living/experienced/controller columns are the population-diet view. In
  metrics JSON, the numeric `saves[].food` count is unchanged; the typed
  inventory is `saves[].foodInventory`.
- **Evolution Demo adds a primordial campaign progression** — New Pond
  defaults to a campaign start with 24 founders in a 700-unit pond, basic
  Vision/feeding reflexes, and soft-only food. Account-wide milestone rewards
  plus a passive 1 EP/30 s trickle buy gene and mechanic unlocks in prerequisite
  order: tough/toxic food, HardDigest/ToxinResistance, senses, corpse/carrion,
  predation/defense, FoodTypeVision, enrichment, and six pond-expansion tiers.
  Organ unlocks seed up to three live innovators; pond expansions grow the active
  pond and add food sources. Sandbox mode preserves the full benchmark
  ecosystem.
- **Evolution Demo adds a heritable food-type vision organ** — the
  `FoodTypeVision` organ exposes `FoodSoft`, `FoodTough`, and `FoodToxic`
  sensor ports carrying the best proximity of each food type in sense range.
  The sensors do not encode a preference or steering rule; neural genes can
  combine them with the existing directional food sensors and movement
  actions. The organ participates in the organ mask/upkeep and is carried by
  a minority of founders; the analysis tool reports it as
  `organ.FoodTypeVision`. Corpse food counts as soft, and the general organ
  mutation operator can create it like any other organ.
- **Evolution Demo food-value vision drives digestive diet separation** — the
  `FoodTypeVision` organ now also exposes `FoodValueAhead/Left/Right`, which
  report proximity weighted by each food type's effective energy for the
  creature's gut, so tough food looks valuable to hard-digest bodies and toxic
  food to toxin-resistant bodies. Founder carriers receive a heritable
  value-following reflex scaffold that neural mutation can rewire. Tough and
  toxic food each supply 40% of new food (soft 20%) so specialists can find
  their diet. In 3,600 s three-seed testing, hard-digest carriers ate
  48.4–50.5% tough vs 31.2–32.5% for toxin-resistant carriers (unweighted
  per-carrier diet shares), while toxin-resistant carriers ate 37.7–38.3%
  toxic vs 17.5–19.9% for hard-digest carriers; populations stayed at 1,371–1,744 and the organ
  spread to 95.0–99.9% of the population by selection.
  The raw type sensors and corpse-as-soft semantics are unchanged.
- **Evolution Demo balance passes close the food-vision loop** — the general
  mutation path now validates every expressed sensor/action port against the
  content gate, so locked content cannot leak in through organ/neuron payload
  mutation, and `FoodTypeVision` plus all six of its sensor ports are part of
  the normal mutation candidates. Toxic food energy is reduced from 32 to 26
  (near tough's 25) and the spike cooldown is raised from 1.0 s to 1.5 s to
  reduce the toxin-specialist and predation skew. In 3,600 s three-seed testing,
  populations were 1,326–1,802, spike kills were 34.8–40.4% of deaths, and
  hard/toxin carrier counts were 447–545 / 781–1,114 (previously more
  toxin-skewed). Hard carriers ate 47.2–48.0% tough versus 27.6–30.2% for
  toxin carriers; toxin carriers ate 40.8–41.6% toxic versus 21.8–23.3% for
  hard carriers, preserving the diet separation.
- **Evolution Demo analysis includes per-creature diet and niche metrics** —
  each creature now persists soft, tough, toxic, and corpse meal counters.
  The `genome` analysis exposes `behavior.*Meals`, `diet.totalMeals`,
  `diet.*Share`, `diet.dominance`, and normalized `diet.entropy`, and shows
  them in the cluster behavior profile. Older v7 saves without the counters
  read as zero rather than failing; the added data is additive and does not
  change simulation behavior.
- **Release bundles for the framework and playable demo** — each release
  publishes one-download `origo-framework-<version>.zip` and `.tar.gz` bundles
  with the four framework packages and `nuget.config`, plus platform playable
  demo archives.
  Source trees are published as both `.tar.gz` and `.zip` with an
  `origo-<version>/` root; GitHub's auto-generated source archive is not used
  for this slot because its root is commit-derived and it cannot be validated
  before the tag moves.
- **`OrigoHost` implements `IDisposable`** — hosts can be owned with
  `using var host = OrigoHost.Create(options);`; the existing idempotent
  `Dispose` remains the public shutdown path.
- **Startup registry hook for persisted system-blackboard types** — `OrigoHostOptions.ConfigureStartupRegistry` and the adapter entry's `ConfigureStartupRegistry` run before `system.json` is read, so a custom type's name mapping and converter are available at startup; an unregistered type now fails with the `system.json` path and hook guidance instead of a bare type-name error. `ConfigureConverters` remains the Bootstrap-time hook for save payload types.
- **Public shutdown path** — `ISndContext.Shutdown()` stops the active progress run, runs progress/session quit hooks, and deletes the temporary `current/` directory; `OrigoHost.Dispose()`, `GodotSndManager._ExitTree` while the foreground is live, and `OrigoDefaultEntry._ExitTree` (backstop) invoke it. The operation is idempotent and later bootstrap and persistence mutations (save/load/delete/continue/level-switch) fail explicitly.
- **`ORIGOSG009` rejects types that cannot appear in generated TypedData
  accessors** — `void`, ref-like types such as `Span<T>`, static classes,
  unbound generic definitions, nullable value types such as `int?`, and
  special runtime types such as `TypedReference` now produce an explicit compile diagnostic instead of
  emitting uncompilable accessor code. The rule is tracked in
  `AnalyzerReleases.Unshipped.md` until the next formal release.
- **Iterate checkpoint saves in the Evolution Demo** — timed iteration and the
  headless benchmark runner can snapshot the pond every N simulation seconds as
  `iterate_<seconds>` save slots (`--checkpoint-interval`,
  `ORIGO_DEMO_SMOKE_CHECKPOINT_INTERVAL`, or the Advanced Settings interval).
  The snapshots use the normal save pipeline and metadata, are paused for the
  write so `evo.time` records the checkpoint mark, appear in Load Game, and let
  a long analysis run collect its own time series without external tooling; the
  headless smoke verifies every expected checkpoint.

### Changed

- **BREAKING: strategy hooks receive capability-scoped contexts** —
  `LifecycleStrategyBase`, `ObserverStrategyBase`, `ActiveStrategyBase`, and
  `ActiveStrategyJsonBase` now pass `IStrategyContext` to runtime hooks,
  `IBeforeSaveContext` to `BeforeSave`, and `IBeforeQuitContext` to
  `BeforeQuit`. Hooks keep game state, deferred scheduling, progress state
  machines (runtime hooks only), read-only content, and save-scoped archive
  reads; `BeforeSave` additionally has the save write window. Persistence and
  lifecycle orchestration stays on `ISndContext` for host/UI code: save,
  load/continue, delete, level switch/swap, `Bootstrap`/`Shutdown`, console
  submission, and static resource writes. A hook cannot request a save, load,
  switch, delete, or continue. This removes the hook-side save/load/continue/
  delete/switch/swap calls, save listing and continue-target selection,
  save-metadata registration, `Bootstrap`/`Shutdown`, console submission,
  template-map/scene-alias loading, and static resource writes. Use
  `ctx.SystemBlackboard`, `ctx.ProgressBlackboard`,
  `ctx.EnqueueBusinessDeferred`, `ctx.ProgressStateMachines`, `ctx.Content`,
  and `ctx.ArchiveFiles`. Save-scoped archive writes are limited to the
  `BeforeSave` hook window that received the context through
  `IStrategyArchiveWriteAccess` (a writable extension of the read-only
  `IStrategyArchiveReadAccess`); a view retained from an earlier save is
  rejected instead of mutating `current/` after the snapshot or during a later
  save, so a save is installed as one consistent snapshot. `BeforeSave` and
  `BeforeQuit` do not expose progress state machines; the runtime view and
  `entity.OwningSession` are also phase-checked, so mutating a progress or
  session state-machine container or machine while those phases are active
  throws; reads remain available. The restriction is phase-wide: runtime
  hooks invoked from a save/quit hook (for example a spawned entity's
  `AfterSpawn`, `AfterAdd`, or an active `Invoke`) are also rejected, and
  state-machine `OnPopBeforeQuit` hooks run under the same quit guard. Save/quit
  work must not drive game logic. Host/UI code drives
  persistence through `ISndContext.Persistence`; gameplay that needs a
  checkpoint or transition signals the host through a session/progress
  blackboard or a host-owned request queue, and the host applies it at a frame
  boundary (the Evolution Demo triggers save/load/switch from `DemoUi` and its
  headless runner). `ctx.Content` also keeps the read-only
  `ResolveMetaListFromJsonArray` and `LoadMetaListFromFile` helpers.
- **BREAKING: the kernel implementation ships inside `Origo.Core`** — the
  `Origo.Core.Kernel` package is removed; its assembly is packaged inside
  `Origo.Core`, exports no public types, and keeps no consumer compatibility
  promise. Consumers reference `Origo.Core.Contracts` and `Origo.Core`; a
  kernel type stays inaccessible to ordinary consumer compilation (CS0122), and the
  ConsoleBridge-only consumer still sees no kernel assembly (CS0246).
- **Typed data fallback dispatch no longer allocates per read** — the
  layered adapter registry caches each registered fallback chain instead of
  calling `Delegate.GetInvocationList()` on every resolution. Public
  `Blackboard.TryGet<Vector3>` reads drop from 32 bytes of allocation per read
  to zero in the steady state; registration still happens once from the
  adapter module initializers.
- **Release packages pin exact Origo dependency versions** — packed Origo
  packages now declare their `Origo.*` dependencies as exact `[x.y.z]` ranges
  instead of bare minimum versions, so a restore cannot silently combine
  packages from different Origo versions. Matching shell/kernel sets restore
  normally; non-Origo dependencies such as `GodotSharp` keep their
  minimum-version semantics.

- **Evolution Demo smoke waits for a second generation** — the smoke phase
  now keeps running for up to 30 simulation seconds when generation 1 has not
  appeared, instead of failing a valid seed at the 2 s smoke target. The
  benchmark still resets progression after the smoke.

- **Evolution Demo campaign autoplay defaults to a player model** —
  `ORIGO_DEMO_CAMPAIGN_AUTOPLAY=1` now maps to the fresh-start `planned`
  strategy instead of buying every affordable unlock on every tick from a
  smoke head start. `ORIGO_DEMO_CAMPAIGN_STRATEGY=greedy` keeps the
  buy-everything control; `ORIGO_DEMO_CAMPAIGN_FRESH=0` keeps smoke-earned
  points and milestones without buying during the smoke phase.

- **Evolution Demo charges the compiled energy budget** — body tissue, neural
  tissue, and genome complexity now cost a per-second upkeep derived from the
  compiled V4 `EnergyBudgetV4`, scaled by a new Advanced Settings "Genome
  upkeep / budget" value (0 disables it). On the 1200 s scenario this lowers
  population from 1,567 to 1,251, shortens generation time (max generation 97
  to 115), and reduces genome inflation (mean genes 61.0 to 57.5) while the
  pond stays viable.
- **Evolution Demo lineage splits measure genome divergence** — a child starts
  a new lineage when at least the configured number of genes actually differ
  from the parent; the previous criterion counted mutation attempts, which
  included no-ops and inflated the lineage-id churn.
- **Evolution Demo AI batching uses stable creature ids** — the batched
  sensor/brain update phase is derived from each creature's stable id instead of
  its snapshot list index, so deaths and spawns elsewhere in the list no longer
  shift another creature's update cadence; the ~600-creature batch bound is
  unchanged.
- **Evolution Demo skips collision scratch lists when collision is disabled** —
  the default collision-off path no longer allocates collision body/entity list
  entries every tick; enabled behaviour is unchanged.
- **Evolution Demo spike hits deal energy damage and armor reduces them** —
  a spike hit removes `SpikeDamageFraction` (default 0.5) of the target's
  maximum energy and kills the target when its energy reaches zero; corpse food
  appears only on a lethal hit. Only a lethal hit transfers
  `SpikeKillStealFraction` (default 0.5) of the target's remaining energy to the
  shooter, so repeated non-lethal hits cannot be used to farm energy. The
  `Armor` organ is now a reachable founder/mutation organ and scales incoming
  spike damage by `SpikeArmorDamageMultiplier` (default 0.4), giving prey a
  heritable defense against predation. Tough and toxic food shares are
  rebalanced to 40% each so both digestive specializations have a viable
  niche.
- **Evolution Demo digestive organs are a specialization** — a body expresses
  at most one of `HardDigest` and `ToxinResistance`: when both are active, the
  larger total gut is expressed and the other is suppressed (equal size prefers
  hard digest). Digesting both food types at full value now requires a
  specialization choice instead of accumulating two unconditional upgrades.
- **Evolution Demo mutation controls now change mutations** — the body, brain,
  and body-length rates scale the typed V4 operator groups (normalized so every
  roll selects a real operator) and overgrowth descendants get an amplified
  structural/payload mix with 3-6 mutation steps. The mutator no longer silently
  adds a body segment when the roll lands beyond the configured weights. The
  unused frameshift and founder mutation settings are removed from DemoSettings,
  Advanced Settings, and the manual; their generated configs load with the
  remaining values.
- **Evolution Demo sprint costs energy per distance** — sprint still multiplies
  distance by 1.6x but now adds a configurable fraction of the driven move cost
  (`SprintSurchargeFraction`, default 2.5), so the per-distance price of sprint
  is higher than walking instead of sprint being a free universal upgrade.
- **Evolution Demo organ loadouts and foraging become trade-offs** — every
  expressed organ type now costs `OrganUpkeepPerSecond` (default 0.06), armor
  reduces move and turn speed by `ArmorSpeedMultiplier` (default 0.9) and spike
  damage by `SpikeArmorDamageMultiplier` (default 0.4), and foraging picks the
  highest effective-energy food within the pickup radius instead of the first
  item. On a 3600 s benchmark (seed 20261101) mean organs fall from 5.75 to
  4.52, armor from 78.5% to 28.0%, rhythm from 86% to 46%, battery from 48% to
  34%, carrion sense from 40% to 21%, and spike from 86% to 77%, while
  toxin-resistance rises from 4.3% to 15.7% and sprint from 35.9% to 43.1%
  (hard digest 87.1% to 83.4%); both digestive organs stay at 0%. Final
  clustering is k=7, silhouette 0.246, bootstrap ARI 0.920 versus k=6, 0.212,
  0.835 before the change. Population settles at 1,512 from 1,902, predation
  kills rise from 34.3% to 37.5% of deaths, and mean tick cost falls from
  24.58 ms to 18.25 ms at the smaller population.
- **Evolution Demo caches static creature snapshot fields and pre-filters
  spike target queries** — snapshot capture now reads each creature's static
  phenotype fields once into a weak cache and only refreshes position, energy,
  age, and cooldowns each tick; AI reuses the cached genome and sense range.
  Spike-target grid queries are skipped when the spike output is below the
  action threshold, where the action could not fire. In a paired 3600 s run
  (same seed, back-to-back) actual wall clock falls from 900.7 s to 683.7 s,
  mean tick from 19.60 ms to 14.20 ms, the snapshot phase from 4.24 ms to
  2.63 ms, and the spike-target phase from 2.52 ms to 0.004 ms. All 11
  benchmark checkpoints and the final save are content-identical after
  excluding the wall-clock `evo.realSeconds` field; allocation is unchanged
  at about 1.1 MiB per tick and remains a separate target.
- **Evolution Demo sensor updates allocate less** — `DemoSensorContext` is now
  a readonly struct instead of a class allocated per sensor update, food and
  creature proximity queries share one grid traversal, and per-tick
  action/sensor/profiler scratch buffers stay on the stack. In paired 900 s
  runs per-tick allocation falls from 0.738 to 0.704 MiB while mean tick stays
  within noise at the same population; all benchmark saves remain identical
  after excluding the runtime counters `evo.realSeconds` and
  `game.lifetimeSeconds`. Allocation is not the current tick bottleneck, so
  CPU work in sensors/AI is the next target.
- **Evolution Demo evaluates food sensor cones in one pass** — FoodAhead,
  FoodLeft, and FoodRight now share one scan over the food list instead of
  scanning it once per cone; custom food evaluators registered through
  `DemoSensorRuntime.Register` keep the per-port fallback. In paired 900 s
  runs at equal population mean tick falls from 11.26 to 10.80 ms, p95 from
  16.01 to 14.89 ms, and the sensor phase from 2.29 to 2.12 ms. All benchmark
  saves remain identical after excluding the runtime counters `evo.realSeconds` and
  `game.lifetimeSeconds`. The action, sensor, and profiler marker
  buffers are stack-allocated.
- **Evolution Demo food-per-second control is labeled uniform-only** — the
  Advanced Settings row and manual now state that per-second spawning applies
  only when the patch count is zero; patch sources keep producing their own food.
- **BREAKING: Evolution Demo saves use genome schema v7 with compact base64
  genomes** — saves store the canonical genome bytes as prefixed base64 instead
  of the hex debugging string, shrinking a 300 s save from 9.65 MB to 8.74 MB
  and projecting 15.24 MB to 12.64 MB at 3600 s while the simulation state stays
  byte-identical. The inspector and appearance derivation keep their hex view.
  Version 7 rejects v6 saves, the analysis tool accepts only v7 and decodes
  both storage forms, and the Load Game compatibility check now compares
  against the current version constant instead of the legacy value `"2"`.
- **Per-entity recovery logs move to the Debug stream** — `SndDataManager`,
  `SndNodeManager`, and `SndStrategyManager` no longer write a recovery summary
  to Info for every spawned entity, so hosts with the default Info threshold
  stop emitting thousands of lines per minute during normal simulation. A
  headless Evolution Demo run that produced ~110k log lines per 300 simulated
  seconds now keeps them available only to Debug-level loggers.
- **Evolution Demo sensor queries return only in-range points** — the spatial
  grid used to copy every point from the covering cells (a 1,000-unit cell
  around a 120-unit sense disc), so every sensor, pickup, and spike pass
  re-filtered a large over-fetched list. Queries now keep the original
  cell-row-major order while dropping points outside the requested radius, and
  the spike query covers the beam's full hit geometry so no valid target is
  lost. On the 300 s benchmark at ~1,100 creatures, tick time dropped from
  15.5 ms to 12.3 ms and sensors from 4.4 ms to 1.2 ms, with the 300 s
  checkpoint still byte-identical (4,332 entities) to the pre-change baseline.
- **Evolution Demo reuses spike-target buffers and cached action ports** — the
  per-creature spike-target list allocation is replaced by one reused buffer,
  the spike-port flag is cached with the compiled brain, and candidates that
  cannot be reached by the beam (or any spike while the cooldown runs) are
  filtered before the action plan sees them. Together with the genome-cache
  change, the 300 s benchmark at ~1,100 creatures went from 31.0 ms and 27.1 MB
  per tick to 15.5 ms and 1.0 MB per tick, with GC0 down from 1.61 to 0.05 per
  tick and the simulation byte-identical at the 300 s checkpoint.
- **Evolution Demo reuses compiled genomes across AI updates** — the per-tick
  `CreatureGenome.TryDecode` validation that decoded and compiled the same
  genome for every AI update is removed; the compiled phenotype/brain cache now
  owns decode and compile. On the 300 s benchmark at ~1,100 creatures, tick time
  dropped from 31.0 ms to 17.8 ms and allocation from 27.1 MB to 5.5 MB per
  tick. A corrupt genome now fails fast instead of being silently replaced by a
  random founder.
- **BREAKING: `IBlackboard.TryGet<T>` is nullable-correct** — it now returns
  `(bool found, T? value)`; a found value may be null (for a registered reference
  kind, which still reports `found = true` with a null value). Consumers must
  handle the nullable result instead of assuming a found value is non-null. This
  is a pre-1.0 shell contract change approved through the shell API
  approved-break record.
- **`Origo.GodotAdapter` package metadata no longer repeats the Godot.NET.Sdk
  pin** — `Description` and `PackageTags` are version-free, so the `Sdk=`
  attribute is the single pin authority and a Godot SDK bump cannot leave stale
  nuspec metadata.
- **`DataSourceNode` floating-point reads reject non-finite values** — `As<float>`
  and `As<double>` throw on an overflowing literal instead of returning infinity, and
  `ComputeSha256Hash` rejects ill-formed UTF-16 instead of hashing replacement
  characters.
- **`SndMetaFluentBuilder` strategy-index adders reject blank indices** — matching
  the builder's other setters, so metadata cannot persist an invalid strategy index.
- **`PathUtility.NormalizeDirectoryPath` preserves plain filesystem/drive roots** —
  `/`, `\\`, and `C:\\` no longer degrade to empty or drive-relative strings.
- **Documentation entry points are now task-oriented** — the root README states
  the framework goal and routes readers to the manual instead of carrying a
  feature catalogue or a placeholder quick start. The manual index, usage
  index, capability map, and agent reference now describe current workflows;
  the runnable Evolution Demo is linked from the manual and usage index.
- **BREAKING: save and level IDs are lowercase, path-safe identifiers** — IDs must use lowercase ASCII letters, digits, `.`, `_`, and `-`, must not be dot-only, and must not end with `.`. Save/level IDs are directory names, so `Foo`/`foo` and `foo`/`foo.` alias the same directory on default Windows/macOS file systems; the previous ordinal checks could overwrite a slot, bypass active-save deletion protection, or lose a level. Legacy mixed-case or trailing-dot slots are detected and rejected with a rename instruction rather than silently merged. Rename existing IDs before upgrading.
- **Hyphenated release tags are always pre-releases** — the Release workflow
  marks any tag containing `-` as a pre-release, not only dispatches with the
  `snapshot` input, so a manually pushed snapshot cannot become Latest.
- **Console channels are all-or-nothing** — `OrigoHostOptions` now requires
  `ConsoleInput` and `ConsoleOutputChannel` together; a single channel is
  rejected during `OrigoHost.Create` rather than creating a host that can queue
  commands without processing them.
- **BREAKING: save IDs reserve the atomic-write suffixes** — a save ID ending
  in `.tmp` or `.bak` is now rejected during validation. Those names were
  accepted before, but they collided with the `save_{id}.tmp` staging and
  `save_{id}.bak` backup directories, so saving or deleting one slot could
  destroy another (including the active slot). Rename any existing suffix-named
  slot before upgrading. The default atomic-write layout is unchanged.

- **Evolution Demo**: Continue prefers the autosave; otherwise it prefers the
  non-checkpoint class — newest by exact `demo.savedUtc`, or the last
  non-checkpoint in list order when none has an exact time. Only when no
  non-checkpoint save exists does it use the checkpoint class: newest by exact
  `demo.savedUtc`, else the highest numbered legacy checkpoint (`iterate_120`
  over `iterate_60`), else the last entry in list order.
  A non-checkpoint save wins over a checkpoint even when the checkpoint has a
  newer exact time. The selected slot is set as the framework continue target
  and loaded through `RequestContinueGame`.

### Removed

- **BREAKING: `ISndContext` content members move to the content facet** —
  `Template`, `FileAccess`, and `EntryConfigPath` are no longer flat; use
  `ISndContext.Content.*`. The three removed members are recorded as approved
  replacement breaks.

- **BREAKING: `ISndContext` persistence members move to the persistence
  facet** — `Save`, `Lifecycle`, `ArchiveFileAccess`, `SaveRootPath`, and
  `InitialSaveRootPath` are no longer flat; use `ISndContext.Persistence.*`.
  The five removed members are recorded as approved replacement breaks.

- **BREAKING: `ISndContext` state members move to the state facet** —
  `Blackboard`, `StateMachines`, and `StateMachineContext` are no longer flat
  on `ISndContext`; use `ISndContext.State.*`. The three removed members are
  recorded as approved replacement breaks.

- **BREAKING: `ISndContext` runtime members move to the runtime facet** —
  `Deferred` and `ConsoleAccess` are no longer flat on `ISndContext`; use
  `ISndContext.Runtime.Deferred` / `.ConsoleAccess`. The two removed members
  are recorded as approved replacement breaks in
  `tools/ApiInventoryTool/shell-api-approved-breaks.json`.

- **BREAKING: Grid utilities and `GridPos` are removed** — the shell no
  longer exposes `GridPos`, `Astar`, `GridCoordinateSystem`, or `GridParser`.
  No sample, tool, or framework consumer used them, and no replacement
  package exists; the `grid-utility` family waiver is recorded in
  `tools/ApiInventoryTool/shell-api-waivers.json`. Consumers must carry
  their own grid types and pathfinding.

- **BREAKING: Random and noise utilities are removed** — `RandomNumberGenerator`,
  `NoiseMapGenerator`, and `PersistentRandom` are no longer part of the shell.
  No sample, tool, or framework consumer used them, and no replacement package
  exists; the `random-noise` family waiver records the no-replacement decision
  in `tools/ApiInventoryTool/shell-api-waivers.json`. Consumers carry their own
  deterministic PRNG and noise generation.

- **BREAKING: Archetype map loading is removed** — `SndArchetypeLoader` is no
  longer part of the shell. No sample, tool, or framework consumer used it, and
  no replacement package exists; the `archetype-loader` family waiver records
  the no-replacement decision. Consumers parse their own attribute maps.

- **BREAKING: `PlanExecutionStrategyBase` is removed** — the shell no longer
  provides the intent→plan→step→action strategy base. No sample, tool, or
  framework consumer used it, and no replacement package exists; the
  `plan-execution` family waiver records the no-replacement decision.
  Consumers implement their own scheduling strategy over
  `LifecycleStrategyBase`.

- **BREAKING: SND convenience extensions are removed** — `ActiveStrategyExtensions`,
  `EntityExtensions`, `EntityStrategyExtensions`, and `TryGetNumericExtensions`
  are no longer part of the shell. No sample, tool, or framework consumer used
  them; the raw access interfaces (`ISndActiveStrategyAccess`, `ISndDataAccess`,
  `ISndStrategyAccess`) remain. The `snd-extension-helpers` family waiver
  records the no-replacement decision; consumers serialize JSON, compare
  session/name, and read numeric values directly.

- **BREAKING: `ISessionManager` no longer exposes frame steps** — the public
  session contract keeps lifecycle operations; `ProcessAllSessions` and
  `KillPendingAllSessions` move to the kernel-internal
  `ISessionManagerFrameDriver`. Public hosts drive frames through
  `IOrigoFrameDriver.DriveFrame`; the two methods are recorded as approved
  replacement breaks in `tools/ApiInventoryTool/shell-api-approved-breaks.json`.
  `DriveFrame` always processes the foreground and runs the deferred/console
  steps, so it is not a drop-in for the removed standalone methods.

- **BREAKING: Evolution Demo account-wide progression profile removed** — the
  demo no longer reads or writes `user://gameplay_profile.json`, and the public
  `GameplayProfile`/`GameplayProfileCodec` API is removed. Progression and
  unlock state are box-scoped and live in the box controller/save payload.
### Fixed

- **Interrupted legacy backups report the migration error** — when the only
  remaining copy of a save was a `save_{id}.bak/` backup whose level directory
  used a legacy mixed-case or trailing-period name, loading it failed with
  "Missing required progress.json": the backup was classified incomplete, never
  promoted, and the strict read then looked for a slot that did not exist.
  Snapshot reads now classify the backup and, when the legacy name is the only
  defect, report the same actionable rename/topology migration error as a
  strict read, naming the actual backup path and every offending directory
  while leaving the backup untouched. Listing still does not expose or promote
  that backup, and a backup that is incomplete for any other reason keeps the
  generic missing-payload result. After renaming inside the backup and updating
  the topology, the next read promotes and loads it.
- **Evolution Demo foreground switches no longer retain disposed boxes** —
  switching foreground now purges boxes whose sessions were destroyed, resets
  the selected/display context, and refreshes the new foreground's saved
  settings. The box panel tolerates the transient no-foreground window instead
  of querying a disposed `SessionRun`. The demo smoke exercises a pond → meadow
  → pond switch with the box panel open.

- **camera_view reports points in the near half of the frustum** — the
  projection helper clipped NDC Z against [0, 1], but Godot's CPU camera
  projection maps near to -1 and far to +1. Perspective points closer than the
  frustum midpoint and orthogonal points in their near half were silently
  reported as not visible; the helper now uses the projection's actual [-1, 1]
  range.
- **Late persistence enqueue cannot survive shutdown** — a save or load
  request from another thread could pass its shutdown pre-check, then enqueue
  after the final queue clear and leave `pending=1`/`IsPersistenceIdle=false`
  on a terminal context. The terminal check, pending counter, and queue insert
  now share the cancel/commit gate on both direct `Shutdown()` and the
  workflow-teardown nested-shutdown path; such a request fails explicitly
  instead of leaving pending work after shutdown.
- **Scene host frame processing fails before a spawned entity is processed** —
  `ProcessAll` uses the entity count captured at frame start as its loop bound
  and detects any container add/remove, including a balanced add/remove that
  leaves the count unchanged. A strategy that spawns during processing now
  fails fast instead of letting a recursive spawner grow the loop
  indefinitely, and an entity spawned during processing is not processed in
  that frame. Both the in-memory and Godot scene hosts follow the same rule.
- **Deleting a save backing the running progress run is rejected** — changing
  the continue target to another slot left that save deletable even though it
  still backed the running progress run. Deletion now rejects the save
  currently backing the current progress run, including a slot written by a
  synthetic initial/main-menu run after it saves; the continue target remains
  protected as before.
- **Evolution Demo food sources respect corpse pending food** — food sources
  now use the current tick's food count and account for corpse/feed food
  pending in the same tick, so a source burst plus carcass release can no
  longer exceed `FoodCap` (the realistic campaign smoke caught 715/700).

- **Evolution Demo content reloads are transactional** — a valid external
  content pack replaces the live snapshot only after the handler registries
  accept the candidate snapshot. A pack that parses but uses an incompatible
  handler now restores the previous content, unlocks, resolver, and genome
  gates instead of leaving a live snapshot that throws on every death.
- **Evolution Demo rejects corrupt or out-of-range V4 genomes** — deserialization
  now bounds gene/regulation/payload lengths before allocation, converts
  truncation to a readable integrity error, rejects trailing bytes, and
  validates every payload shape, enum, synapse reference, and life-trait range.
  Malformed saves and hand-edited genomes fail at the save boundary instead of
  crashing later with OOM or `EndOfStreamException`.
- **Evolution Demo expresses only organ-backed sensors, actions, and reflexes** —
  latent sensor/action genes no longer create brain nodes or dead reflexes when
  their organ is absent, while the genes remain available for later organ
  expression. Founders and mutations also clamp life traits to the configured
  body-gene ranges, so the Advanced Settings body ranges affect new genomes
  instead of being ignored.
- **Evolution Demo enforces population and food caps across deferred work** —
  overgrowth, reproduction, innovation injection, enrichment, food sources,
  corpse pulses, manual feeding, and startup food now reserve pending slots
  before enqueueing spawns, so cap checks account for queued work across
  catch-up ticks and multi-source bursts. Loaded saves clear stale
  reservations.
- **Evolution Demo feeding, carcass timing, and inventory UI respect settings** —
  Feed drops the configured nutrient amount, ordinary deaths use the configured
  carcass interval, the unlock shop rebuilds when points/milestones change,
  and the camera re-fits after a live pond expansion.
- **Evolution Demo checkpoint and inspector correctness** — checkpoint saves
  overwrite a same-ID slot from an earlier run instead of reporting a stale
  checkpoint as verified, checkpoint metadata documents the one-tick mark
  tolerance, inspector sensors are labelled from the expressed V4 ports, decode
  failures show an explicit message instead of a random founder, and the
  incompatible-save message names the current v7 schema.
- **Evolution Demo appearance and diversity use canonical genomes** — runtime
  appearance is derived from the decoded hex genome rather than the base64
  storage string, and mixed-length Hamming distance no longer counts two absent
  positions as different.
- **Evolution Demo analysis output and provenance are consistent** — timeline
  and enrichment CSVs create their parent directories, DBSCAN/Jaccard reports
  describe their own algorithms, zero-noise DBSCAN runs still report noise, and
  the metrics JSON/HTML no longer claim the capped display rows are the complete
  enrichment set.
- **Configured main-menu level IDs are honored** — `OrigoDefaultEntry.ConfigPath`
  entry configs whose `main_menu_level` is not `main_menu` now mount the
  foreground session with the configured level ID instead of the hard-coded
  default, so level identity, topology, and saves match the authored entry.
- **Strategy-facing node access works for package consumers** —
  `GetNodeFromSnd<T>()` now resolves the node registry through the inner
  `SndEntity` that strategies receive (not only the `GodotSndEntity` wrapper),
  matching the documented strategy-node path and its `Origo.GodotAdapter`
  namespace.
- **Scheme-root paths with extra separators stay valid** — `PathUtility.NormalizeDirectoryPath("user:///")` and `PathUtility.Combine("user:///", "x")` now normalize to `user://` / `user://x` instead of the invalid `user:` / `user:/x`, matching the documented scheme-root contract.
- **Shutdown is rejected during session frame processing** — a strategy/hook that calls `ISndContext.Shutdown` from `Process`, `BeforeDead`, `OnUnmounted`, or `AfterSpawn` can no longer empty the scene host mid-iteration and throw after the terminal state was committed; the context stays live and the frame can continue. A failed shutdown also clears its nested teardown request, so a later lifecycle workflow is rejected until the retryable cleanup is finished instead of committing shutdown without deleting the incomplete `current/` area.
- **Spawn-failure rollback repeats its bounded incoming observer-binding cleanup after
  the outgoing-binding teardown** — an `OnUnmounted` hook that remounts a binding onto
  the dying entity therefore cannot persist a dangling edge; the pathological
  always-remount give-up case is documented and rejected by strict load.
- **Shutdown requests raised during workflow teardown cancel deferred work queued by
  quit hooks before the terminal state is committed**, and the retryable shutdown path
  re-cancels work enqueued by a console input's `Clear`, so post-shutdown frames and
  pending-persistence counters stay clean.
- **State-machine quit detects no-progress pops** — a quit hook that pushes a level
  and returns can no longer loop forever; the pre-hook level is force-dropped after
  the hook ran and the remaining levels still receive their quit hooks.
- **Shutdown cancels queued deferred requests** — pending business/system
  actions are discarded with their discard accounting, so `IsPersistenceIdle`
  becomes true and a post-shutdown frame no longer throws from work queued
  before shutdown.
- **Payload foreground mounts clear stale adapter-scene entities** when no
  foreground session exists, so remnants cannot join the restored session or be
  persisted as phantom entities on the next save.
- **Spawn-failure rollback cleans incoming observer bindings best-effort and
  retries a bounded number of times** when an `OnUnmounted` hook remounts a
  binding onto the dying entity.
- **Contributor display metadata is validated against the `meta.map`
  round-trip rules before any save file is written** — an invalid key or value
  fails with the contributor type in the message instead of a late encode error
  leaving a partially written `current/`.
- **Legacy mixed-case or trailing-period level directories fail with an
  actionable migration error** naming the directory and the lowercase rename,
  instead of a raw path-validation `ArgumentException` on load.
- **Spawning entities rolls back sibling observer bindings** — when a batch
  `AfterSpawn` hook throws, observer bindings that already-spawned siblings hold on
  the rolled-back entity are removed, so a later save stays loadable instead of
  being rejected by strict observer recovery.
- **Save text with unpaired UTF-16 surrogates fails fast** — JSON/`.map`/raw-text
  writers and the payload idempotency hash reject ill-formed UTF-16 instead of
  silently persisting U+FFFD and treating changed content as unchanged.
- **`Shutdown` is rejected inside an active lifecycle workflow and from `BeforeSave` or `BeforeQuit` hooks**
  — a hook can no longer tear down the progress run that the load/save/level-change
  operation owns, and the workflow's state is not partially committed.
- **Data-change notifications never reach an observer after its unmount** — a
  subscription removed earlier in the same notification pass is skipped.
- **A throwing state-machine quit hook no longer strands lower stack levels** —
  every level's quit hook runs and failures are aggregated.
- **Auto-save IDs are allocated atomically** — concurrent enqueueing cannot produce
  duplicate slot IDs.
- **Saving rejects a `SaveGamePayload.SaveId` that disagrees with the target slot**
  instead of silently writing the other slot.
- **ConsoleBridge discards an unterminated trailing input line** when a connection
  closes instead of executing a half-sent command.
- **`camera_view` does not report engine-hidden nodes as visible** — the visible
  count and listing follow `IsVisibleInTree()` for 3D and UI nodes.
- **TypedData generator reports ORIGOSG006 for unnamed registrations** — pointer and
  array registrations are rejected as invalid identifiers before kind-name collision
  checks can collapse two of them into an empty-name diagnostic.
- **`GetNativeNode`/`GetNodeFromSnd` throw for a null receiver** instead of returning
  null, matching the repository fail-fast rules.
- **Normal Godot entry exit runs foreground `BeforeQuit` hooks** — `GodotSndManager._ExitTree` shuts an active `SndContext` down before its parent entry's `_ExitTree` clears the entity collection, so the documented normal-exit hook path runs once; the out-of-contract per-entity fallback still handles a context without an active progress run.
- **Main-menu/initial runs never read a real `save_000` snapshot** — those runs use an internal synthetic working id; a level switch now resolves only from `current/`, so a user-created `save_000` cannot inject an unrelated saved level into the next boot. Real save slots retain the documented snapshot fallback.
- **Observer teardown cleans every binding when one hook throws** — multi-binding teardown and unmount loop over all bindings, aggregate failures, and release every pool reference; a later target cannot remain subscribed to a released observer.
- **Save payload hashes are collision-free across metadata/level boundaries** — `CustomMeta` keys/values and level keys are length-prefixed before hashing, so distinct maps such as `{"a=b":"c"}` and `{"a":"b=c"}` no longer share an idempotency hash.
- **Save deletion removes remnants before the visible slot** — a failed backup cleanup can no longer leave a complete backup that recovery promotes and resurrects the deleted slot.
- **State-machine restore failure releases the partially built machine** — a malformed stack no longer leaks push/pop pool references, because the new machine is registered before stack restoration and disposed by the existing catch.
- **Plan execution terminates a plan with no first step** — a `ResolveNextStep` result of null/empty now completes the intent immediately instead of leaving it active with no action that could ever finish it; a throwing `OnAfterAdd/Load/Spawn` or `Before*` hook unwires its subscriptions so a retry is clean.
- **Non-finite primitives cannot be loaded** — `Single`/`Double` converter reads reject NaN/Infinity/`1e999` before they poison the next save.
- **Blank fluent data keys fail immediately** — typed `SndMetaFluentBuilder` setters validate the key like `SetNode`, so unreachable persisted values cannot be built.
- **Cyclic `DataSourceNode` graphs fail instead of looping/overflowing** — canonical hashing and JSON encoding detect cycles; shared acyclic children remain supported.
- **`press_button` stays inside the entity subtree and `camera_view` reports visible entities correctly** — absolute/`..` NodePaths cannot press unrelated buttons, and the no-visible-node branch is reachable and counts entities independently.
- **Console input is bounded and drained fairly** — input lines have a configurable limit, the pending queue drops the oldest command at its bound, and the console executes a bounded number of commands per frame.
- **Weekly snapshots require the exact fourteen release asset names** — completeness no longer accepts an arbitrary count of unrelated assets.
- **Snapshot paths are normalized across host separator styles** — `SaveFileHandle.GetRelativePath` now normalizes `\`/`/` and scheme roots, and fails explicitly when a path is outside the save root instead of embedding an absolute path. Staged snapshots must contain the progress pair before the swap, so a broken copy cannot replace a valid slot.
- **Case-variant legacy slots cannot be overwritten or deleted** — write/delete/load/snapshot paths and level payload writes reject a directory that differs only by case, with a migration instruction.
- **A\* heuristic no longer overflows for large valid coordinates** — the heuristic is computed in `double`; a 46341-cell straight-line path no longer degenerates into a NaN-priority search.
- **Console input guards** — duplicate spawn names return a command error instead of escaping the frame loop, and an existing float key rejects NaN/Infinity/`1e400` instead of poisoning every later save.
- **System blackboard startup ordering** — custom persisted types are loaded after the startup registry hook, eliminating the host-construction failure and manual `system.json` deletion.
- **Documentation drift** — corrected the Utility index row, `IOrigoRuntime` member description, StateMachine inherited-member table, strict-read scope, `SECURITY.md` supported version, and removed evolution-marker wording from save/lifecycle docs.
- **Session teardown cannot create new sessions** — a `BeforeQuit` hook that calls `CreateBackgroundSession` now fails fast while a session is being disposed or `SessionManager.Clear` is running, preventing an orphaned session outside the cleanup snapshot and the level-conflict hole during a foreground reset.
- **Failed strict reads dispose partial node trees** — a future/corrupt save that throws after progress, state-machine, or level files were decoded no longer leaks `DataSourceNode` trees.
- **Progress `OnPushAfterLoad` hooks cannot poison the next save** — the framework reasserts the live session topology after progress-level AfterLoad hooks, so a hook write to `origo.session_topology` cannot make the next save fail in `EnsureActiveLevelInvariant`.
- **Foreground mounts validate the level before destroying the current foreground** — `LoadAndMountForeground` now lets `CreateForegroundSession` validate the target levelId before teardown; a conflict with a background session leaves the existing foreground intact.
- **Future-format no-metadata saves carry the format version marker** — while the format is v1 a no-metadata save may omit `meta.map`; once the format advances, every save writes `origo.format_version`, so a new-format save without display metadata cannot be mistaken for v1.
- **Foreground level switches no longer replay live progress state machines** —
  `OnPushAfterLoad` for progress-level stacks ran on every foreground mount,
  including a switch, so a progress machine with a fresh stack could re-run its
  load hook. The flush now happens exactly once at the end of
  `ProgressRun.LoadFromPayload`, after the payload has been deserialized and the
  initial foreground scene is mounted.
- **Background `BeforeSave` progress writes are included in full saves** —
  background sessions were serialized after the progress blackboard and
  progress state machines, so a background hook that wrote progress state was
  silently omitted from the snapshot. Background sessions now serialize first.
- **Background `BeforeSave` hooks cannot replace the framework session
  topology** — a background hook writes after the framework topology is
  computed, so its `origo.session_topology` write could abort a save or persist
  an inconsistent session set. The framework now reasserts the computed
  topology after the foreground hooks and again after all background sessions'
  hooks, and restores it when a hook fails so the next save is not poisoned.
- **Progress quit hooks run before the session is cleared** — progress
  state-machine `OnPopBeforeQuit` hooks can use `SceneAccess`, and a throwing
  hook no longer prevents the remaining machines from running; quit failures
  are aggregated.
- **Duplicate session topology keys are rejected** — a malformed topology with
  the same session key twice now fails explicitly instead of silently mounting
  a partial/ambiguous session set.
- **Save storage recovers interrupted snapshot swaps and ignores invalid slot
  directories** — when the real slot is missing after a crash between the two
  renames, a complete backup snapshot is restored on the next list or direct
  snapshot read (including `OrigoHost.RequestLoadGame`); the actual discovered
  backup name is used, so a case-variant suffix is not lost. The recovery
  enumeration is guarded so a not-yet-created save root remains the normal
  not-found state for progress/level reads, while a full payload read still
  fails fast with the missing-progress error instead of a directory-enumeration
  failure. Incomplete or
  malformed backups are left untouched and never exposed as slots, and a stray
  directory with an invalid id no longer breaks metadata listing for every
  valid save.
- **Custom save path policies are honored consistently** — enumeration now goes
  through `ISavePathPolicy.EnumerateSaveIds`, interrupted-snapshot recovery uses
  `EnumerateInterruptedSnapshots` (actual backup path), `TryGetLevelIdFromDirectory`,
  and the policy's level paths, and extra-file restore plus the idempotency side
  hash use `GetExtraDirectory`, so a custom layout can list, load, recover, prune,
  delete, and deduplicate the same files it writes.
- **Save format versions below 1 are rejected** — a missing version key already
  means the initial format (version 1); an explicit `0` or negative value is
  corrupt data and now fails the strict read instead of being treated as an old
  save.
- **Topology and payload levels must agree exactly** — a save whose topology
  misses a persisted level, or whose payload contains an unreferenced level, is
  rejected before mounting instead of silently dropping or re-keying a
  background level.
- **Archive data named `.write_in_progress` survives snapshots** — only the
  write-in-progress marker at the root of `current/` is skipped; a same-named
  file below `extra/` is copied and restored.
- **Snapshot failures are logged for adapter `IOException`s** — the snapshot
  wrapper now logs any failure before rethrowing, matching the documented
  error-reporting contract for real adapter renames.
- **Incremental diagnostics no longer replay stale source locations** — the
  generator reports diagnostics from a separate, non-cached output that always
  runs against the current compilation. A second incremental run with a
  diagnostic-producing input previously surfaced `CS8785` and dropped both the
  diagnostic and the generated source.
- **A null `SndInlineTypes` params array is reported instead of crashing** —
  `[SndInlineTypes(null)]` now reports ORIGOSG008; it previously produced a
  generator `NullReferenceException`/CS8785.
- **ORIGOSG005 reserves the generated `KindMap` class name and reports the
  actual duplicate semantics** — a type sanitizing to `KindMap` no longer emits
  CS0542, and the diagnostic/message now distinguishes same-kind deduplication
  from different-kind rejection.
- **ORIGOSG007 points at the offending attribute and no longer claims only one
  friend assembly exists** — the location is taken from the `SndInlineTypes`
  syntax, and the message/documentation refer to the actual
  `InternalsVisibleTo` allowlist.

## [0.1.0] - 2026-10-19

### Added

- **Stable custom console command registration** — `IOrigoRuntime.RegisterConsoleCommandHandler` exposes the documented tooling extension path for `IConsoleCommandHandler` implementations. Core and adapter hosts register through the same shell contract, registration fails fast when either console channel is missing, and adapter built-in handlers now use the same path.

- **Shell-only package consumer smoke** — `scripts/package-consumer-smoke.sh` packs the shell/kernel packages into a fresh local feed, restores the tracked `Origo.Core` + `Origo.GodotAdapter` consumer fixture without project references, builds with warnings as errors, rejects kernel compile-asset leakage with a CS0246 negative probe, verifies the Contracts analyzer asset and kernel runtime assembly, and starts `OrigoDefaultEntry` headlessly. The smoke runs in the normal CI Godot job and local `scripts/ci.sh`; version pins and the launch flow are documented in `docs/usage/shell-package-consumer.en.md`.
- **Shell API baseline gate** — `scripts/api-inventory.sh` builds the shell projects in Release, runs the tracked Roslyn inventory in `tools/ApiInventoryTool`, and verifies `shell-api-baseline.json`; unapproved shell API additions, removals, or signature changes fail through `scripts/ci.sh`, the normal CI matrix, and the Release workflow until the baseline is updated in the same reviewed change. Previous-package validation auto-extracts the newest formal tag's baseline when `ORIGO_PREVIOUS_API_BASELINE` is unset; setting the variable overrides the automatic extraction.
- **Matt Pocock engineering skills integration** — GitHub Issues in `51193/origo` and optional local Markdown counterparts under `.scratch/issues/` share issue numbers; five default triage states and the existing English domain-documentation route are configured in `docs/agents/`, with `AGENTS.md` retaining authority.
- **Core shell/kernel package split** — `Origo.Core.Contracts` now carries the stable consumer surface (interfaces, pure data, metadata, strategy base classes, data-source contracts, logging abstractions, and shared pure helpers), `Origo.Core.Kernel` carries the runtime/SND/save/data-source/console implementations and internal `Origo.Core.Kernel.Ports`, and `Origo.Core` is the consumer shell package. The shell host facade `OrigoHost` / `OrigoHostOptions` and the stable `IOrigoRuntime` / `ISndWorldAccess` interfaces let a consumer compile and run a Core workflow while kernel compile assets stay out of the consumer restore graph.
- **Save slot deletion** — `ISndSaveOperations.DeleteSave` and `ISaveStorageService.DeleteSave` remove an inactive save snapshot together with any interrupted-snapshot `.tmp`/`.bak` remnants; the active save, the continue target, and running or pending persistence workflows are rejected.
- **Persistence console commands** — a Core `SndContext` registers `list_saves`, `save`, `load`, `delete_save`, and `switch_level` handlers on the runtime console. `save`/`load`/`switch_level` queue through the existing frame-driven `ISndSaveOperations` path; `list_saves` prints display metadata; `delete_save` completes synchronously after its safety guards pass.
- **Persistence workflow observability** — `ISndDeferredActions.IsPersistenceIdle` reports whether any save/load/level-switch/bootstrap request is pending or executing, and `ISndLifecycleOperations.IsBootstrapCompleted` reports whether the bootstrap main-menu entry load mounted successfully.

- **Weekly snapshot build workflow** — the Monday 02:30 UTC scheduled run publishes a `-nightly.YYYYMMDD` build only when the week that just ended ([previous Monday 00:00, current Monday 00:00) UTC) contains new commits, ignoring its own version-bump commits so idle weeks publish nothing; manual dispatch additionally covers the current partial week, and only `main` can run it. A publish derives the base version from `<Version>` (so `0.0.10` to `0.0.11` moves tag, package version, and assembly metadata together), bumps `<Version>` plus `AssemblyVersion` / `FileVersion` to that base, commits all three stamps to `main`, tags that commit as `v<base>-nightly.YYYYMMDD`, and then starts the Release workflow explicitly with `gh workflow run release.yml -f tag=<tag>`: a tag pushed with `GITHUB_TOKEN` does not fire the `push` trigger and `workflow_dispatch` is the documented exception, so the formal pipeline is reused without storing a personal access token. Automatic snapshots are published as pre-releases (the weekly job asks for one), so a snapshot never takes over as the repository's Latest release, while a hand-pushed tag keeps the release state chosen on GitHub.
- **Local agent work buffer (`_origo_local/`)** — scans, reviews, and design sessions can record structured findings and handoff state in a git-ignored single-book buffer under `_origo_local/`; implementation sessions claim the book and may close it only after the full development loop (source, tests, `scripts/ci.sh`, post-commit commit lint, changelog, docs sync) is complete. The entry summary is in `AGENTS.md` and the full tracked protocol in `docs/META.*`; the repository root `.gitignore` keeps the buffer out of version control.
- **`OrigoDefaultEntry.ConfigureStrategies` hook** — derived Godot entries can register strategies manually before `SndContext.Bootstrap` freezes the ordering registry, covering `AutoDiscoverStrategies = false` and strategies that auto-discovery cannot reach.
- **Layered development checks and work identity validation** — branch/worktree names identify the work type, creator, creation date, and purpose; `scripts/check.sh` provides explicit `plan`, `quick`, `affected`, and `full` levels without weakening the final full CI gate.

### Changed

- **BREAKING: duplicate shell runtime paths are removed** — `IOrigoRuntime` no longer exposes `SystemBlackboard`; use `ISndContext.Blackboard.SystemBlackboard`. `ISndWorldAccess` no longer exposes `ResolveMetaListFromJsonArray`; use `ISndContext.Template.ResolveMetaListFromJsonArray`. The kernel runtime keeps the single underlying implementation for both capabilities.

- **Previous shell API validation is automatic and additive in 0.1.x** — `scripts/api-inventory.sh` now auto-extracts the newest formal release tag's `shell-api-baseline.json` when `ORIGO_PREVIOUS_API_BASELINE` is not set, excluding the tag on the current commit. The previous-package compare allows backward-compatible additions while rejecting removals and signature changes; behavior breaks and removals remain targeted at 0.2.0.

- **Shell API baseline gate covers `Origo.ConsoleBridge`** — the tracked Roslyn inventory now includes the ConsoleBridge shell assembly, so public additions, removals, and signature changes on `ConsoleBridgeServer` or `ConsoleBridgeOptions` fail CI until the baseline is reviewed and updated in the same change. `Origo.ConsoleBridge` package consumption and loopback behavior remain covered by the package-consumer smoke.

- **Release pipeline ships the five-package shell/kernel set with compatibility gates** — the Release workflow now packs `Origo.Core.Contracts`, `Origo.Core.Kernel`, `Origo.Core`, `Origo.GodotAdapter`, and `Origo.ConsoleBridge`, runs script/workflow lint, the shell API baseline, behavior/save contract suite, benchmarks, Godot integration, and shell-only package consumer smoke, then validates exact versions, shell/kernel pairing, dependency direction, analyzer assets, and kernel isolation with `scripts/validate-release-packages.sh`. `AGENTS.md`, `docs/META.en.md`, `docs/release-process.en.md`, and the root installation guidance record the bounded 0.1.x shell exception and the artifact set.
- **BREAKING: Core implementation moved behind the shell/kernel boundary** — concrete runtime, SND, persistence/storage, data-source codec/factory, console routing, and state-machine implementation types now compile into `Origo.Core.Kernel` instead of `Origo.Core`. Consumers that referenced concrete `OrigoRuntime`, `SndWorld`, `SndContext`, `SndContextParameters`, or `SndEntity` must migrate to `IOrigoRuntime`, `ISndWorldAccess`, `ISndContext`, and the other Contracts interfaces; `OrigoHost` is the supported shell creation path.
- **BREAKING: Godot adapter bootstrap uses the Core kernel port and a stable runtime surface** — `OrigoAutoHost` now creates its runtime, system blackboard, console channels, observer topology, and SND context through `Origo.Core.Kernel.Ports.AdapterHostKernelPort`; its public `Runtime` is `IOrigoRuntime`, `SndManager` is implementation-internal, `OrigoDefaultEntry.ConfigureStrategies` receives `ISndWorldAccess`, and `CommandHandlerBase` holds `IOrigoRuntime`. Adapter code that referenced concrete kernel types through the entry classes must switch to those stable interfaces.
- **BREAKING: shared stable types moved to `Origo.Core.Contracts`** — strategy base classes and attributes, `GridPos`, `Blackboard`, `Logger<T>`, `LogMessageBuilder`, `NullLogger`, `TypeStringMapping`, `DataSourceConverterRegistry`, and `PathUtility` now live in the Contracts assembly. Source namespaces are unchanged, but compiled assembly identities changed and old binaries must be recompiled.
- **BREAKING: Godot adapter bridge and manager types are internal** — `GodotSndManager` and `GodotSndEntity` (including their Godot-generated nested signal types) are implementation details of the single `Origo.GodotAdapter` shell package. The supported entry surface remains `OrigoAutoHost`, `OrigoDefaultEntry`, `SndEntityNodeExtensions`, and the other documented adapter shell types; consumers that referenced the manager or entity classes directly must use those entries and the stable Core contracts.
- **Core shell/kernel and ConsoleBridge dependency direction** — `Origo.Core` references Kernel with `PrivateAssets="compile"` so restore supplies kernel runtime assets without kernel compile assets. `Origo.ConsoleBridge` references `Origo.Core.Contracts` directly, so a bridge-only consumer receives the console/logging contracts without Core shell, Kernel runtime, or Godot assets; `Origo.GodotAdapter` keeps private kernel compile access behind its single shell package.
- **Release workflow syncs version stamps from the tag and writes the release commit back to `main` and the tag** — a `v*` tag push now rewrites `Directory.Build.props` so `<Version>` equals the tag version and `AssemblyVersion` / `FileVersion` use its four-part numeric form, creates a `chore(release)` commit when anything changed, and runs validation, tests, benchmarks, and packing on that commit. Only after all of them succeed does the workflow issue one atomic push that fast-forwards `main` and moves the tag to the release commit, with lease checks on both refs, before creating the GitHub Release; validation or packing failures leave every ref untouched. The write-back requires the tag to be created on the current main tip and fails if `main` or the tag moved. The later formal-metadata checks (`CHANGELOG` version block, empty `[Unreleased]`, analyzer release tracking, and `docs/README.en.md` version stamps) still require a properly prepared tag.

- **BREAKING: persistence contracts expose workflow state and slot deletion** — `ISndDeferredActions` adds `IsPersistenceIdle`, `ISndLifecycleOperations` adds `IsBootstrapCompleted`, `ISndSaveOperations` adds `DeleteSave`, and `ISaveStorageService` adds `DeleteSave`. External implementations of these public interfaces must provide the new members. The new state members are observation-only and do not add a flush/execute bypass.

- **BREAKING: lifecycle strategies use `Before` / `After` ordering constraints** — `StrategyIndexAttribute.Priority` and `DefaultPriority` are removed. Startup registration validates all references and cycles, then freezes the complete graph. Entities project that order onto mounted strategies, retaining transitive relationships; unconstrained topological candidates use index Ordinal order. Process and batch lifecycle hooks follow the same direction.

- **Agent instruction system slimmed and corrected** — `AGENTS.md` is now a compact every-turn gate/router (234 lines, within the 16 KB budget) instead of a 741-line manual. Release/Changelog rules live in `docs/release-process.en.md`, red-first regression details in `docs/Origo.Core.Tests/META-TEST.en.md`, and `_origo_local/` is documented as a single-book buffer whose root README holds status. The development loop commits before the post-commit `scripts/ci.sh` and `scripts/lint-commits.sh`; the pre-tag checklist covers `verify-release.sh`, analyzer release tracking, and docs version stamps; any `.cs` add/rename/delete requires the corresponding mirror README file-list update whether it is part of the documented module surface. Added `scripts/validate-agent-docs.py` and an `origin/main` fallback in `scripts/lint-commits.sh`; the language directive follows the user's current language.
- **`GodotPackedSceneNodeFactory` validates its inputs up front** — the constructor now rejects a null parent, and `Create` rejects null or blank logical names in addition to Godot-prohibited node-name characters, all before loading or instantiating anything; framework validation can no longer drift from engine rules.
- **`StackStateMachine.Push` now rolls back when the push hook throws** — the stack value is pushed only as part of the hook dispatch attempt; if `OnPushRuntime` throws, the value is removed and the exception propagates, leaving the stack unchanged.
- **`SndMetaFluentBuilder.SetNode` rejects blank node names and resource IDs** — null or whitespace keys/values now fail at the fluent call site instead of being accepted into metadata and failing later during entity recovery or node lookup.
- **Benchmark regression gate retries once on a failed throughput comparison** — on the baseline machine, a throughput comparison failure now re-runs the full benchmark suite once, and only a throughput regression that fails both attempts is reported. Allocation gates fail immediately because this suite's allocation counts are deterministic.
- **BREAKING: `Blackboard.SetValue` rejects null for unregistered reference types** — a null reference of an unregistered CLR type cannot be recovered from `TypedData` (it degrades to `object`), so it now fails fast with `ArgumentNullException` instead of being stored as an unfindable entry. Null values for registered reference kinds such as `string` remain supported.
- **BREAKING: invalid save-meta contributor output now fails the save** — a contributor returning a null dictionary, a blank key, or a null value causes `RequestSaveGame` to throw `InvalidOperationException` with contributor context instead of silently dropping metadata, matching the interface contract and fail-fast policy.
- **BREAKING: save payload node trees are released deterministically** — framework load/mount and write/snapshot paths now dispose the `DataSourceNode` trees of `SaveGamePayload`/`LevelPayload` (and progress-only snapshots) as soon as they are no longer needed instead of relying on GC. Public `ISaveStorageService` read methods return caller-owned trees, and write implementations must consume their node trees during the call; implementations that retained the trees for later reads must be adapted.
- **Dependabot-authored commits are exempt from commit-message lint** — Dependabot supports only a commit-message prefix, not a custom message template, and its generated body lines exceed 72 characters. `.github/dependabot.yml` sets the `chore(deps)` prefix for every ecosystem, and `scripts/lint-commits.sh` skips Dependabot-authored commits so dependency PRs pass CI as proposed; human-authored commits keep the full subject and body gate.
- **Commit-message lint runs before local pushes** — the tracked `.githooks/pre-push` hook checks every pushed branch range with `scripts/lint-commits.sh` after one-time `core.hooksPath` setup, and the redundant GitHub Actions commit-lint workflow is removed so invalid messages fail before upload instead of after remote CI starts.

- **Superseded CI runs are cancelled per ref** — the CI workflow now uses a
  workflow-level concurrency group, so a newer run for the same ref cancels the
  older one. The release and weekly workflows keep their own non-cancelling
  groups.

- **The build fails on unused private members** — `Directory.Build.props` enables
  `EnforceCodeStyleInBuild` and `.editorconfig` raises `IDE0051` / `IDE0052` to
  errors, so an unused or unread private member now fails `dotnet build`, the
  `scripts/format.sh` analyzer pass, and CI instead of passing silently.

- **Release workflow guard and version-stamp helper** — the release and weekly
  workflows now share `scripts/write-version-stamp.py` instead of duplicating
  the rewrite, and the release-workflow guard rejects dynamic `uses:`
  references, actions outside the release job's reviewed allowlist, and any
  release creation in a run step (read-only `/releases` calls need an explicit
  `# guard: read-only` line immediately above); the version-stamp step must
  call the shared helper with the resolved tag. The guard is a run-text
  tripwire: scripts, tag trees, `env`/`with` values, and dynamically
  constructed commands are outside its reach.

- **Package consumer smoke delegates its package assertions to the release validator** —
  `scripts/package-consumer-smoke.sh` no longer queries the packed archive
  itself: the five-package set, analyzer asset, and Godot SDK pin are asserted
  by `scripts/validate-release-packages.sh`, which the smoke runs against the
  same feed, so the smoke no longer needs `unzip` for its own checks. Its
  self-test now pins physical-path resolution and first-file lookup only.

### Removed

- **BREAKING: DocSyncTool and its synchronization contract** — removed the obsolete documentation generator, validator, revision metadata, generated navigation hubs, bilingual Chinese content, CI/release gates, and dedicated tests. Documentation is now maintained as English Markdown alongside the source tree.

- **BREAKING: `Origo.sln` x64/x86 solution platforms** — the solution declares
  only the Any CPU configurations; no script, workflow, or project selected
  those platforms. Build with `dotnet build Origo.sln` and drop
  `-p:Platform=x64` / `-p:Platform=x86`, which now fail with MSB4126 instead of
  resolving to Any CPU.

### Fixed

- **Shell package consumer smoke is pipefail-safe and macOS path-safe** — `scripts/package-consumer-smoke.sh` resolves the run-owned NuGet cache to its physical path before comparing it with `project.assets.json` and uses pipe-free checks for its file-presence and early-exit queries, so the macOS `/var` temp-path alias no longer turns a valid isolated restore into a failure. `scripts/test-package-consumer-smoke-lib.sh` runs from `scripts/lint-scripts.sh` to pin physical-path resolution and first-file lookup behavior.

- **Release API baseline comparison excludes the release being validated** — `scripts/find-previous-api-baseline.sh` now skips the release tag passed through `ORIGO_CURRENT_RELEASE_TAG` by the Release workflow, so a version-sync commit created after the tag cannot make the current release its own previous baseline. The helper fixture and release-workflow guard cover the case.

- **Core shell host preserves continue state across restarts** — `OrigoHost` with a supplied `FileSystem` now persists the system blackboard at `<SaveRootPath>/system.json` and reloads it during host construction. Recreating a Core host over the same save root keeps the active/continue save target, so `HasContinueData()` and `RequestContinueGame()` behave consistently with the Godot adapter host.

- **Shell API baseline records modifiers, init accessors, extension `this`, and real enum/struct kinds** — `ApiInventoryTool` now resolves `System.Runtime` so SDK-built shell assemblies no longer report enums/structs as `Class`; it records C# type modifiers, `init` versus `set` accessors, extension-method `this` parameters, and recurses array/pointer elements, indexer parameters, and method generic constraints when rejecting kernel references. The tracked `shell-api-baseline.json` was regenerated to the corrected shape.

- **Dispatched release runs create the GitHub Release for the resolved tag** — `workflow_dispatch` runs execute from `main`, where `github.ref_name` is the branch, not the requested tag; the release action now receives the workflow's resolved tag explicitly instead of failing after all packages were built. The snapshot pre-release condition now tests its Boolean input directly instead of comparing it with the string `'true'`, so weekly snapshots are marked as pre-releases. `scripts/lint-scripts.sh` runs `scripts/validate-release-workflow.py` to keep both invariants in local and CI lint.

- **Shell-only package consumer smoke uses an isolated NuGet cache** — the smoke restored through the ambient global packages folder, so an Origo package with the same id/version from an earlier build could satisfy restore and make the run validate stale artifacts or fail against the fresh local feed. Consumer restore/build now uses a temporary `NUGET_PACKAGES` directory owned by the script, asserts that `project.assets.json` points at it, and removes it with the temporary work directory; `docs/usage/shell-package-consumer.en.md` records the isolation.

- **Formal release metadata verification checks the version stamps** — `scripts/verify-release.sh` now fails when `Directory.Build.props` `<Version>` differs from `TAG_VERSION`, or when `AssemblyVersion` / `FileVersion` are not the four-part numeric form of that version. The pre-tag checklist therefore catches a stale or hand-edited version stamp before the tag is created; snapshot releases continue to skip formal metadata checks. `scripts/test-verify-release.sh` runs from `scripts/lint-scripts.sh` to pin the pass, mismatch, and snapshot-skip behavior.

- **Malformed save payloads with a null `Levels` map fail fast** — `ProgressRun.LoadFromPayload` now validates the payload's level map before deserializing progress or mounting sessions. A custom `ISaveStorageService` implementation returning a payload with `Levels == null` receives an `InvalidOperationException` instead of a `NullReferenceException` after partial progress deserialization, and no partially mounted session is left behind.

- **`WriteObject` releases converter-created nodes deterministically** — `ISndFileAccess.WriteObject` and `ISndArchiveFileAccess.WriteObject` now dispose the `DataSourceNode` returned by the registered converter after the write completes, including when the gateway throws, instead of leaving the tree for GC.

- **Duplicate strategy indices in entity metadata now fail recovery** — a duplicated lifecycle index mounted the same pooled instance twice, running its `Process` twice per frame; a duplicated active index overwrote the dictionary entry and leaked one pool reference. Entity and active recovery now reject duplicate indices before acquiring or releasing anything, matching the public mount contract and the strict save-read policy.

- **`ConsoleBridgeServer.Dispose` no longer abandons a connection accepted while disposal races the accept loop** — disposal now cancels active reads, wakes the pending accept with a loopback connection, joins the accept loop, and only then closes the listener. Previously an aborted accept could discard a connection that had already completed at the OS level, leaving the client's blocked read hanging (observed as a Windows CI `TimeoutException` in the agent-disposal test).
- **`OrigoAutoHost` runtime metadata now reports the repository version** — the version logged as `OrigoMeta.Version` previously used the four-part assembly version (`0.0.9.0`); it now uses the assembly informational version (`0.0.9`, or the full `-nightly` suffix), matching `Directory.Build.props` and the release tag.
- **A failed lifecycle workflow no longer leaves the disposed `ProgressRun` reachable as active** — when disposing the previous progress run throws (for example a state-machine quit hook), `SndContext` now clears the progress-run reference as part of the same cleanup block, so the next save/load request fails with the documented “no active ProgressRun” contract instead of operating on a disposed instance.
- **`TypedData` generated accessors now expose their XML summaries to IntelliSense** — the source generator emitted `[MethodImpl]` before the `/// <summary>` block, so the compiler did not associate the comments with the generated public members. Doc comments are now emitted before attributes, making `TryGetXxx` and conversion operators show their English summaries in the IDE.
- **`TypedData` generated source is line-ending deterministic** — the source generator no longer emits CRLF on Windows via `StringBuilder.AppendLine`; generated Home and Adapter sources now always use LF, so identical input produces identical generated text on every build host.

- **Generated `TypedData.TryGetString` now declares `out string?`** — null is a legal stored value for the registered string kind (the kind is preserved while the reference is null), so the previous non-nullable `out string` annotation hid that result from consumers and contradicted the handwritten API reference.
- **`RandomNumberGenerator` sequence restored to canonical XorShift128+** — the stateless refactor rotated the wrong state half and mixed the wrong operand, so seeded sequences no longer matched the documented algorithm. The canonical transition is restored and pinned by reference-vector regression tests.
- **`entity_set_data` preserves an existing `Int64` key** — a key previously inferred as `long` can now be updated by a subsequent command instead of failing with “Cannot parse as Int64”.
- **Blank observer-binding targets fail metadata writes** — `StrategyMetaDataConverter` now rejects blank targets instead of silently dropping the binding, matching the strict read path.
- **`SessionRun.Dispose` commits its disposed state when host cleanup throws** — a throwing `RemoveAllEntities` no longer leaves the run permanently stuck between `_disposing` and `_disposed`; subsequent access fails with `ObjectDisposedException` as documented.
- **`SndArchetypeLoader.TryLoad` disposes its source node** — the `DataSourceNode` returned by `ISndFileAccess.ReadFile` is now released after its attributes are copied.
- **Godot package consumer smoke on macOS** — cached `.app` binaries are discovered below the bundle root, the headless test preserves the caller's NuGet cache when redirecting `HOME`, and temporary consumer projects are restored and built from their own directory so generated C# script paths remain valid `res://` paths.

- **The SDK bootstrap detects and repairs a stale repository-local SDK** —
  `scripts/dotnet-env.sh` now selects the same root order as
  `scripts/install-dotnet.sh` (and falls back to the dotnet on PATH when no
  root is installed) and validates the selected SDK against `global.json`
  before exporting anything, failing with the required version, the selected
  path, the installed SDKs, and the repair command instead of letting the host
  suggest an edit to `global.json`. A repository-local SDK that no longer satisfies the pin
  now fails every gate script with that message instead of a raw SDK-resolution
  error. `scripts/install-dotnet.sh` installs into that same root (an explicit
  `DOTNET_INSTALL_DIR`, then an existing repository-local `.dotnet/`, then
  `$HOME/.dotnet`), refreshes rather than abandons a stale local SDK, checks for
  `curl`, and verifies the installed SDK before reporting success; the root
  `./dotnet` wrapper applies the same selection. `scripts/test-dotnet-env.sh`
  pins the stale, satisfying, system-fallback, installer-target, and wrapper
  cases and runs from `scripts/lint-scripts.sh`.

- **The Godot download reports a missing `unzip` before downloading** —
  `scripts/download-godot.sh` checks the extraction dependency up front, so a
  cold engine cache without `unzip` fails with that message instead of a bare
  "command not found" inside the extraction.
  `scripts/test-download-godot-deps.sh` pins the cold-cache failure, that the
  check precedes the download, and the warm cache path, and runs from
  `scripts/lint-scripts.sh`.

- **Fork pull requests pass the branch-identity check** — `scripts/lint-scripts.sh`
  validated the source branch name of every pull request, so a fork branch such
  as `fix-typo` failed CI even though its name is outside the repository
  owners' control. The CI job now marks fork pull requests, and
  `scripts/work-identity.sh validate` skips the naming rule for them while
  same-repository pull request branches stay validated.

- **`ORIGOSG008` for null `SndInlineTypes` elements** — a null placeholder in
  the attribute now fails the build with an actionable error instead of
  silently renumbering the types after it; the rule ships with 0.1.0.

- **Auto-save ids and alias maps stay unambiguous** — repeated
  `RequestSaveGameAuto` calls within one millisecond now receive distinct ids; a
  null value in a scene or template alias map throws with the offending key
  instead of silently becoming an empty string; and the key collections returned
  by the blackboard, node, and strategy lookups are snapshots, so enumerating
  them cannot break when the underlying collection mutates.

## [0.0.9] - 2026-09-03

### Added

- **`OrigoDefaultEntry.Context`** — the default Godot entry now exposes the
  created `ISndContext` after `_Ready`, so presentation/game code can query
  saves, continue availability, lifecycle entry points, templates, and
  blackboards without routing every read through an entity active strategy.
- **`ISndSaveOperations.ListSavesWithMetaData()`** — save-selection UI can
  now list save slots together with their `meta.map` display metadata through
  the public save companion; framework-reserved `origo.*` keys are stripped.
- **`SndMetaFluentBuilder` recoverable defaults** — builders created with a
  name now emit empty `NodeMetaData` and `StrategyMetaData` sections, so
  their output is directly usable by `ISessionRun.Spawn` and scene recovery.
- **`SndMetaFluentBuilder.AddObserverBinding(target, observerIndices)`** —
  fluent observer-topology construction that generates the framework's
  `{ "target": ["observer.index"] }` serialization shape; same-target calls
  merge and duplicate indices fail fast.
- **`ISndSceneReadAccess`** — public read-only scene view (`GetEntities` / `FindByName`) for state-machine hooks and save-meta contributors, decoupled from internal scene orchestration.
- **Complete English documentation** — 129 English `.en.md` files alongside existing Chinese `.zh.md` files.
- **`camera_view` console command** — displays screen coordinates and depth of Godot entity nodes visible through the active `Camera3D`.
- **`ILogger<TCategory>`** — generic logging interface that auto-derives the log tag from the category type name.
- **`SndContextParameters.InitialLevelId`** — configurable initial save level ID (defaults to `"default"`).

- **`ActiveStrategyJsonBase<TInput>`** — active strategy base class that owns the JSON
  serialization contract: input strings are deserialized to `TInput` and `Execute` results
  are serialized back, so subclasses implement strongly-typed logic with plain object
  returns. Use `ActiveStrategyResults.Ok()` / `Err(message)` for the conventional
  success/error markers.
- **`ISndDataAccess.TryGetData<T>(string, out T?)`** — out-parameter variant of the
  tuple-returning `TryGetData`, enabling the idiomatic `if (TryGetData("hp", out var hp))`
  pattern without nullable propagation traps.
- **`EntityExtensions.IsSameEntityAs`** — reliable entity identity comparison across
  inner/wrapper references (name + owning session), where `ReferenceEquals` is unreliable.
- **Levels-based entry config** — `RequestLoadMainMenuEntrySave` now resolves the main-menu
  level's `snd_scene` from a levels-structured `entry.json`
  (`{ "levels": { "<id>": { "snd_scene": "..." } }, "main_menu_level": "<id>" }`).
- **`InvokeStrategy<TInput, TOutput>` bare-string tolerance** — string results that are
  not valid JSON are returned as-is when the expected output type is `string`, instead of
  throwing opaque `JsonException`s at the call site.
- **Source generator diagnostic `ORIGOSG005`** — reports kind-name collisions (same-named
  types from different namespaces, or generic instantiations whose sanitized names collapse
  to one identifier) as build errors instead of emitting uncompilable code.
- **Source generator diagnostic `ORIGOSG007`** — a non-home assembly that declares
  `SndInlineTypes` adapter registrations without being in Origo.Core's
  `InternalsVisibleTo` whitelist now gets one actionable build error instead of
  generated code that fails with CS0122/CS0117. Only Origo.GodotAdapter is
  currently whitelisted for adapter-mode generation.
- **`ConsoleBridgeOptions.OutputSendTimeoutMs`** — bounded send timeout (default 100ms)
  for console output writes: a client that stops reading is detached (and the undelivered
  lines stay buffered for the next connection) instead of stalling the game frame thread.
- **Local SDK bootstrap tooling** — `scripts/install-dotnet.sh` installs the exact SDK required by `global.json` into the default install root (or a repository-local fallback), repository scripts source `scripts/dotnet-env.sh`, and the tracked root `./dotnet` wrapper runs the local SDK without caller-side `PATH`/`DOTNET_ROOT` exports.
- **NuGet packages embed the repository README** — Origo.Core, Origo.GodotAdapter, and Origo.ConsoleBridge now include the README in the generated `.nupkg`.

### Changed

- **BREAKING: `ISndSaveOperations` gains `ListSavesWithMetaData()`** — external
  implementations of the save companion must implement the new metadata
  listing member.
- **`SndMetaFluentBuilder.Build()` behavior clarified** — name-constructed
  builders now always produce complete recoverable metadata; `From(existing)`
  preserves the original metadata so corrupted templates still fail strict
  recovery.
- **`DataSourceNode.CreateNumber` validates number literals at construction** — the string overload now accepts only valid JSON number literals and rejects malformed literals (`"abc"`, `" 42"`, `"NaN"`, ...) with `ArgumentException`; the `float`/`double` overloads reject NaN and infinity with `ArgumentOutOfRangeException`. Invalid values previously reached the JSON writer (or produced non-portable JSON) instead of failing at the API boundary.
- **PR commit lint enforces the 72-character body-line rule** — `scripts/lint-commits.sh` now rejects commit body lines longer than 72 characters, matching `docs/META` instead of enforcing only the subject rules.
- **Documentation drift corrections** — capability counts in the top-level manual now match the actual Core (32) and GodotAdapter (7) test-doc indexes; `agent-reference` includes the `TryGetData<T>(string, out T?)` overload; manual examples use language-suffixed paths; TestSupport documents the test-side frame-flush driver; the active-strategy JSON error protocol is explicit.
- **DocSyncTool derives `docsync-revision` from git history** — `generate` now plans revision headers automatically from content-changing commits since the last generated snapshot, catches stale translations up to the peer revision, and records content hashes in `.sync-status.json` as an idempotent planning anchor. Doc authors no longer bump revision numbers by hand; CI fetches full history so multi-commit pushes are counted commit-by-commit even though GitHub Actions runs only the final commit.
- **BREAKING: `OrigoAutoInitializer` and `SndWorld.LoadSceneAliases` / `LoadTemplates` are now `internal`** — strategy auto-discovery, JSON-array spawning, and alias/template map loading are reachable only through the `ISndContext.Bootstrap` orchestration (and its `SndContextParameters`); game-side strategy registration remains available through `SndWorld.RegisterStrategy`.
- **BREAKING: `ISndTemplateAccess` now exposes the complete template-entity path** — in addition to `CloneTemplate`, it provides `ResolveMetaListFromJsonArray`, `LoadMetaListFromFile` (JSON array files with `templateKey`/`sndName` shorthand), and runtime `LoadTemplates` / `LoadSceneAliases` map reloads. External implementations of `ISndTemplateAccess` must implement the new members; business code no longer needs `OrigoAutoInitializer.LoadAndSpawnFromFile` or raw `SndWorld` access to load/spawn template entities.

- **BREAKING: BeforeSave hooks cannot create or destroy sessions** — `ISessionManager.CreateBackgroundSession` and `DestroySession` throw `InvalidOperationException` while BeforeSave hooks run. The save coordinator snapshots the session topology and session set before invoking the hooks, so such mutations would otherwise serialize an incomplete or inconsistent save.

- **BREAKING: `ISaveStorageService.RestoreExtraFilesFromSnapshot(ISaveStorageService, string)`** —
  cross-storage-root extra/ restore: the destination storage service can restore archive
  files from a snapshot owned by an explicitly named source storage service (used when an
  initial save under `res://` is loaded into the writable runtime save root). External
  implementations must implement the new member. The default implementation supports only
  a default source; custom source/destination pairs must be implemented together, and an
  unsupported pair throws explicitly instead of silently copying from the wrong root.

- **BREAKING: console processing is sealed behind the frame driver** — `ISndConsoleAccess.ProcessConsolePending()` is removed and `OrigoConsole.ProcessPending()` is now `internal`. Business code can submit commands and subscribe to output, but command execution now happens only through `IOrigoFrameDriver.DriveFrame(delta)` in the fixed frame order.
- **BREAKING: entity names are now enforced as unique within a session** — `SndEntityFactory` (runtime spawn) and `SndSceneSerializer` (load recovery) reject duplicate names before any host mutation, both against existing scene entities and within a batch. Callers relying on duplicate names being tolerated now receive `InvalidOperationException` at spawn/load time.
- **BREAKING: `DataSourceNode.Keys` / `Count` / `Elements` are shape-strict** — accessing `Keys` on a non-Map node or `Count`/`Elements` on a non-Array node now throws `InvalidOperationException` instead of silently returning an empty collection. This also makes all primitive-array converters reject null/scalar/object root nodes instead of deserializing corrupt save data as an empty array.
- **BREAKING: `.map` encoding rejects keys and child kinds that cannot round-trip** — keys that are empty, contain a leading/trailing whitespace, start with `#`, or contain `:`/line breaks now throw; Number/Bool children are rejected because the string-only `.map` format would silently lose their type on decode.
- **`ConsoleOutputChannel` aggregates every failed listener** — when multiple subscribers throw during `Publish`, the thrown `AggregateException` now contains every failure; the single-failure behavior remains a direct rethrow of that exception.
- **BREAKING: scene orchestration interfaces are now `internal`** — `ISndSceneHost`, `ISndSceneAccess`, `ISndContextAttachableSceneHost`, `IOwningSessionBindable`, `SndEntityFactory`, and the `OrigoRuntime` constructor are no longer public. Business code can no longer cast `GodotSndManager` to a scene-host interface and bypass spawn/load/kill orchestration; scene queries go through the public `ISndSceneReadAccess`. Adapter/test assemblies retain access via `InternalsVisibleTo`.
- **PR commit messages are now machine-linted** — `scripts/lint-commits.sh` and the
  `commit-lint` workflow enforce Conventional Commits, the 72-character subject limit,
  and the no-trailing-period rule on pull requests.
- **BREAKING: deferred-frame flushing is no longer a business-visible API** —
  `ISndDeferredActions.FlushDeferredActionsForCurrentFrame` is removed, and
  `OrigoRuntime.EnqueueBusinessDeferred` / `EnqueueSystemDeferred` /
  `FlushEndOfFrameDeferred` / `ResetConsoleState` are now `internal`. The only
  frame-boundary path is `IOrigoFrameDriver.DriveFrame(delta)`; tests reach the
  internal pipeline via `InternalsVisibleTo`.
- **`EnsureStrategy` mounts before writing its marker** — a failed `AddStrategy` (unregistered index, duplicate mount, or a throwing `AfterAdd`) no longer leaves a half-committed data marker; the idempotency marker is written only after the mount succeeds.
- **`TypedData` no longer contains a test-only reset hook** — global kind-registry reset moved to `Origo.TestSupport.TypedDataTestSupport` (internal test helper), keeping production code free of test conveniences.
- **String collection reads are strictly null-aware** — `string[]` arrays, string dictionaries, state-machine stacks, strategy-index lists, and node-pair maps now throw `InvalidOperationException` when an element/value is a null node, matching the existing `Read<string>` contract. Previously a null element silently drifted into an empty string, so corrupt save data surfaced later as an opaque strategy/node lookup failure instead of at the converter layer.
- **BREAKING: `ISaveStorageService` surface tightened** — the raw-path `WriteLevelPayloadOnly(baseDirectoryRel, ...)`, the `ReadSavePayloadFromCurrent` member, and the always-true `overwrite` parameters of `WriteLevelPayloadOnlyToCurrent` / `WriteProgressOnlyToCurrent` are removed. The `current/` full read remains available to framework internals (`SavePayloadReader`); external callers use the snapshot read or the level-payload reads.
- **BREAKING: `OrigoConsole` extra-handlers constructor removed** — the four-argument constructor (`extraHandlers` variant) had no callers anywhere; additional handlers are registered via the public `RegisterHandler` method.
- **BREAKING: `PersistentRandom.InitSeed` now returns `void`** — the previous return value was always `true` and carried no information.
- **BREAKING: `IStateMachineContainer.Remove` throws for unknown keys** — removing a state machine that is not in the container now throws `InvalidOperationException` instead of silently succeeding (consistent with the strategy managers' remove contracts).
- **`TestSndSceneHost.RecoverFromMetaList` now matches the production scene-host contract** — it appends to the existing scene instead of clearing it first (per `ISndSceneAccess`'s "does not automatically clear" contract; callers handle cleanup), removing a test-blind-spot divergence.
- **Grid/Random/`Logger<T>` consumption notes** — the READMEs now state that these framework capabilities have no in-repo production consumer and are provided for game-side use.
- **Documentation drift corrections** — usage and module READMEs were aligned with the real API: the nonexistent `AddPrefix`/`AddSuffix` log-builder methods, the outdated `TryGetNumeric` fallback order (three places), the snapshot-phase description that claimed `save_{id}/` is deleted (actual behavior is backup-replace), the A* claim that the start cell is blocking-checked (standard A* semantics documented instead), and the misleading "atomic" wording of `PersistentRandom.TryNextInt32`.
- **`DataSourceConverterRegistry.Read<T>` / `Read(Type, ...)` validate the returned instance** — a converter resolved through the base/interface chain must return a value assignable to the requested type: incompatible requests now throw a clear `InvalidOperationException` (naming the converter and the requested type) instead of an opaque `InvalidCastException` or a silently drifted value type. `StringDictionaryConverter` now returns `ReadOnlyDictionary<string,string>`, so a `ReadOnlyDictionary` stored in a blackboard survives save/load round-trips (including re-saves) without drifting to `Dictionary`.
- **`TryGetNumeric` covers all integer types** — reading entity data as `float` now also tries
  `byte`/`sbyte`/`short`/`ushort`/`char`/`uint`/`ulong` (previously only `float`/`int`/`long`/
  `double`), so any stored integer is readable through the numeric accessor instead of returning
  "not found". Wide values convert with the documented precision loss.
- **A kill-pending entity is always removed from its session even when a `BeforeDead` hook throws** —
  the kill sweep now mirrors the dispose path: each pending entity's phases (observer teardown,
  `BeforeDead` hooks, strategy/node/data release, physical removal) run independently, so a
  throwing hook no longer leaves the entity stuck pending forever (it used to re-fail every
  frame); the first hook failure still propagates fail-fast after the sweep completes.
- **Loading a save whose topology references a background level with no payload now fails** —
  previously the background session was silently mounted empty (only the foreground path was
  strict); an inconsistent topology now fails the load with `InvalidOperationException`, matching
  the foreground behavior.
- **`SessionTopologyCodec.Parse` rejects empty entries** — an empty segment in the topology
  string (e.g. a double comma) was silently dropped; it is now a malformed-entry error, matching
  the documented strict contract.
- **`SndEntity.RecoverForLifecycle` rejects empty entity names** — spawning an entity with a
  blank name now throws `ArgumentException` at recovery instead of registering an unnamed entity
  that would silently break name-based lookups and observer resolution.
- **`FullMemorySndSceneHost.ProcessAll` detects container mutation during processing** — a
  strategy that spawns/removes entities mid-`ProcessAll` previously skipped entities silently;
  the host now throws when the entity count changes during processing (mutating the host during
  frame processing was already a documented caller contract).

- **`PathUtility.NormalizeDirectoryPath(null)` throws `ArgumentNullException`** — matching `Combine`; previously it silently returned an empty string. `LogMessageBuilder.SetElapsedMs` rejects NaN/negative/infinite values; `SndMetaFluentBuilder.SetString`/`SetBytes` reject null values (consistent with the data layer's non-null invariant); `TypeStringMapping.GetTypeByName` rejects blank names; `ValueInference` no longer infers NaN/Infinity floats; `SndDataManager.TryGetData`/`GetRequiredData` validate key names like `SetData`.
- **`SndContextParameters.InitialLevelId` is validated at context construction** — blank values and
  non-token characters (such as path separators) now throw `ArgumentException` immediately instead
  of failing later when a level directory path is assembled.
- **Godot integration test script rejects `Godot.NET.Sdk` drift** — the adapter and integration-test
  projects must reference the same Godot SDK version; `scripts/godot-test.sh` fails fast when they
  differ instead of downloading the adapter's engine binary and testing a mismatched project.
- **BREAKING: `GodotSndManager.BindRuntimeDependencies` is now `internal`** — runtime
  dependency binding (World + Logger) is framework-orchestrated startup wiring, driven only by
  `OrigoAutoHost` (and the `InternalsVisibleTo` test projects); business code can no longer rebind
  the runtime dependencies on the concrete manager type. External consumers must let the bootstrap
  flow perform the binding.
- **BREAKING: `GodotSndManager.BindContext` is now an explicit interface implementation** —
  context binding is framework-orchestrated startup wiring; it is driven only through the
  `ISndContextAttachableSceneHost` interface (by `SessionRun` and the bootstrap flow). Business
  code can no longer rebind the context on the concrete manager type.
- **`GodotSndManager.GetEntities` returns a snapshot instead of a live view** — consistent with
  the Core scene hosts: iterating while the host is mutated no longer throws, and the result
  cannot be downcast to the mutable backing list (no manual mutations bypassing collection
  management). The read operation remains public.
- **Format gate now enforces the style rules** — `.editorconfig` style rules
  (`csharp_style_*`) and the private-field naming rule were `suggestion`-level, which
  `dotnet format --verify-no-changes --severity info` (the CI gate) never reports; they are now
  `info`-level so the declared style rules are actually enforced. (Naming rules remain fix-only
  in dotnet format and are enforced by review.)
- **Release workflow gates on the Godot integration tests** — the release job now runs after the
  headless Godot integration tests instead of publishing first and testing afterwards, and runs
  the DocSync validation; the release test step now uses `scripts/test.sh` (same command as CI,
  including the 90% coverage gates) instead of a duplicated inline command.

- **`StubSndSceneHost` now matches the scene-host contract** — `RemoveEntity` on a missing entity
  throws `InvalidOperationException` (consistent with `FullMemorySndSceneHost`), and
  `RecoverFromMetaList` no longer clears existing entities (per the `ISndSceneAccess`
  "does not automatically clear" contract; callers handle cleanup).
- **`RequestSwitchForegroundLevel` is now tracked as a pending persistence request** —
  `GetPendingPersistenceRequestCount()` counts level switches (they persist session/progress
  state to disk) alongside save/load requests, so awaiters of persistence completion no longer
  underestimate in-flight work.
- **`SndContextArchiveFileAccess` traversal check is segment-based** — a `..` inside a file name
  (e.g. `v1..2.map`) is no longer rejected; only actual `..` path segments escape the archive.
- **BREAKING: `IStateMachine.RestoreStackWithoutHooks` is now `internal`** — the only unguarded
  public stack-write path (it bypasses `Push` strategy hooks) is sealed; business code must modify
  the stack through `Push`/`TryPopRuntime`/`TryPopOnQuit`. The framework's deserialization path
  (`StateMachineContainer`) still uses it via the internal interface member.
- **BREAKING: `GodotSndManager` write operations are now explicit interface implementations** —
  `CreateEntity`/`RemoveEntity`/`RemoveAllEntities`/`ProcessAll`/`RequestKillEntity`/`BuildMetaList`/
  `RecoverFromMetaList` are no longer callable on the concrete manager type; they are driven only
  through the `ISndSceneHost`/`ISndSceneAccess` interfaces held internally by Core. This closes the
  bypass of spawn/kill hook orchestration (a direct `CreateEntity` previously skipped AfterSpawn).
  Read operations `GetEntities`/`FindByName` remain public.
- **`MemoryFileSystem` is now `internal`** — it had no production consumer (test projects reach it
  via `InternalsVisibleTo`); the public reference-implementation status is no longer warranted.
- **`SndContext.Bootstrap()` is single-use and validates scene-host readiness** — calling it twice,
  or before the adapter scene host's observer topology context is bound (e.g. before
  `SndManager.BindContext`), now throws `InvalidOperationException` immediately. Previously a
  misordered startup failed late, at deferred-queue flush time, with an unclear error.
- **BREAKING: `TypedData.AsString` is now `internal`** — the generated accessor was the only
  unguarded (no kind check) public read path on `TypedData`, inconsistent with the documented
  design where all `AsXxx` accessors are `internal`. No in-repo caller used it; business reads go
  through `TryGetString(out string)` or `ISndEntity.TryGetData<string>`. External consumers must
  migrate.
- **`GodotSndManager.SharedWorld` / `SharedLogger` / `Context` are now `internal`** — observability properties with no production consumers are no longer public (test projects reach them via `InternalsVisibleTo`), closing a side door to framework internals.
- **BREAKING: `TypedDataLayeredExtensions` is now `internal`** — the adapter-generated `AsXxx`/`TryGetXxx` extension methods on `TypedData` are no longer public, matching the home assembly's internal `AsXxx` accessors. They are unguarded (no kind check) and were the only public read path that could misread a wrong kind. Business reads go through `ISndEntity.TryGetData<T>` or the generated typed `TryGetXxx` accessors; external consumers must migrate.
- **Benchmark regression gates run only on the baseline machine** — `scripts/benchmark.sh`
  skips all numeric gates (throughput and allocation) when the current machine's id does not
  match the baseline's `machine_id` (CI runners are random VMs; allocation counts also vary
  across machines/runtime builds because JIT inlining decisions change per-instruction
  allocation, so cross-machine comparison was producing false failures). On the baseline
  machine the full gates still apply; CI benchmark steps act as smoke tests.
- **BREAKING:** `GodotSndManager.ProcessTickCount` and `ProcessDeltaSum` removed — these were
  observability members with no production consumer (the integration test that read the tick
  counter now verifies `ProcessAll` behaviorally, by driving an entity's Process strategy).
- **Removing a strategy that is not mounted now throws** — `ISndStrategyAccess.RemoveStrategy`
  and `ISndActiveStrategyAccess.RemoveActiveStrategy` throw `InvalidOperationException` when the
  index is not mounted on the entity, instead of silently succeeding. The plan engine's internal
  cleanup guards with an explicit mount check before removing its action strategy, preserving its
  idempotent-teardown semantics.
- **BREAKING:** `TypedData.RegisterKind` throws `InvalidOperationException` when a kind is
  registered to a different type than an existing mapping (idempotent re-registration of the
  same type is still allowed) — two adapter layers using overlapping kind ranges now fail
  loudly at assembly load instead of silently corrupting TypedData type interpretation.
- **`GodotSndEntity.IsPendingKill` throws after release** — accessing the property on an
  entity detached from its manager now throws `InvalidOperationException` (consistent with
  the other members) instead of silently returning `false`.

- **BREAKING: Target framework upgraded from `net8.0` to `net10.0`** — all projects (Origo.Core, Origo.ConsoleBridge, Origo.GodotAdapter, and test projects) now target `net10.0`; consumers must build with the .NET 10 SDK and run on the .NET 10 runtime. `Origo.SourceGeneration` keeps `netstandard2.0` (Roslyn analyzer constraint). GodotAdapter verified against Godot 4.7.2 mono (93 headless integration tests pass on `net10.0`).
- **BREAKING:** `SndContext` and `ISndContext` refactored to companion-object pattern. All role interfaces (`ISndSaveOperations`, `ISndBlackboardAccess`, `ISndDeferredActions`, etc.) are now exposed through typed companion properties (`ctx.Save`, `ctx.Blackboard`, `ctx.Deferred`, etc.) instead of direct interface inheritance. `ISndEntityRawSubscription` made `internal`.
- **BREAKING:** `DataSourceNode.AsByte`/`AsInt`/`AsFloat`/... (12 numeric-typed methods) replaced by a single unified `As<T>()` generic method. `AsString()` and `AsChar()` retained.
- **BREAKING:** `DataSourceNode.AsChar` now throws `InvalidOperationException` on `Map`/`Array` nodes instead of silently returning `'\0'`.
- **BREAKING:** `ISndDataAccess.GetData<T>` and `SetData<T>` now require `T : notnull`. `SetData<T>` throws `ArgumentNullException` when `value` is null for reference types.
- **BREAKING:** `SndEntity.IsPendingKill` setter is now `internal` — use `ISessionRun.RequestKillEntity(name)` instead.
- **BREAKING:** Concrete entity lifecycle methods are now `internal` — `SndEntity.Process`/`SpawnSingle`/`LoadSingle`/`QuitSingle`/`DeadSingle`/`SaveSingle`, `GodotSndEntity.SpawnSingle`/`LoadSingle`/`SaveSingle`/`ProcessSnd`, and the `IEntityLifecycle` interface are no longer public. Entity lifecycle must be driven through `ISessionRun` (`Spawn`/`SpawnMany`/`RequestKillEntity`) and the framework's batch hook pipeline; concrete-type casts no longer expose lifecycle orchestration.
- **BREAKING:** `ConsoleCommandRouter.Register` throws `InvalidOperationException` on duplicate command names instead of silently overwriting.
- **BREAKING:** All console messages are now in English (built-in commands, error messages, `tree_debug`, `camera_view` output).
- **`ActiveStrategyJsonBase<TInput>` invalid-input error message is now English** — the error result for invalid/non-JSON input is `"err:Invalid request"` instead of the previous Chinese string.
- **Console type inference supports `long`** — `entity_set_data` / `bb_set` values beyond `Int32` range are now stored as `Int64` (matching archetype loading) instead of degrading to `Single` with precision loss.
- **BREAKING:** `GodotLogger` requires a non-null handler at construction.
- **BREAKING:** `GodotNodeHandle.SetVisible` throws `ObjectDisposedException` on freed nodes instead of silently returning.
- **BREAKING:** `GetNumeric` extension method no longer accepts a default fallback — callers must explicitly pass a fallback value.
- **Public API XML doc comments translated to English** — all previously Chinese `<summary>` comments are now in English for IDE IntelliSense.
- **Godot upgraded to 4.7.2** — `Godot.NET.Sdk` version bumped from 4.6.3 to 4.7.2 in `Origo.GodotAdapter` and `Origo.GodotAdapter.Integration.Tests`; `scripts/download-godot.sh` resolves the matching Godot 4.7.2 mono binary, and the demo project's offline NuGet configuration and launch scripts target 4.7.2 as well. All 93 Godot headless integration tests pass on `net10.0`.
- **ConsoleBridgeServer** uses `async`/`await` for the accept/read loop, eliminating the 100ms polling loop. Connection handling is race-free and survives hard client disconnects and handler exceptions.
- **Save idempotency now includes `extra/` files in hash computation**, preventing silent skip of changed side-channel files.
- Source generator diagnostic messages carry source locations from `SndInlineTypesAttribute` syntax, so build errors point to the exact attribute location.
- **BREAKING:** `RequestLoadMainMenuEntrySave` requires the levels-based entry config
  structure; a bare entity array in `entry.json` is rejected with an explicit error.
  `OrigoAutoInitializer.LoadAndSpawnFromFile` keeps its array semantics for direct use.
- **BREAKING:** `ISndDataAccess` gained the `TryGetData<T>(string, out T?)` member;
  all implementers (including test doubles) were updated.
- **BREAKING: Session level IDs and keys are restricted to ASCII letters, digits, `.`, `_`, `-`** — creating a session with other characters throws `ArgumentException`, and the session-topology parser rejects entries with extra fields or non-boolean sync values. Saves written with special characters in level IDs fail to load with an explicit error instead of silently mis-parsing.
- **`SndWorld.ResolveTemplate` returns a deep copy** — mutating the returned metadata no longer pollutes the template cache.
- **Mounting the same strategy index twice on an entity now throws** — previously the passive strategy manager silently ran the strategy twice per frame.
- **Attaching a second `PlanExecutionStrategyBase`-derived strategy to the same entity now throws** — previously it silently unsubscribed the first plan strategy's callbacks.
- **BREAKING: TypedData kind 255 rejected by the source generator** — `ORIGOSG003` now limits the valid range to `[1, 254]`; 255 is the reserved `UnregisteredKind` sentinel, and registering it used to corrupt `DataType` resolution and extraction.
- **Godot `DeleteRecursive` now best-effort removes the directory container** — after clearing all contents (including hidden files) it attempts to remove the container through its parent handle, matching `IFileSystem.DeleteDirectory`. When the engine holds an open handle (e.g. inside the Godot editor) the removal fails and the empty container is left behind, which is harmless; in headless/exported processes the container is removed, preventing `SwapSnapshotDirectory` from failing its rename over a stale empty `.bak` container.
- **`PlanExecutionStrategyBase` marks the intent status `active` when a plan starts** — `StartIntent` now writes `IntentStatusActive` ("active") to the intent-status key, completing the three-state protocol (`active` → `completed`/`failed`); observers reading the status key no longer see a stale value from a previous plan while an intent is executing.
- **`PathUtility.Combine` rejects a null base path** — a null `basePath` now throws `ArgumentNullException` instead of silently returning the relative path (an empty-string base still passes the relative path through).
- **Grid coordinate conversions reject non-positive or non-finite dimensions** — a non-finite `cellSize`, `cellSize <= 0`, or `gridSize <= 0` now throws `ArgumentOutOfRangeException` instead of silently producing NaN/out-of-range coordinates.
- **Duplicate named console arguments are rejected** — `spawn name=a name=b` now fails parsing with an explicit error instead of silently letting the last value win.
- **A failed save load disposes the progress run and clears the context reference** — after a load failure, the half-initialized `ProgressRun` is disposed, its strategy pool references are returned, and `ctx.Blackboard.ProgressBlackboard` / `ctx.StateMachines` fail fast (null / "no active progress run") instead of exposing partially deserialized state. The original load exception still propagates.
- **Observer mounting is now fail-fast like strategy mounting** — mounting the same (observer, target, strategy index) twice throws `InvalidOperationException` (previously it double-subscribed and double-fired `OnDataChanged`), and unmounting a pair that is not mounted throws instead of silently succeeding.
- **DocSync validation warns on bilingual heading-structure drift** — `DocSyncTool validate` now compares `##`/`###` section counts between a pair's languages and warns when they differ (revision equality alone cannot prove content parity); warnings do not fail the build.
- **`scripts/doc-sync.sh` no longer fails local runs on uncommitted doc changes** — its committed-files check is restricted to CI runs, while `scripts/ci.sh` keeps a separate local committed-docs gate that must run after the commit.
- **`DataSourceFactory.CreateDefaultIoGateway` accepts an optional logger** — `.map` codec decode warnings (e.g. duplicate keys) now reach a real logger instead of being silently discarded; the optional parameter keeps existing call sites source-compatible.
- **`DocSyncTool.Tests` no longer pollutes the CI log with expected tool output** — the tool's "Validation FAILED" diagnostics (produced on purpose by the negative validator tests), generate progress lines, and migration banners are captured by a test helper (`ConsoleOutputCapture`) instead of being printed straight into the test-runner log, where "Validation FAILED" looks like a build failure. The four capturing test classes run in a serialized collection (redirecting the process-global console streams is not parallel-safe).
- **`scripts/test.sh` runs the test projects sequentially** — parallel test processes on multi-core Windows runners stall xUnit v3's assembly-info child process long enough to hit upstream bug xunit/xunit#3576, where the "Waiting 10 seconds for foreground threads to exit..." message pollutes the assembly-info JSON and VSTest fails discovery with "Test process did not return valid JSON". Sequential runs keep each child process's exit fast enough to avoid the race (fixed upstream only in xunit.v3 4.0.0-pre.128+, which requires the Microsoft Testing Platform migration).

- **BREAKING: `SaveMetaBuildContext.Progress` / `Session` are now enforced read-only adapters** — save-meta contributors receive `IBlackboard` views whose `SetValue` / `Clear` / `DeserializeAll` throw `InvalidOperationException`; the documented read-only context contract is now enforced by the framework instead of relying on contributor discipline.

### Removed

- **BREAKING: `TypedDataInitializer` removed** — adapter layers no longer get a public
  entry point just to force assembly loading. Referencing any public GodotAdapter type
  loads the assembly and runs its generated `[ModuleInitializer]` registrations; tests
  force loading through a public type reference instead of a production helper.
- **`TypedData.ResetForTesting()`** — the production test-only reset hook is removed; tests reset the registry through `Origo.TestSupport` instead.
- **BREAKING:** `GodotSndBootstrap` class and `BindRuntimeAndContext` method removed. The two-step binding (`BindRuntimeDependencies` then `BindContext`) is now framework-orchestrated startup wiring driven entirely by `OrigoAutoHost`.
- **`SndEntity.QuitSingle` / `DeadSingle` removed** — single-entity teardown now goes exclusively through `ISessionRun.RequestKillEntity` / the session kill pipeline. The two methods had diverging hook orders from the session pipeline and were only exercised by tests.
- **`SndEntity.SpawnSingle` / `LoadSingle` / `SaveSingle` and their `GodotSndEntity` counterparts removed** — these internal single-entity shortcuts had no production callers (spawn/load/save uniformly go through `SndEntityFactory` / `SessionRun` / the serialization pipeline) and were only used by tests, which now drive the `IEntityLifecycle` phased methods directly.
- **BREAKING: `SaveGamePayload.FormatVersion` property removed** — the framework neither read nor wrote it (the on-disk version always comes from `CurrentFormatVersion` via `meta.map`); only `CurrentFormatVersion` and the `FormatVersionMetaKey` constant remain.
- **BREAKING: `ISessionRun` no longer inherits `IDisposable`** — sessions must be destroyed through `ISessionManager.DestroySession` (or the framework's foreground switch / cleanup paths); `Dispose()` is no longer reachable through the business-facing session facade. The internal concrete `SessionRun` keeps `IDisposable` for framework and test use.
- **BREAKING: `StateMachineContainer`, `StackStateMachine`, `ConsoleCommandParser`, and `ConsoleMessages` are now `internal`** — none had cross-assembly consumers (state-machine instances are only reachable through their interfaces), so the unreachable public surfaces are sealed.
- **BREAKING: `DataSourceFactory.CreateIoGateway` removed** — `CreateDefaultIoGateway` provides identical behavior and is the single entry point.
- **BREAKING: `DiffUtility` removed** — it had no production consumers; its documented use cases (topology-change computation) were not backed by code.

### Fixed
- **Session topology entries are written in canonical key order** — the same set of background sessions now produces the same topology string and payload hash regardless of creation order, preventing dictionary enumeration order from defeating save idempotency deduplication.
- **`CreateForegroundSession` honors its foreground replacement contract** — replacing the foreground slot with the same or a different level now validates level conflicts against other sessions first, then destroys the old foreground before constructing the new one. A conflict with a background session leaves the current foreground untouched, and old-session teardown hooks run before the adapter scene host is rebound to the replacement.
- **Observer binding teardown releases the pooled strategy even when `OnUnmounted` throws** — `FullCleanup` now runs unsubscription, the user hook, and the pool release as independent steps; previously a throwing hook skipped the release after the binding had already been removed, permanently leaking the pooled observer strategy.
- **`GodotSndManager._ExitTree` runs strategy release independently of observer teardown** — when the manager node is removed directly and an `OnUnmounted` hook throws, entity strategy references are still returned to the pool instead of being skipped behind the failed teardown step.
- **`DataSourceNode.Keys` / `Elements` no longer expose mutable backing lists** — the enumerations now return read-only views, so callers can no longer downcast them to `List<T>` and mutate the node graph behind the tree API.


- **`HasContinueData` / `RequestContinueGame` verify the target save actually exists** — a continue target previously returned true for a missing save slot and then destroyed the current foreground while failing the load; both entry points now consult save enumeration and refuse missing slots before any workflow starts.
- **`RequestSwitchForegroundLevel` validates level IDs before destructive switch steps** — malformed IDs (e.g. containing path separators) used to fail only after the old foreground had been persisted and destroyed; the token check now runs before any session is touched.
- **Persistence-request accounting survives fail-fast queue abandonment** — when a tracked system request threw, later tracked requests in the same batch were discarded without running their decrement, leaving the pending count stuck forever; discarded actions now run an explicit cleanup callback.
- **Godot batch-recovery rollback releases Core resources of already-recovered entities** — when a later entity failed during `RecoverFromMetaList`, earlier staged Godot entities were detached without releasing strategy/node acquisitions, leaking pool references; rollback now releases those resources before detaching.
- **`GodotFileOperations.WriteAllText` creates missing parent directories** — nested writes under `user://`/`res://` previously failed when parent directories did not exist, diverging from the in-memory file-system behavior; the parent is now created recursively before opening the file.
- **`ProgressRun.Dispose` and `SessionManager.Clear` keep cleaning after a throwing session hook** — a throwing `BeforeQuit`/subscriber hook previously skipped `current/` deletion and later sessions; every cleanup step now runs independently and the first failure is rethrown after the remaining cleanup completes.
- **`DataSourceNode` rejects null builder inputs** — `CreateString(null)`, `CreateNumber((string)null)`, and `Add` with a null child now throw `ArgumentNullException` instead of silently creating empty text nodes or failing later at encode time.
- **Null-returning strategy factories fail with a clear error** — acquiring a strategy whose registered factory returned null previously produced a `NullReferenceException`; the pool now throws `InvalidOperationException` naming the offending index.
- **Initial saves now restore their `extra/` files from the initial storage root** — the
  initial-load workflow previously restored `extra/` through the runtime storage service,
  so archive files shipped in the initial save were ignored and stale runtime files could
  be copied instead. It now names the initial storage service as the source, so
  `res://.../save_000/extra/` reaches `current/extra/` through the real workflow.
- **State-machine container clear releases every machine even when one dispose throws** — previously the first release failure aborted the clear loop, leaving later machines mounted and dictionaries uncleared; `StateMachineContainer.Clear` now disposes all machines independently, clears the container, then rethrows the first failure. `SessionRun.Dispose` / `ProgressRun.Dispose` nest the clear inside independent `finally` blocks so entity release, blackboard clear, and the disposed flag still commit when `Clear` throws.
- **Godot integration tests leave no ObjectDB nodes behind, and `scripts/godot-test.sh` fails on leaks** — deferred/integration fixtures now free every node they create; null-argument `GodotSndEntity` construction validates before allocating a native node; the Godot test script treats `ObjectDB instances were leaked` as a hard failure.
- **Local `scripts/ci.sh` now enforces committed generated docs** — after `doc-sync.sh`, any uncommitted changes under `docs/` fail the run, matching the CI PR gate.
- **Private `_camelCase` field naming is now test-enforced** — because `dotnet format` cannot report fix-only naming rules, architecture tests in every test project reflectively scan production assemblies.
- **DocSyncTool validates directory links, anchors, reference-style definitions, and monotonic revisions** — broken directory targets and anchors now fail validation; reference links without definitions fail; `generate` records previous revisions in `.sync-status.json` and `validate` rejects backwards revision movement.
- **Save converters reject wrong-shaped array/object fields** — a corrupt state-machine `stack` object, strategy-index object, node/data `pairs` array, blackboard/string dictionary array, or non-object `SndMetaData` used to silently deserialize as an empty collection and lose state; these wrong node shapes now throw `InvalidOperationException` at the converter layer. Blank observer binding targets are rejected instead of silently dropped.
- **Godot foreground `ProcessAll` detects container mutation like the memory host** — a strategy that spawns/removes entities while the Godot scene host processes a frame previously let the index loop silently skip or double-process entities; the adapter entity collection now throws `InvalidOperationException` when the count changes during processing.
- **A second failed snapshot swap no longer deletes the previous snapshot backup** — after an interrupted backup-replace swap, a retry used to remove `save_*.bak` before the new snapshot was installed, so a second failure could lose the last known-good snapshot; the previous snapshot is now preserved/rolled back until the new one is safely in place.
- **A derived `OrigoDefaultEntry` post-runtime bootstrap failure now disables frame driving** — an exception after `OrigoAutoHost._Ready` (e.g. a throwing save-metadata contributor hook) previously left `_Process` driving a half-initialized runtime; the entry now marks the bootstrap failed and the next frame throws `InvalidOperationException`.

- **A console client that stops reading is actually disconnected** — the send-timeout detach previously only dropped the output writer while the dead client kept occupying the single connection slot forever (no "next connection" ever arrived, so the buffered lines were never replayed). The dead client is now closed, freeing the slot; the undelivered lines replay on the next connection as documented.
- **Backlog replay to a slow-but-reading console client runs on a bounded time budget** — the initial output flush previously held the writer lock for the whole backlog when every line drained just below the send timeout, stalling the game frame thread for seconds; the replay now aborts at a capped time budget (remaining lines stay buffered for the next connection).
- **`SndEntityFactory` rollback runs every teardown step independently** — a throwing step (e.g. an `OnUnmounted` hook inside observer-binding teardown) no longer masks the original `AfterSpawn` failure nor skips the remaining rollback steps: the remaining teardown still runs (teardown steps are best-effort, as the static factory has no logger to report their failures through).
- **Corrupt `observer_indices` bindings with multiple target keys fail the load** — a damaged binding object with several keys previously had all but the first binding silently dropped; it now throws `InvalidOperationException` like other malformed binding entries.
- **`DataSourceNode.Add` rejects children on scalar nodes** — children added to a text/number/bool/null node were silently dropped by every codec (encode only visits Map/Array children); the invalid builder call now throws immediately.
- **Loading a save whose topology references a foreground level with no payload now fails** — the foreground mount previously fell back to an empty session (only the background path was strict); an inconsistent topology now fails the load with `InvalidOperationException`.
- **`PathUtility.Combine` rejects traversal sequences with an empty base or scheme-root base** — the traversal guard was skipped when the base path was empty, so `Combine("", "../x")` passed the escape through; the guard now runs before the base-path branches.
- **`Read<string>` rejects a null data node** — reading a null node as `string` silently drifted a null value into an empty string; it now throws `InvalidOperationException`, and callers must check `IsNull` / `TryGetValue` first (the pattern `TypedDataConverter` already uses).
- **`.map` codec rejects values containing line breaks** — encoding a value with a `\n`/`\r` produced a file the strict decoder cannot parse back; such values now fail the encode. Duplicate-key warnings on decode are also observable now (they previously went to a null logger).
- **`Astar.FindPath` validates the grid size** — a non-positive `gridSize` previously returned `null` as a side effect of the bounds check; it now throws `ArgumentOutOfRangeException` like the grid coordinate system's dimension validation.
- **`FileMetaAccess.DirectoryExists` validates its path** — a null or blank path previously passed through to the file system; it now throws `ArgumentException`, matching `FileExists`.
- **`TestSndSceneHost` (test infrastructure) matches the production scene-host contract** — `GetEntities()` returns a snapshot and `RemoveEntity` throws for unknown entities (previously a silent no-op); tests relying on the old permissive behavior were aligned, removing a test blind spot.
- **Source generator reports invalid and reserved kind names** — a registered pointer type (whose name sanitizes to an identifier containing `*`) previously emitted uncompilable accessor code (CS1001) instead of a diagnostic; the new ORIGOSG006 rejects kind names that are not valid C# identifiers. An adapter type named like a Home inline kind (e.g. the user's own `Int32`) previously generated an `AsInt32` extension that silently shadowed the Home accessor semantics for consumers; it is now rejected with ORIGOSG005.
- **`GodotSndManager` surfaces the NotReady contract error instead of a `NullReferenceException`** —
  `CreateEntity` / `RecoverFromMetaList` before `BindRuntimeDependencies` used to mask the
  "manager is not ready" contract error with a `NullReferenceException` inside the rollback
  logging path; the error message now identifies the missing binding.
- **`SndStrategyManager.Add` no longer double-releases the pool reference when a strategy removes
  itself inside `AfterAdd` and then throws** — the rollback used to release the already-released
  strategy and mask the original `AfterAdd` failure with a pool error; the original failure now
  propagates.
- **`SndMappings` reload failures no longer destroy the previous mappings** — a failed
  `LoadSceneAliases` / `LoadTemplates` (missing file, parse error) previously cleared the
  existing aliases/templates before failing; the previous state now survives the failed reload.
- **A leftover write-in-progress marker no longer keeps `current/` refusing reads forever** — a
  retry with identical save content used to take the idempotent skip, leaving the marker from a
  failed snapshot phase in place; the retry now rewrites `current/` and clears the marker.
- **Save ids ending in `.tmp`/`.bak` are enumerable again** — a slot named e.g. `save_foo.tmp`
  was always filtered as an interrupted-snapshot leftover; it is now only filtered when the real
  `save_foo` slot exists (the actual leftover case).
- **`WriteLevelPayloadOnly` validates all three level files before writing any** — a missing
  `session_state_machines.json` used to be detected after `snd_scene.json`/`session.json` were
  already written, potentially leaving a partial level on the bare write path.
- **A completed plan clears the action key** — the action descriptor (`ActionKey`) was left
  stale (with any `,param` suffix) after plan termination; it is now cleared together with the
  plan-step and intent keys.
- **`ConsoleBridgeServer` no longer logs a false error when shutting down** — disposing the
  server cancels the accept loop and stops the listener; a plain socket error during that
  window was misreported as a genuine failure (and reset the started flag) instead of being
  treated as a normal shutdown.
- **`GodotSndManager._ExitTree` cleanup survives hook-driven collection changes** — the exit
  fallback iterated the live entity collection; an `OnUnmounted` hook that mutated it aborted
  the enumeration and skipped the remaining entities' cleanup. The collection is now snapshotted
  before teardown.
- **`GridParser` parses coordinates culture-invariantly** — integer parsing previously used the
  ambient culture, so a locale with a dot thousands separator changed which inputs were accepted.
- **`NoiseMapGenerator` validates its extended parameters** — `octaves`/`lacunarity`/`gain`/
  `frequency`/`worleyFrequencyMultiplier` outside their valid ranges (including non-finite
  float values) now throw `ArgumentOutOfRangeException` instead of producing undefined noise.
- **`SndContextArchiveFileAccess` rejects null/blank relative paths** — the six archive methods
  previously threw a `NullReferenceException` on null paths instead of a parameter error.
- **Generated `TypedData` bit-pattern conversions are `unchecked`** — consumers compiling with
  `/checked` previously hit overflow exceptions on `uint`/`ulong` bit-pattern storage; the
  reinterpretations are now explicitly unchecked.
- **`TryExtract` reference types are extracted without a castclass** — the factory's reference
  branch now reinterprets like the home `TryGetString` accessor (same semantics, no
  castclass-check block, consistent with the documented de-castclass design).

- **`CreateBackgroundSession` can no longer occupy the reserved `__foreground__` slot** — a background session created under the foreground key previously destroyed the real foreground and mounted an in-memory-host session into the foreground slot, bypassing the adapter scene-host binding; the reserved key now throws `InvalidOperationException` at creation.
- **`SndEntityFactory.SpawnMany` rolls back already-staged entities when staging fails** — if a batch's creation fails mid-way (e.g. a strategy index with no registered factory), entities staged before the failure previously stayed registered on the host as ghosts that never fired `AfterSpawn`; they are now rolled back like unfired-hook entities.
- **`SessionRun.Dispose` keeps releasing remaining entities when a hook throws** — a throwing `BeforeQuit`/`OnUnmounted` on one entity previously aborted the release loop, leaking the remaining entities' strategy-pool references and node handles (the scene container was still cleared, hiding the leak); each entity is now released independently, the first hook failure still propagates, and further failures are logged.
- **`spawn` reports unknown templates as command errors** — a mistyped template alias (or templates not yet loaded) previously threw `KeyNotFoundException`/`InvalidOperationException` out of the command loop, silently dropping the remaining commands in the batch; it now returns a readable error message like `bb_get`'s unknown-layer handling.
- **`SessionRun.LoadFromPayload` rejects null payload nodes** — a level payload whose JSON content is null previously loaded as a silently empty scene/blackboard (the direct-load path was stricter); it now fails the strict read with `InvalidOperationException`.
- **A stopped-reading console client no longer stalls the game frame thread** — output writes previously blocked forever once the TCP send buffer filled; the bounded send timeout detaches the dead connection and keeps the undelivered lines buffered for the next connection.
- **`GodotSndManager` releases Core-side state when the node leaves the tree outside the framework** — removing or freeing the manager node directly (a scene switch or business code bypassing session teardown) previously left dangling entities with leaked strategy references and observer subscriptions; `_ExitTree` now tears down bindings, releases strategies, and clears the collection (idempotent with the framework path).
- **`ProgressRun` load rollback no longer masks the original failure** — when a session mount fails mid-load, the rollback `Clear()` is exception-protected: a `BeforeQuit` hook that throws during cleanup is logged as a warning and the original load failure still propagates (previously the cleanup exception replaced it).
- **`SessionRun` load-failure rollback runs every cleanup step independently** — `ResetAfterLoadFailure` executes each step (state machines, entities, scene host, blackboard) with per-step protection, so a throwing `OnUnmounted` hook cannot skip the remaining cleanup; step failures are logged and rethrown as an `AggregateException`, and the original load failure still propagates.
- **Corrupt `observer_indices` entries fail the load** — a save whose `observer_indices` array contains a non-object element now throws `InvalidOperationException` instead of silently dropping the damaged binding (the writer only ever emits object elements).
- **Stale level directories are pruned on save** — a full save now removes `current/` level directories that are not in the payload (e.g. a destroyed background session's level); previously the stale data accumulated in `current/` and was copied into every subsequent snapshot.
- **`ProgressRun.Dispose` stays fully released when a quit-pop hook throws** — an `OnPopBeforeQuit`
  hook failure inside the dispose path previously aborted the finally block before the state-machine
  container and progress blackboard were cleared and the disposed flag committed, leaving the run
  permanently stuck in a half-closed state with leaked strategy-pool references. The release steps
  and the flag commit now run regardless of hook exceptions (the hook exception still propagates).
- **`SessionRun.Dispose` keeps releasing when a disposing subscriber or quit-pop hook throws** — a
  throwing `Disposing` subscriber or `OnPopBeforeQuit` hook previously skipped the session
  state-machine clear and the entity release, leaking strategy-pool references (only the scene
  container and blackboard were guaranteed). The session state machines and entity strategies are
  now released and the disposed flag committed via nested finally blocks (matching
  `ProgressRun.Dispose`), while the hook exception still propagates.
- **Level switches now run full disposal semantics on the old foreground** — `SwitchForeground` /
  `MountEmptyForeground` previously cleared the scene host *before* disposing the session, making
  `SessionRun.Dispose`'s BeforeQuit hooks, observer-binding teardown, strategy pool release, and
  node teardown all no-ops. Consequences: quit hooks never fired, strategy pool references leaked
  permanently, and switching back to a previously visited level failed the load with
  "Observer strategy ... is already mounted" (stale bindings survived in the per-scene-host
  topology). Destruction now happens first; the scene is cleared afterwards.
- **A failed level switch no longer leaves a half-mounted foreground behind** — if the new level
  fails to load after the old foreground was destroyed, the partially mounted new session is
  disposed (cleanup failures are logged, never masking the original exception) and the session
  manager returns to a no-foreground state, so a retry is safe.
- **`SndEntityFactory.Spawn` / `SpawnMany` roll back on AfterSpawn hook failure** — a hook
  exception previously left the created entity on the host with acquired strategies and nodes
  unreleased; the entity is now removed, observer bindings torn down, and strategies/nodes
  released before the exception propagates. `SpawnMany` keeps entities whose hooks already fired
  and rolls back the rest.
- **Batch hook iteration is safe when hooks spawn entities** — `SessionRun`'s AfterLoad /
  BeforeSave / BeforeQuit iterations previously threw "Collection was modified" on hosts exposing
  a live entity view (the Godot adapter); they now iterate snapshots, and disposal harvests
  entities spawned inside quit hooks in additional passes (failing loudly if teardown does not
  converge).
- **Source generator `ORIGOSG005` now rejects types named `Null`** — a registered type whose
  sanitized kind name is `Null` collides with the always-emitted `KindMap.Null = 0` sentinel (and,
  for value types, the handwritten `IsNull` property) and previously produced uncompilable
  duplicate members; it is now reported as a build error and dropped.
- **State-machine payload entries validate their identity fields** — a corrupt archive whose
  `machines` entry is missing `key` / `pushIndex` / `popIndex` now fails the strict read with
  `InvalidOperationException` instead of silently producing empty-key state machine entries.
- **`scripts/benchmark.sh` no longer masks benchmark run failures** — the comparison result
  previously overwrote the `dotnet test` exit code, so on CI (where numeric gates are skipped) a
  completely failed benchmark run still returned success; run failures and comparison failures are
  now tracked independently and either one fails the step. A failed run also no longer captures a
  corrupted baseline (with or without `--update-baseline`).
- **`PathUtility` handles `scheme://` roots correctly** — `Combine`/`NormalizeDirectoryPath`/
  `GetParentDirectory` previously mangled `user://` into `user:` / `user:/`; scheme roots are now
  preserved, the parent of `user://x` is `user://`, and backslash-separated paths are handled
  consistently with forward slashes.
- **DocSyncTool validation catches links escaping into sibling directories** — the
  `docs/`-prefix check was bypassable by `docs-backup/`-style names; escape detection now uses
  relative-path comparison. Generation also removes stale auto-generated `README.md` hubs of
  directories whose docs were deleted (and no longer lists them as ghost subdirectories).
- **Plan engine failure paths are explicit** — re-entering the same plan step now always rewrites
  the canonical `ActionKey` descriptor (clearing stale `,param` suffixes); a `StartIntent` failure
  during wiring rolls the subscriptions back so the entity can be re-wired; an action completing
  while no intent is active throws instead of silently stalling the plan.

- **`GodotNodeHandle.SetVisible` throws on node types without a `Visible` property** — setting
  visibility on a node that is neither `CanvasItem` nor `Node3D` now throws
  `InvalidOperationException` instead of silently doing nothing.
- **`PlanExecutionStrategyBase.Wire` rolls back the intent subscription when the action-status
  subscription fails** — a partial wire no longer leaves an orphaned callback that `Unwire`
  cannot reach.

- **`ObserverTopology.RecoverBindingsFor` rejects blank observer targets** — an archived binding
  with a null/whitespace target now fails the load (consistent with the dangling-binding
  fail-fast), instead of being silently skipped.
- **Dangling observer bindings now fail the load** — `ObserverTopology.RecoverBindingsFor` and
  `SessionRun.LoadFromPayload` throw `InvalidOperationException` when an archived observer binding
  references an entity that does not exist in the recovered scene, instead of silently skipping the
  binding (inconsistent save data surfaces as an explicit load failure).
- **Entity recovery failure now releases all previously acquired strategies** — `SndEntity.RecoverForLifecycle`
  rolls back across all phases (passive strategies, active strategies, nodes) when a later phase fails, so
  no strategy pool reference or node handle leaks regardless of which scene host performed the recovery.
- **`TypedDataConverter` rejects null data for registered value types** — a save entry like `{"type":"Int32","data":null}` now throws `InvalidOperationException` instead of silently coercing the value to `0` (data loss); reference types still load null values through the `_ref` slot.
- **`TryGetData<string>` finds null-string entries** — `TypedDataFactory<T>.TryExtract` for a reference-kind `TypedData` now reports found=true with a null value when the stored `_ref` is null, consistent with the generated `TryGetString` accessor.
- **`TypedData.RegisterKind` validates its inputs** — a null type now throws `ArgumentNullException`, and the reserved kind 255 (`UnregisteredKind` sentinel) is rejected with `ArgumentOutOfRangeException`.
- **Source generator diagnostic `ORIGOSG005` also rejects duplicate registrations of the same type** — the same type listed twice (same or different kinds) previously produced uncompilable duplicate identifiers in generated code; it now fails the build with the diagnostic.
- **`GodotSndEntity.DetachFromManager` no longer frees the Godot node itself** — engine teardown (`RemoveChild`/`Free`) is now consistently performed by the manager's detach callback; previously the entity freed itself first, making the callback dead code and leaving the "engine work injected via callback" contract unfulfilled.
- **`GodotPackedSceneNodeFactory` no longer caches failed scene loads** — a missing `PackedScene` resource can be retried after it becomes available instead of being pinned as a permanent failure.
- **`DataSourceNode.ComputeSha256Hash` expands lazy subtrees recursively** — the save idempotency hash previously treated unexpanded nested JSON children as empty maps, so deep changes inside `extra/` files produced identical hashes and the whole save could be silently skipped.
- **Save topology is re-solidified after `BeforeSave` hooks** — the framework-computed `SessionTopology` value is written after hooks fire, so hook writes to framework-owned blackboard keys cannot corrupt the persisted save topology.
- **Plan actions already mounted via `LifecycleIndices` are reused** — `PlanExecutionStrategyBase` no longer fails when the action strategy for a plan step is already mounted on the entity; it reuses the existing mount instead of throwing a duplicate-mount exception.
- **Foreground sessions now fire `BeforeSave` hooks on full save** — `RequestSaveGame` previously serialized foreground entities without triggering `BeforeSave`, so hook-written data never reached the save file; background sessions already fired them.
- **`entity_set_data` reports parse failures** — a value that cannot be converted to an existing key's type now returns an error message and keeps the original value, instead of reporting success.
- **Level-switch checkpoints are marker-protected** — `WriteProgressOnlyToCurrent` / `WriteLevelPayloadOnlyToCurrent` now use the write-in-progress marker, so a crash between the two files leaves a state that readers reject instead of silently accepting a mixed generation.
- **`PersistentBlackboard` writes are backup-swapped** — crash between the old delete+rename steps no longer loses `system.json`; the previous version is kept in a `.bak.json` file and restored by `LoadFromDisk` when the primary is missing.
- **`PersistentRandom.NextFloat` stays in `[0, 1)`** — the raw-value upper bound could previously round up to exactly `1.0f` (~1-in-16-million chance per call).
- **`ObserverTopology.Mount` rollback guard** — prevents strategy reference-count corruption when `GetStrategy` throws before pool acquisition.
- **`GodotDirectoryOperations.Create` / `DeleteRecursive`** — error codes from Godot API calls are checked (fail-fast) instead of discarded.
- **`GodotFileOperations.Delete`** — error code from `DirAccess.RemoveAbsolute` is checked instead of discarded.
- **`SndDataManager.SetData` leaves no residual entry on conversion failure** — the value is converted before the dictionary slot is created, so a throwing adapter converter no longer leaves a default (null) data entry behind that would leak into serialized saves.
- **`GodotDirectoryOperations` enumerates and deletes hidden files** — `EnumerateFiles`/`EnumerateDirectories`/`DeleteRecursive` now include dot-prefixed files (`DirAccess.IncludeHidden`), so a leftover `.write_in_progress` marker (from an interrupted save write) is actually removed by directory cleanup instead of silently surviving and causing strict readers to reject the save. Save-file snapshot copies now also include hidden files under `extra/`.

- **Documentation examples now match the real API** — `ctx.RequestSaveGame`,
  `ctx.RequestKillEntity`, and `ctx.CloneTemplate` usages in docs were corrected to
  `ctx.Save.RequestSaveGame`, `entity.OwningSession.RequestKillEntity`, and
  `ctx.Template.CloneTemplate`.
- **Observer bindings are actually restored across save/load** — `SessionRun.LoadFromPayload` now restores bindings from the deserialized metadata instead of the (empty) live topology, so mounted observers resume firing after a reload. Previously the restore loop read the freshly-created topology and silently did nothing.
- **Session teardown unmounts observers** — quitting a session now fires `OnUnmounted` on all mounted observer strategies and unsubscribes their target data channels before strategies are released (previously observers were silently released without notification).
- **Session ids are validated** — `RequestSaveGame` / `RequestLoadGame` / `SetContinueTarget` reject ids outside `[A-Za-z0-9._-]` with `ArgumentException`, matching session/level key validation; ids with path separators previously created nested or escaped save directories.
- **Save format version is written and validated** — every save with user meta now records `origo.format_version` in `meta.map`; loading a save written by a newer framework version fails with an explicit error instead of mis-parsing.
- **Snapshots no longer contain the write-in-progress marker** — the transient marker was previously copied into the snapshot directory, falsely marking completed snapshots as interrupted writes.
- **`DataSourceNode.AsString`/`AsChar` fail fast on wrong shapes** — `AsString` throws on `Map`/`Array` nodes (previously returned `""`) and `AsChar` throws on empty text (previously returned `'\0'`), matching the `AsChar` shape-check precedent.
- **`DataSourceConverterRegistry.Read<T>`/`Write<T>` fall back along base-class/interface chains** — matching the non-generic paths and the documented behavior; previously only the exact type was looked up.
- **`IsSameEntityAs` degrades to name equality for unbound entities** — concrete entities throw from `OwningSession` before session binding; the comparison now treats that as "unbound" per its documented contract instead of crashing.
- **`ObserverTopology.Unmount` releases the pool reference even when `OnUnmounted` throws** — a throwing hook previously leaked the strategy reference count permanently.
- **Observer mounting rejects dead or cross-session targets** — mounting on a pending-kill entity, or across sessions (different scene hosts), now throws `InvalidOperationException`; cross-session mounts previously leaked subscriptions that teardown could not resolve.
- **Strategy registration rejects abstract types and duplicate indices** — registering an abstract strategy type (allowed through until first acquire) or re-registering an existing index now throws at registration time.
- **`PlanExecutionStrategyBase` writes a distinct failed status** — a plan terminated by failure now records `IntentStatusFailed` ("failed") instead of reusing the success status.
- **`PersistentRandom.NextInt32` removes modulo bias** — rejection sampling keeps the range uniformly distributed (the previous `% range` skewed small ranges).
- **`LogMessageBuilder` keeps context order explicitly** — context pairs are stored in a list (insertion order is now a documented contract instead of relying on dictionary behavior).
- **`FullMemorySndSceneHost` rolls back failed entity recovery** — a recovery exception now removes the half-initialized entity and releases its strategies before rethrowing (previously the broken entity stayed findable).
- **`EnumerateSaveIds` skips staging/backup directories** — `.tmp`/`.bak` leftovers from interrupted snapshots are no longer listed as save slots.
- **Level payload key/`LevelId` mismatch is rejected at write time** — writing a payload whose dictionary key differs from `LevelId` now throws instead of writing to the wrong directory.
- **`PathUtility.NormalizeDirectoryPath` handles backslashes** — consistent with `SaveFileHandle` path handling on Windows-style paths.
- **`SndMetaFluentBuilder` validates before constructing** — an invalid name no longer allocates a throwaway metadata object.
- **`GodotFileOperations.WriteAllText` checks the write result** — a failed `StoreString` now throws `IOException` instead of silently losing data.
- **`GodotSndManager` error logs no longer mask the original error** — entity creation/recovery failure paths guard against an unbound logger (previously a `NullReferenceException` replaced the intended error message).
- **`OrigoAutoHost` fails loudly after bootstrap failure** — frame driving after a failed `_Ready` throws instead of silently running without a runtime.
- **Foreground session state machines fire `OnPushAfterLoad` exactly once per restored layer after save/load** — a redundant second flush in the foreground-mount finalization previously re-fired the hook on every payload load.
- **The progress blackboard topology keeps restored background sessions after a full load** — the load path no longer overwrites the complete deserialized topology with a foreground-only value before background sessions are mounted; it re-solidifies the full live topology once all sessions are mounted.
- **`ProgressRun.Dispose` releases progress state machines and blackboard even when session teardown throws** — the disposed flag is committed and progress-level state is released in a `finally` block, mirroring `SessionRun.Dispose`.
- **Structurally invalid state-machine save files now fail the load** — a `session_state_machines.json` / `progress_state_machines.json` that is not an object with a `machines` array is rejected with an explicit error instead of silently clearing every machine.
- **Killing any entity now tears down its observer bindings before release** — `SessionRun.KillPending` no longer restricts observer teardown to bare `SndEntity` types; adapter wrapper entities (e.g. `GodotSndEntity`) are unmounted uniformly (`OnUnmounted` fires, the target data channel is unsubscribed, and the pool reference is released), closing a leak where a released observer strategy kept receiving `OnDataChanged` from a live target.
- **`PersistentRandom.NextInt32` stays within bounds for spans wider than `int.MaxValue`** — range arithmetic is done in `long`, so ranges like `NextInt32(-5, int.MaxValue)` no longer produce roughly half the results outside the requested range.
- **Benchmark metric lines are locale-independent** — `PerfReporter.EmitMetric` formats with the invariant culture, so `scripts/benchmark.sh` parses `BENCH|` lines identically on every machine locale instead of silently skipping the regression gates.
- **`DataSourceNode` canonical hashes escape structural characters in map keys** — keys containing `=`, `,`, `{`, `}`, `[`, `]`, quotes or backslashes no longer produce ambiguous encodings in the save idempotency hash.
- **`FullMemorySndSceneHost.RecoverFromMetaList` is all-or-nothing** — a failed batch load rolls back every entity created before the failure, matching the Godot adapter's staged loading.

## [0.0.8] - 2026-06-30

### Added

- **`ObserverStrategyBase`** — new first-class strategy base class (alongside LifecycleStrategyBase and ActiveStrategyBase). Provides three virtual hooks: `OnMounted`, `OnDataChanged`, `OnUnmounted`. Observer strategies are stateless, pooled, and auto-persisted across save/load.
- **`ISndObserverStrategyAccess`** — new entity interface: `MountObserverStrategy(targetName, observerIndex)` / `UnmountObserverStrategy(targetName, observerIndex)`. Supports both self-observation (targetName == entity.Name) and cross-entity observation.
- **`ObserveDataAttribute`** — declare data keys that an ObserverStrategy observes. Multiple attributes per class supported. Keys are extracted at pool registration time.
- **`StrategyMetaData.ObserverIndices`** — new serialization field storing observer binding topology (`[{targetName: [observerIndices]}]`) alongside `lifecycle_indices` and `active_indices` in save files. Observer bindings are automatically serialized and restored across save/load cycles, eliminating the need for manual AfterLoad re-subscription.
- **`DiffUtility`** — generic diff helper in `Origo.Core.Utility`: `Diff<T>(old, new) -> (added, removed)`.
- **`GridParser`** — coordinate string parser supporting `"x,z"` format and `JsonElement` input; returns `(int X, int Z)?`
- **`ISndEntity.EnsureStrategy()`** extension method — lazy strategy attachment with idempotency guard; checks a data key and only adds the strategy if no value is already set.
- **`ISndEntity.EnsureReplaceableStrategy()`** extension method — supports the `*_impl` replaceable-strategy pattern. Reads a configured override from entity data, falling back to a default strategy index, with idempotency guard.
- **Logger minimum level filtering** — `GodotLogger` and `TestLogger` accept a `MinimumLevel` parameter (default `Info`) to suppress `Debug`-level messages in production. `TestLogger` also exposes a settable `MinimumLevel` property for tests.
- **`PlanExecutionStrategyBase`** — intent-driven entity-level plan execution base class in `Origo.Core.Planning`. Manages subscription wiring, action strategy plug/unplug, plan advancement, and idle timing automatically. Users provide only `ResolveNextStep(intent, currentStep, failed, entity)` and `StepToActionIndex(stepType)`. Reduces AI scheduling boilerplate from ~250 lines to ~70.
- **TypedData generator diagnostics `ORIGOSG001`–`ORIGOSG004`** — the source generator now fails the build instead of silently degrading: when a system primitive is registered in an adapter `SndInlineTypes` group (`ORIGOSG001`), an unsupported value type is registered in the home assembly (`ORIGOSG002`), a registered kind falls outside the byte range `[1, 255]` (`ORIGOSG003`), or overlapping `SndInlineTypes` startKind ranges assign one kind byte to multiple types (`ORIGOSG004`). This prevents out-of-bounds inline registrations and silent kind collisions that would corrupt TypedData storage at runtime.
- **`Origo.SourceGeneration.Tests`** — dedicated test project that drives the TypedData source generator over in-memory compilations, verifying home/adapter output, the inline-vs-`_ref` storage model, the diagnostics, and generation determinism (Coverlet line coverage gate ≥ 85%). It also includes lenient performance benchmarks comparing the generated inline `TypedData` against an unoptimized boxing implementation across several value types and the `string` reference type; benchmarks are tagged `[Trait("Category","Benchmark")]` and run in a dedicated CI step (`scripts/benchmark.sh`), separate from the coverage-gated test run.
- **`ISndEntity.OwningSession`** — every entity exposes its owning `ISessionRun` via this non-null property, bound at creation time. Strategies reach their session (and other sessions via `OwningSession.SessionManager`) directly, without going through a global context lookup.
- **`ISessionRun.SessionManager`** — each session exposes its parent `ISessionManager`, enabling strategies to access cross-session operations via `entity.OwningSession.SessionManager.TryGet(key)`.
- **`ISessionRun` entity operations** — `FindByName(name)`, `GetEntities()`, `Spawn(meta)`, `SpawnMany(metaList)`, `RequestKillEntity(name)`. These provide a session-scoped entity operation facade, replacing the now-internal `SceneHost` property. `Spawn`/`SpawnMany` fire `AfterSpawn` lifecycle hooks (via `SndEntityFactory`); `CreateEntity` remains available on `ISndSceneHost` for framework-internal use without hooks.
- **SndEntity AfterLoad edge-case tests** — `AfterLoad_EmptyIndices_NoThrow` (entity with zero lifecycle strategies loads without error) and `AfterLoad_ThrowingStrategy_HookExceptionPropagates` (hook exceptions from `AfterLoad` propagate to the caller, upholding fail-fast).
- **TypedData source generator branch coverage tests** — home assembly with only reference types (verifies `GeneratAsMethods`/`GenerateTryGetMethods`/`GenerateImplicitConversions` early-return when no inline types exist); overlapping kind ranges with the same CLR type (verifies `RejectKindCollisions` same-type deduplication path).

### Changed

- **BREAKING: `ISndSessionAccess` and `ISndEntityOperations` removed from `ISndContext`** — the two role interfaces are deleted. `SessionManager` is now a standalone `public` member of `ISessionRun` (accessible via `entity.OwningSession.SessionManager`), not on `ISndContext`. `CurrentSession`, `IsFrontSession`, `RequestKillAll`, and `RequestKillEntity` are no longer part of the public `ISndContext` contract. Strategies that used `ctx.CurrentSession` should migrate to `entity.OwningSession`; `ctx.RequestKillEntity(name)` callers should use `entity.OwningSession.RequestKillEntity(name)`.
- **BREAKING: `ISndEntity` now requires a non-null `OwningSession` member** — every entity must have its owning session bound at creation time. Implementations of `ISndEntity` (including test stubs and adapter-level entities) must provide this property.
- **BREAKING: `ISessionRun.SceneHost` removed from the public interface** — session-level scene host access is no longer exposed to strategies. Code that previously accessed `ctx.CurrentSession.SceneHost.FindByName(name)` should instead call `entity.OwningSession.FindByName(name)` (same session) or `entity.OwningSession.SessionManager.TryGet(key)` (cross-session). `ISessionRun` now provides direct entity operation methods (`FindByName`, `GetEntities`, `Spawn`, `SpawnMany`, `RequestKillEntity`) that replace the corresponding `SceneHost.*` calls. The concrete `SessionRun.SceneHost` remains `internal` for framework-internal use only.
- **BREAKING: `SndWorld.CreateEntity` is now `internal`** — the entity factory takes a per-scene-host observer topology and is no longer part of the public API surface. Entities are still created through `ISndSceneHost` / `ISessionRun`; observer-strategy behavior (mount/unmount, cross-entity teardown, save/load of observer bindings) and the save-file format are unchanged. Observer bindings are tracked by a per-scene-host topology rather than per-entity, an internal architecture change with no effect on observer-strategy authoring.
- **BREAKING: `StrategyMetaData.EntityIndices` renamed to `LifecycleIndices`** — the C# property and its save-file JSON key `"entity_indices"` are now `LifecycleIndices` / `"lifecycle_indices"`, matching the concrete base class `LifecycleStrategyBase`. `SndMetaFluentBuilder.AddEntityStrategy` is now `AddLifecycleStrategy`. All existing save files and templates must be updated.
- **BREAKING: `EntityStrategyBase` renamed to `LifecycleStrategyBase`** — concrete strategy types must now be `sealed`. Registration rejects non-sealed, non-abstract types at startup with `InvalidOperationException`. This enforces the pool's singleton-sharing model and prevents accidental subclassing.
- **BREAKING: OrigoConsole no longer swallows command handler exceptions** — `ProcessPending()` now lets exceptions from command handlers propagate to the caller instead of logging at Warning level and publishing an error message. Console command handlers that throw will now surface bugs immediately during development.
- **ConsoleOutputChannel.Publish no longer drops subsequent listeners when one throws** — exceptions from individual listeners are caught so that all subscribers receive every published line; the first exception is re-thrown after the publish loop completes, preserving fail-fast while ensuring output is never silently lost to a single misbehaving subscriber.
- **ConsoleBridgeServer: all best-effort exception swallowing removed** — Dispose, AcceptLoop, and HandleConnection no longer silently catch and discard `IOException`/`ObjectDisposedException`/`SocketException`. Unrecoverable I/O errors now propagate.
- **ProgressRun.Dispose: exception swallowing removed** — `SessionManager.Clear()` and `DeleteCurrentDirectory()` errors during Dispose are no longer caught and logged at Warning; they now propagate to the caller.
- **SessionRun.ResetAfterLoadFailure: multi-step exception accumulation removed** — each cleanup step (state machine clear, entity release, scene remove, blackboard clear) now propagates immediately instead of accumulating `firstError` and wrapping in `AggregateException`.
- **SaveStorageFacade: SHA read fallback removed** — failing to read the existing `.payload.sha` file no longer falls back to `string.Empty` and unconditional overwrite; the error now propagates.
- **`LogMessageBuilder` format simplified** — `AddPrefix`/`AddSuffix` replaced by unified `AddContext`; output format changed from `[+ms] prefix=val | msg | suffix=val` to `[+ms] msg | key=val, key=val`.
- **Log tags standardized** — all components use `nameof(ClassName)` consistently instead of mixed string literals.
- **High-frequency log messages downgraded to `Debug`** — strategy pool create/release, entity lifecycle hooks (spawn/load/quit/dead), strategy manager add/remove, and per-strategy auto-registration messages no longer appear at `Info` level.
- **`OrigoRuntime` banner downgraded to `Debug`** — no longer outputs the multi-line banner at `Info` level.
- **Performance timing added to key operations** — `OrigoConsole` command processing, `SessionRun` create/dispose/load/persist, `ProgressRun` create/dispose, `SaveStorageFacade` write/snapshot, and `SessionManager` mount/destroy now include elapsed milliseconds in log output.
- **`TreatWarningsAsErrors` enabled solution-wide** — all projects now fail the build on compiler and analyzer warnings, making code-quality regressions a hard build failure rather than ignorable warnings.
- **Console command handlers for entity operations now require a foreground session** — `kill_all`, `snd_count`, and `spawn` no longer silently fall back to `ForegroundSceneHost` when no session is active. With no foreground session, `kill_all` and `spawn` return a clear error message; `snd_count` reports zero. This closes a side door left behind by the SessionManager refactoring.

- **BREAKING: `OrigoRuntime.ForegroundSceneHost` removed** — the `internal` property is deleted, and with it the entire `ForegroundSceneHost` cascade through `SystemRuntime`, `ProgressRuntime`, and `SessionManagerRuntime`. The adapter scene host now flows through `SystemParameters` → `SystemRuntime.AdapterSceneHost` → `ProgressRuntime.AdapterSceneHost` → `SessionManagerRuntime.AdapterSceneHost` → `SessionManager` (where it is stored and used exclusively for session creation). `OrigoRuntime` retains the host only via the narrow `GetAdapterSceneHost()` bootstrap method, which is called once by `SndContext`. Console handlers (`ConsoleCommandHelper`, GodotAdapter `PressButtonCommandHandler`, `TreeDebugCommandHandler`) no longer fall back to the removed property. The `ResetForeground` logic now accesses the scene through the current foreground session, not through a runtime-level property.

- **BREAKING: `SessionManager.CreateForegroundSession` and `CreateForegroundFromPayload` no longer accept an `ISndSceneHost` parameter** — `SessionManager` stores the adapter scene host at construction and uses it internally when creating foreground sessions. Callers (`ProgressRun.SessionLoading`) no longer thread the host from `ProgressRuntime` into session creation.

- **`SystemParameters` gains `AdapterSceneHost` field** — the adapter scene host is now a first-class system parameter, threaded through `SystemRuntime` → `ProgressRuntime` → `SessionManagerRuntime` → `SessionManager`.

- **BREAKING: `ISessionManager SessionManager` removed from `ISndContext` and `SndContext`** — the session manager is no longer part of the context interface or concrete class. Framework internals access `ProgressRun.SessionManager` directly. Strategies that need cross-session access must use `entity.OwningSession.SessionManager`. Tests access the session manager through `SndContext.Runtime.SessionManager` (via `InternalsVisibleTo`). This change closes the last remaining side door in the context interface: `ctx.SessionManager` allowed bypassing entity ownership, since the caller had to know the target session's key — `entity.OwningSession.SessionManager` intrinsically knows which session the entity belongs to.

- **BREAKING: `ProgressRun.ForegroundSession` removed** — `ProgressRun` no longer holds a forwarding property for `_sessionManager.ForegroundSession`. All internal callers (`SndContext`, `SessionLifecycle`, `RequireForegroundSession`) now dereference through `SessionManager` explicitly. Cross-layer holding of session state is eliminated.

- **`StubSndSceneHost` now implements `IOwningSessionBindable`** — stub entities created through `StubSndSceneHost.CreateEntity` / `RecoverFromMetaList` now have their `OwningSession` bound. `StubSndEntity.OwningSession` accepts a setter. Test strategies that receive `(ISndEntity entity, ISndContext ctx)` can now use `entity.OwningSession` rather than casting `ctx` to access the session manager.

- **`StrategyTestScenario` harness now binds `OwningSession` on test entities** — `BaseStrategyTestScenarioBuilder.Build()` sets `entity.OwningSession` to the foreground session after creation. `TestSessionRun.SessionManager` no longer throws — it receives a back-reference from `TestSessionManager` at construction.

- **BREAKING: `CurrentSession` and `IsFrontSession` removed from `SndContext`** — both properties are deleted. `IsFrontSession` remains available on `ISessionRun` via `entity.OwningSession.IsFrontSession`. The session can be accessed through `ctx.Runtime.SessionManager.ForegroundSession` (internal, for framework/test use). Test strategies that used `((SndContext)ctx).CurrentSession` to reach `SceneHost.FindByName` now use `entity.OwningSession.FindByName`.

- **`TestSceneHost` now implements `IOwningSessionBindable`** — consistent with `StubSndSceneHost` and `FullMemorySndSceneHost`. Entities created through `TestSceneHost.CreateEntity()` now have `OwningSession` bound.

- **`OrigoRuntime.SessionManager` changed from `internal` to `public`** — non-entity code (e.g. console command handlers in external assemblies) now has a public path to `ISessionManager`. Strategies should still use `entity.OwningSession.SessionManager`.
- **`GodotAdapter.Tests` coverage exclusions expanded** — `GodotFileSystem.cs`, `GodotSndBootstrap.cs`, and `CameraViewCommandHandler.cs` are now excluded from line coverage measurement. These files are thin passthrough delegates to Godot engine APIs with no independently testable logic.

### Removed

- **BREAKING: `SndRuntime` removed** — the public SND runtime facade is gone. Spawning (with `AfterSpawn` hooks) is now performed by `SndEntityFactory` / `ISessionRun.Spawn`, while frame drive and end-of-frame kill-pending orchestration moved to `SessionManager` / `SessionRun`. The save-file format and observer-strategy behavior are unchanged.
- **`ISndObservation`** — removed. The old cross-entity ObserveData/ObserveLifecycle API has been replaced by `ISndObserverStrategyAccess.MountObserverStrategy` / `UnmountObserverStrategy` with ObserverStrategy as a first-class strategy type.
- **`ISndEntityLifecycleAccess` / `EntityLifecycleEvent`** — removed. Lifecycle subscriptions via SubscribeLifecycle/UnsubscribeLifecycle on `ISndEntity` are no longer supported, and the accompanying `EntityLifecycleEvent` enum is removed along with them. Use ObserverStrategy with OnMounted/OnUnmounted instead.
- **`ISndDataAccess.Subscribe` / `Unsubscribe`** — removed. Self-data subscriptions must now use `MountObserverStrategy` with the entity's own name as the target.
- **BREAKING: `TypedData.Data` property** — removed. The public boxing accessor formed a bypass of the zero-boxing `TryGetXxx` and `TypedDataFactory<T>.TryExtract` read paths. For type-erased access, framework-internal callers (serialization, console debug) now use `TypedDataObjectConverter.ToObject` directly.
- **BREAKING: `TypedData(Type, object?)` constructor and `TypedData.FromObject` static factory** — removed. Construct TypedData values via explicit operators (`(TypedData)42`), `TypedDataFactory<T>.Create()`, or the `SndMetaFluentBuilder` convenience API. The deserialization path (`TypedDataConverter.Read`) now uses `TypedDataTypeMap.GetKindForType` + `TypedDataObjectConverter.FromObject` internally.
- **Dead code in `TypedDataGenerator.ExtractTypes`** — removed unreachable branch that matched a single `INamedTypeSymbol` constructor argument (`SndInlineTypes` always uses `params Type[]`, so the argument is always `TypedConstantKind.Array`).

### Fixed

- **`DataSourceNode.Dispose` and `BuildCanonicalString` now use iterative traversal** — prevents `StackOverflowException` on extremely deep or degenerate tree structures that can arise from runtime-generated data.
- **`GodotNodeHandle` name is now cached at construction** — prevents crashes when accessing `.Name` after the underlying Godot node has been freed externally. `Free()` and `SetVisible` now check `IsInstanceValid` before accessing the node.
- **`GodotPackedSceneNodeFactory` now caches loaded scenes** — avoids redundant disk I/O when the same `PackedScene` resource is instantiated multiple times.
- **`GodotSndManager.RemoveAllEntities` properly frees Godot nodes** — entities are now detached and freed before the internal list is cleared, preventing orphaned nodes in the scene tree.
- **`GodotPathResolver.GetParentDirectory` throws on root paths** — paths without a parent directory (e.g. `"/"`, `"res://"`) now throw `InvalidOperationException` instead of returning an empty string.
- **`OrigoDefaultEntry.Bootstrap` throws a descriptive error when Console is null** — replaces the null-forgiving operator with a runtime null check that produces a clear `InvalidOperationException`.
- **`PersistentRandom.NextInt32` validates its range** — calling it with `maxExclusive <= minInclusive` now throws `ArgumentOutOfRangeException` instead of throwing `DivideByZeroException` (when equal) or returning an out-of-range value (when inverted).
- **Archetype integer values no longer lose precision** — `.map` archetype values that exceed `int` range are now stored as `long` instead of being silently coerced to `float`. Integer parsing is also culture-invariant.
- **Snapshotting an existing save no longer risks losing it on failure** — overwriting a save slot now moves the old directory aside, renames the freshly built copy into place, and only then drops the backup, so the previous data is never deleted before the new data is durably in place.
- **`current/` is no longer left half-written when a save payload is incomplete** — the payload's active level is now validated before any file is written, so a payload missing its active level fails before touching `current/` instead of after writing the progress and meta files.
- **ConsoleBridge no longer corrupts output under concurrent writes** — when a client connects, the buffered backlog is now flushed while holding the writer lock, so it can no longer interleave with the live output broadcast on another thread.
- **`ConsoleBridgeServer` thread-safety hardening** — `_handleThread` creation is now performed inside the `_acceptLock` critical section, and `Start()` uses `Interlocked.CompareExchange` for its idempotency guard, closing races that could allow two concurrent Handle threads.
- **`ConsoleBridgeServer` accept loop no longer races with HandleConnection teardown** — `Monitor.Wait`/`Pulse` over the accept lock now coordinates the handoff between the accept loop and the handle-thread finally block, ensuring a newly accepted connection is not immediately closed because `_hasActiveClient` hasn't been cleared yet by the previous connection's teardown.
- **`ISndEntity.AddStrategy` is now atomic on failure** — if a strategy's `AfterAdd` hook throws, the strategy is removed from the entity and returned to the pool before the exception propagates, instead of leaving it half-attached and leaking its pool reference.
- **`Astar.FindPath` missing start bounds check** — the start position is now validated against `gridSize` before pathfinding begins, matching the existing endpoint validation.
- **`SndStrategyManager.RecoverStrategiesOnly` no longer silently drops non-`LifecycleStrategyBase` strategies** — recovering a non-lifecycle strategy in entity strategy slots now throws `InvalidOperationException` instead of silently releasing the strategy.
- **Active-strategy recovery no longer silently drops non-`ActiveStrategyBase` strategies** — loading an entity whose active-strategy slot references a non-`ActiveStrategyBase` strategy now throws `InvalidOperationException`, and any active strategies already acquired during the same recovery are rolled back so no half-initialized state remains.
- **`PersistProgress` now requires an active foreground session** — calling `PersistProgress` without a mounted foreground session now throws `InvalidOperationException` instead of silently writing a partially-empty session payload.
- **`SessionRun.Dispose` no longer throws `ObjectDisposedException` during BeforeQuit** — session resources remain accessible while BeforeQuit hooks run during teardown, via a two-phase flag (`_disposing` re-entrancy guard, `_disposed` set only after cleanup completes) with `try/finally` to guarantee entity removal even if a hook throws.

---

## [0.0.7] - 2026-06-11

### Added

- **`Origo.ConsoleBridge`** module — TCP remote console server (`ConsoleBridgeServer`) for external agent interaction; single-connection model with Accept + Handle threads; configurable via `ConsoleBridgeOptions` (default port 9876)
- **`Origo.SourceGeneration`** module — Roslyn incremental source generator for TypedData inline types; dual-mode architecture (Home / Adapter) via `SndInlineTypesAttribute`; generates `KindMap`, `AsXxx`/`TryGetXxx` accessors, `TypedDataFactory<T>`, and `ModuleInitializer` registration
- **`ISndFileAccess`** — role interface for strategy-scoped structured file I/O (5 members: `ReadFile`, `WriteFile`, `FileExists`, `ReadObject<T>`, `WriteObject<T>`)
- **`ISndArchiveFileAccess`** — archive-scoped file I/O role interface (6 members: adds `DeleteFile`); paths relative to archive's `extra/` subdirectory
- **`SndMetaFluentBuilder`** — fluent API for constructing `SndMetaData` with typed setters (`SetInt`, `SetFloat`, `SetDouble`, `SetLong`, `SetBool`, `SetString`, `SetBytes`, `SetNode`, `AddEntityStrategy`, `AddActiveStrategy`) and `From(SndMetaData)` factory
- **`SndArchetypeLoader`** — `.map`-based archetype loading with type inference order (int → float → bool → string); `TryLoad(ISndFileAccess, string)` and `ApplyAttributes(ISndEntity, Dictionary<string, string>)`
- **`GridCoordinateSystem`** — grid↔world coordinate conversion utilities (`GridToWorld`, `WorldToGrid` with `outOfBounds` detection)
- **`PersistentRandom`** — entity-scoped deterministic RNG with blackboard persistence; `InitSeed`, `TryNextInt32`, `NextInt32(min, max)`, `NextFloat`; customizable state key names
- **Generic `InvokeStrategy<TInput, TOutput>`** extension methods on `ISndEntity` — type-safe active strategy invocation eliminating manual JSON serialization boilerplate
- **`TryGetNumericExtensions`** — cross-numeric-type entity data reading (`TryGetNumeric`, `GetNumeric`); fallback order: float → int → long → double
- **`SndEntityNodeExtensions`** — adapter-layer Godot node access: `GetNativeNode(INodeHandle)` and `GetNodeFromSnd<TNode>(ISndEntity, string)`
- **`ISndEntityOperations`** — entity destruction API: `RequestKillEntity(string entityName)`, `RequestKillAll()`; entity marked immediately (`IsPendingKill = true`), physically destroyed at end-of-frame
- **Dynamic strategy management** — `ISndStrategyAccess.AddStrategy` / `RemoveStrategy` (passive) and `ISndActiveStrategyAccess.AddActiveStrategy` / `RemoveActiveStrategy` (active) with `AfterAdd` / `BeforeRemove` lifecycle hooks
- **Entity lifecycle batch orchestration** — `SpawnMany` interface for bulk entity spawning
- **TypedData generation for `Origo.GodotAdapter`** — adapter-layer inline type registration (`Vector2`, `Vector3`, `Transform2D`, `Transform3D`, `Color`, etc.) and converter/TypeMap registration via source-generated `ModuleInitializer`
- **`ISaveMetaContributor` registration** via `ISndSaveOperations.RegisterSaveMetaContributor` — supports both `ISaveMetaContributor` interface instances and `Func<SaveMetaBuildContext, IReadOnlyDictionary<string, string>>` delegate overloads
- **Console commands**: `entity_get_data <entity> <key>`, `entity_set_data <entity> <key> <value>` (with type inference preserving existing key type), `tree_debug <entity>` (Godot scene tree visualization)
- **`CommandHandlerBase`** / **`PressButtonCommandHandler`** — adapter-layer console command infrastructure with tests
- **Strategy Priority** (`StrategyIndexAttribute.Priority`, default 6205): all lifecycle hooks (Process, AfterSpawn, AfterLoad, BeforeRemove, BeforeSave, BeforeQuit, BeforeDead) execute in ascending priority order; same priority uses FIFO insertion order; `SndStrategyPool.GetPriority(string index)` query API; `SndStrategyManager.InsertSorted` maintains sorted order
- **Extended `NoiseMapGenerator`** capabilities for procedural content generation
- **Deferred entity cleanup** — end-of-frame entity destruction with extended type mapping support
- **Extensive new test coverage**: SND hot-path functional and performance tests, TypedData integration and performance tests, save metadata contributor integration tests, coverage gap elimination, internal type downcast removal, static state isolation

### Changed

- **`IFileSystem` eliminated from public API** — all file content I/O routed exclusively through `IDataSourceIoGateway` (`ReadTree` / `WriteTree`); zero-bypass Gateway enforcement; `MemoryFileSystem` remains public for tests/adapters
- **`INodeHandle.Native` removed** — DIP enforced in `ISndStateMachineAccess`; adapter-layer node access migrated to `SndEntityNodeExtensions`
- **`ISaveMetaContributor.Contribute`** return type changed to `IReadOnlyDictionary<string, string>` (immutable contract)
- **`ISndEntity` subscription methods redesigned** — improved `Subscribe` / `Unsubscribe` API with lifecycle observation support
- **Frame control, entity processing, and bootstrap delegated from adapter to Core** — `GodotSndManager` thinned to pure Godot scene-tree binding; `OrigoAutoHost` delegates orchestration to Core
- **Session lifecycle overhauled** — collision detection and session switch semantics redesigned; topology builder deduplicated
- **ConsoleBridge pipeline simplified** — thread safety hardened with bounded buffers; `OrigoConsole` refactored for Open/Closed Principle
- **Save subsystem I/O streamlined** — public interface contract tightened; runtime error handling hardened with transactional rollback guards
- **Adapter/Core layer boundary solidified** — strict SOLID principle enforcement; hook firing made internal; constants extracted and code deduplicated
- **`ISndContext` interface redesigned** — SHA-based duplicate save detection; deferred entity cleanup integration
- **`SndStrategyManager.Add()` and `Recover()`** use insertion sort; all lifecycle hook snapshots inherit priority ordering; `SerializeIndices` returns indices in priority order preserved across Save/Load roundtrips
- **API renames** to resolve analyzer warnings and remove suppressions (e.g., `SetValue` → renamed, `ConsoleInputBuffer` alignment, `DataSourceNodeKind` alignment)

### Fixed

- **ConsoleBridge deadlock** resolved — thread synchronization rewritten to prevent blocking on concurrent read/write
- **Entity discoverability during hooks** — entities now visible to queries during lifecycle callbacks; session topology integrity preserved across concurrent operations
- **Command handler base classes** made `public` (were incorrectly `internal`, preventing adapter-layer extension)
- **Original load error preserved** — framework no longer swallows the root-cause exception during failed save loads
- **Readonly field validation relaxed** — strategy stateless enforcement no longer rejects `readonly` fields (only writable instance fields flagged)
- **Duplicate Godot entry** in bootstrap pipeline fixed
- **Assembly version format** corrected for nightly builds (`0.0.7.0` instead of malformed format)

---

## [0.0.6] - 2026-05-24

### Added

- **FastNoiseLite** vendored library (`Origo.Core/Addons/FastNoiseLite/`) and **`NoiseMapGenerator`** for deterministic noise map generation, enabling procedural content generation in background sessions
- **`THIRD_PARTY_NOTICES.md`** — attribution for vendored FastNoiseLite library
- **`IDataSourceIoGateway` / `DataSourceIoGateway`** — unified DataSource file I/O routing layer that replaces the scattered `IDataSourceCodec` injection in `SndWorld`; routes `meta.map`, save payloads, and serialization through a single abstraction
- **`StrategyTestScenario`** fluent builder and **`StrategyTestContext`** test double for isolated entity strategy testing with configurable data, blackboards, templates, and lifecycle hooks — enables fast standalone strategy verification without spinning up a full runtime
- **`SndContextParameters`** — sealed parameter object replacing the 8-argument `SndContext` constructor; supports optional `ISaveStorageService`, `ISavePathPolicy`, and initial-storage override via `init`-only properties
- **`SystemParameters`** — internal record struct consolidating the 6 scattered `SystemRun` constructor parameters into a single immutable argument
- **`ISndSceneHost.ProcessAll(double delta)`** — new interface method for unified frame-update of all alive entities; implementations that do not manage process cycles default to no-op
- **`ISndContextAttachableSceneHost`** — interface allowing foreground `SessionRun` to bind its `SessionSndContext` into the scene host after construction
- **`ISaveStorageService.ReadLevelPayload(string levelId)`** — internal method exposing level payload reads through the storage abstraction
- **`Debug`** level added to `LogLevel` enum (was documented as supported but not implemented)
- **`SndWorld.IsStrategyRegistered(string index)`** and **`SndWorld.GetRegisteredStrategyIndices()`** — diagnostics surface for debugging strategy registration failures
- **`OrigoMeta`** record (`OrigoMeta.cs`) — lightweight metadata carrier exposing `Name`, `Version`, and `Banner` for project introspection; default banner is a simple emoticon
- **GitHub Actions `release.yml`** — tagged-release workflow that builds, tests, packs `Origo.Core` and `Origo.GodotAdapter` NuGet packages, and creates a GitHub Release with auto-generated notes
- **Godot adapter tests**: `GodotSndBootstrapTests`, `GodotFileSystemPathTests`, `GodotJsonConverterRegistryTests`
- **New Core test files**: `StrategyTestScenarioTests`, `SndContextWorkflowTests`, `NullSndContextExtendedTests`, `SessionSndContextExtendedTests`, `NullLoggerTests`, `SaveGamePayloadTests`, `LevelBuilderExtendedTests`, `StubSndEntityTests`, `LifecycleStrategyBaseTests`, `StateMachineStrategyBaseTests`, `BlackboardSerializerTests`, `SaveContextTests`, `SndSceneSerializerTests`, `SaveMetaMapCodecExtendedTests`, `ProgressRunSessionLoadingEdgeTests`, `ConcurrentActionQueueConcurrencyTests`, and others

### Changed

- **`SndContext`** constructor refactored: accepts `SndContextParameters` instead of 8 individual parameters; `RunWorkflow` pattern extracted to consolidate `BeginWorkflow`/`try`/`finally`/`EndWorkflow` across save/load operations
- **`SystemRun`** constructor now takes `SystemParameters` record struct instead of 6 scattered parameters
- **`SndWorld`** constructor replaced `IDataSourceCodec jsonCodec` + `IDataSourceCodec mapCodec` with a single `IDataSourceIoGateway`
- **Save I/O**: `meta.map` read/write routed through `IDataSourceIoGateway`; `SavePayloadReader` enforces `.write_in_progress` marker detection to fail fast on interrupted saves; `ReadLevelPayload()` exposed as `internal` via `ISaveStorageService`
- **`RandomNumberGenerator`** made stateless — all state embedded in returned seed for reproducibility; improved seed handling
- **Strategy stateless enforcement** unified across auto-discovery and manual registration paths; extended to detect writable instance properties (not only fields)
- **Test reorganization**: `IntegrationTests/`, `SystemRuntimeTests/`, `SessionRuntimeTests/`, `SessionManagerRuntimeTests/`, `ProgressRuntimeTests/` flattened into domain-aligned subdirectories (`Architecture/`, `Runtime/`, `Snd/`, `Save/`, etc.); deleted `Utils/KeyValueFileParser.cs` moved to `DataSource/`
- **Code quality**: 14 implementation types correctly made `internal`; all files reformatted; functions split to meet 50-line constraint including `ConsoleCommandParser.TryParse` (66→42), `SaveStorageFacade.SnapshotCurrentToSave` (57→32), `DataSourceFactory.CreateDefaultRegistry` (55→8), `StateMachineContainer.DeserializeFromNode` (53→14), `OrigoAutoHost.CreateRuntime` (52→35)
- **`NullSndContext`** mutation operations now throw `InvalidOperationException` instead of silently swallowing — fail-fast semantics for save/load/level-change ops
- **`SystemRuntime`** constructor uses `ISaveStorageService` directly instead of raw file-system primitives
- **`ProgressRun`** split into nested `SessionLifecycle` and `SaveCoordinator` to isolate mount, switch, and save orchestration
- **`FullMemorySndSceneHost`** derives from `StubSndSceneHost` to reduce duplication
- **Godot adapter renames**: `GodotPathHelper` → `GodotPathResolver`, `SaveStorageCommon` → `SaveStorageGatewayFactory`
- **README** and **README.zh-CN** rewritten as concise, synchronized integration-focused guides aligned with current architecture; XML doc caveats added for `TryGetData<T>`, `ISndSceneHost.Spawn()`, and `ProjectReference` bridge-class requirement

### Removed

- **`origo.active_level_id`** — consolidated into `origo.session_topology`; all session topology is now a single codec-managed key
- **`IRandom`** abstraction — `RandomNumberGenerator` is now directly consumed
- **`SessionManagerParameters`** — empty YAGNI record struct deleted
- **`Origo.Core.Utils`** namespace — types relocated to `DataSource` and `Scheduling`
- Selected redundant integration test files replaced by the reorganised test suite

### Fixed

- **Crash recovery**: stale `current/` directory is now deleted on startup (`ExecuteLoadMainMenuEntrySaveNow`) to prevent entity name conflicts from interrupted prior runs
- `SndEntity.Spawn` / `Load` now tolerates null `StrategyMetaData` (uses `?.Indices`), matching the nullable declaration and avoiding a null-reference crash
- **Transactional rollback guards** in `SessionRun`, `ProgressRun`, `SndStrategyManager`, and `StackStateMachine` prevent partial state leaks when load or acquire operations fail mid-way
- **`DataSourceNode` lazy expansion** commits atomically — child graph is built in a local structure and assigned only on success, avoiding half-applied mutations
- Save **write-in-progress marker** validated by `SavePayloadReader` before reading — prevents loading corrupted or half-written saves

### Security

- Save `.write_in_progress` marker enforcement prevents loading inadvertently corrupted saves after an interrupted write, reducing risk of irreversible data corruption

---

## [0.0.5] - 2026-04-12

### Added

- **Structured runtime containers** — three internal, single-responsibility holders replacing the old `RunDependencies` / `RunFactory` DI pattern:
  - `SystemRuntime` — system-layer container; holds objects shared across the entire application lifetime: `ILogger`, `IFileSystem`, `OrigoRuntime`, `ISaveStorageService`, `ISavePathPolicy`, and `SaveRootPath`; convenience accessors expose `SndWorld`, `SndRuntime`, `ISndSceneHost`, and `SystemBlackboard`
  - `ProgressRuntime` — progress-layer container built from `SystemRuntime`; narrows the exposed surface to only the dependencies `ProgressRun` and `SessionManager` need; carries `IStateMachineContext` and `ISndContext` in addition to the shared subset
  - `SessionManagerRuntime` — session-manager-layer container built from `ProgressRuntime`; adds `ProgressBlackboard` passed directly to avoid ordering hazards; provides convenience `JsonCodec` and `ConverterRegistry` accessors
- **`NullSndContext`** — Null Object implementation of `ISndContext` for pure unit-test scenarios; all members are safe no-ops; exposes a singleton `Instance`; used internally before any `ProgressRun` is active
- **`SessionSndContext`** — session-level `ISndContext` decorator that wraps a global context but pins `CurrentSession` to a specific `ISessionRun`; ensures entity strategies executing within a session see the correct session binding via `IsFrontSession` and `CurrentSession`
- **`ISndContextAttachableSceneHost`** — new interface allowing `SessionRun` to bind its `SessionSndContext` to the scene host after construction, so all strategy hooks on entities see the session-scoped context
- **`SessionTopologyCodec`** — internal static codec for the session topology string stored under `WellKnownKeys.SessionTopology`; serializes / deserializes named session descriptors (`key`, `levelId`, `syncProcess`) with explicit failure on malformed entries; format: `key=levelId=syncProcess,...`
- **Structured parameter records** for lifecycle construction — each run tier now receives an immutable record instead of a flat parameter list:
  - `ProgressParameters(string SaveId)` — identifies the save slot to load for `ProgressRun`
  - `SessionManagerParameters` — empty record reserved for the unified (Runtime, Parameters) construction pattern
  - `SessionParameters(string LevelId, IBlackboard SessionBlackboard, ISndSceneHost SceneHost, bool IsFrontSession)` — full construction context for `SessionRun`, including the front-session flag set immutably by `SessionManager`
- **`ISessionRun.IsFrontSession`** — new read-only boolean property indicating whether the session is the foreground session; value is determined by `SessionManager` at creation time and never changes
- **`ISndContext.CurrentSession`** and **`ISndContext.IsFrontSession`** — new properties exposing the session binding and front-session flag to strategy hooks and game code; global context returns the foreground session; `SessionSndContext` returns its pinned session
- **`ISessionManager.ProcessAllSessions(double delta, bool includeForeground = false)`** — unified session process API replacing `ProcessBackgroundSessions`; by default processes only background sessions; optionally includes the foreground session when `includeForeground` is `true`
- **Expanded and reorganised test suite**:
  - `IntegrationTests/ContextBoundaryTests` — verifies `SessionSndContext` delegation and `NullSndContext` safety
  - `IntegrationTests/CoverageBoostTests` — broad integration coverage across runtime components
  - `ProgressRuntimeTests/PlayStopPlayRoundTripTests` — full play-stop-play round-trip: `ProgressRun` serializes, disposes, rebuilds, and deserializes; asserts foreground identity preservation, per-session blackboard isolation, and tick-state retention
  - `ProgressRuntimeTests/SndContextEntryFlowTests` — validates `RequestLoadMainMenuEntrySave` mounts a foreground session and spawns entities from the entry JSON config
  - `SessionRuntimeTests/BackgroundSession/BackgroundSession_CreationWithCorrectFlagTests` — asserts `IsFrontSession == false` on background sessions
  - `SessionRuntimeTests/BackgroundSession/BackgroundSession_MultipleInstancesAllowedTests` — asserts multiple background sessions may coexist
  - `SessionRuntimeTests/BackgroundSession/BackgroundSession_StrategyContextReceivesBackgroundFlagTests` — asserts strategies in background sessions receive `IsFrontSession == false`
  - `SessionRuntimeTests/FrontSession/FrontSession_CreationWithCorrectFlagTests` — asserts `IsFrontSession == true` on the foreground session
  - `SessionRuntimeTests/FrontSession/FrontSession_StrategyContextReceivesFrontFlagTests` — asserts strategies in the foreground session receive `IsFrontSession == true`
  - `SessionRuntimeTests/FrontSession/FrontSession_UniqueConstraintValidationTests` — asserts that creating a second foreground session is rejected
  - Existing tests reorganised into `IntegrationTests/`, `ProgressRuntimeTests/`, `SessionManagerRuntimeTests/`, `SessionRuntimeTests/` subdirectories for clearer categorisation; `TestDoubles.cs` added as a shared test-double module

### Changed

- **`SndContext`** refactored constructor: builds `SystemRuntime` and `SystemRun` directly instead of delegating to `RunFactory`; `partial` modifier removed; no longer holds `EntryPointWorkflow`, `SaveGameWorkflow`, or a `_saveMetaContributors` list
- **`SessionRun`** constructor simplified: accepts `(SessionManagerRuntime, SessionParameters)` instead of six individual parameters; creates and stores a `SessionSndContext` to bind itself as `CurrentSession` for all strategies executing within the session
- **`ISndContext`** API simplified:
  - `RequestSaveGame(string newSaveId)` — `baseSaveId` and optional `customMeta` parameters removed
  - `RequestSaveGameAuto(string? newSaveId = null)` — optional `customMeta` parameter removed
  - `ListSavesWithMetaData()` removed — save metadata retrieval is no longer part of the context interface
  - `ClearContinueTarget()` removed
  - `CreateLevelBuilder(string levelId)` removed from the interface (functionality remains internal)
  - `RegisterSaveMetaContributor` overloads removed from the public interface
- **`OrigoAutoHost`** and **`OrigoDefaultEntry.Bootstrap`** updated to match the refactored `SndContext` and `OrigoRuntime` initialization APIs

### Removed

- **`RunDependencies`** — superseded by the three structured runtime containers (`SystemRuntime`, `ProgressRuntime`, `SessionManagerRuntime`)
- **`RunFactory`** — replaced by inline construction in `SndContext` and the individual run classes
- **`IProgressRun`**, **`ISystemRun`** — public lifecycle interfaces removed; internal runtime state is no longer exposed via interfaces
- **`IOrigoRuntimeProvider`** — abstraction removed
- **`EntryPointWorkflow`**, **`SaveGameWorkflow`** — workflow orchestration helpers removed; logic consolidated into `SndContext`
- **`DefaultSessionDefaultsProvider`**, **`ISessionDefaultsProvider`** — session-defaults abstraction removed
- **`SndContext.SaveMeta.cs`** partial — save-meta-contributor registration removed from the `ISndContext` public API
- **Console command handlers** removed from `Runtime/Console/CommandImpl/`: `AutoSaveCommandHandler`, `ChangeLevelCommandHandler`, `ContinueGameCommandHandler`, `ListSavesCommandHandler`, `LoadGameCommandHandler`, `SaveGameCommandHandler`
- **`LevelBuilderTests`** (flat file) — replaced by tests reorganised into the new subdirectory structure

---

## [0.0.4] - 2026-04-04

### Added

- **Full three-tier lifecycle runtime** — concrete interfaces and implementations for the `SystemRun` / `ProgressRun` / `SessionRun` hierarchy:
  - `ISystemRun` — holds the system blackboard and loads/continues a save slot into a `ProgressRun`
  - `IProgressRun` — holds the progress blackboard, `ISessionManager`, and process-level state machine container
  - `ISessionRun` — holds the session blackboard, scene access, and session-level state machine container
  - `SystemRun`, `ProgressRun`, `SessionRun` — concrete sealed implementations of the three lifecycle tiers
  - `ISessionManager`, `SessionManager` — KVP-based session lifecycle manager; creates, holds, serializes/deserializes, and destroys sessions; no architectural distinction between foreground and background sessions
  - `EmptySessionManager` — Null Object implementation used before any `ProgressRun` is active
  - `RunFactory` — internal DI factory that constructs all three run tiers from `RunDependencies`
  - `RunStateScope` — scoping container holding a run's `IBlackboard` and deferred scheduler reference
- **`OrigoRuntime`** — unified runtime entry point aggregating the SND subsystem and the system blackboard; exposes dual `ActionScheduler` queues for business-deferred and system-deferred work; drives `FlushEndOfFrameDeferred` at end of each frame
- **`OrigoAutoInitializer`** — reflection-based auto-initialization: scans loaded assemblies for `BaseStrategy` subclasses and registers them to the strategy pool; reads a JSON config array of `SndMetaData` to auto-spawn entities; skips system/Microsoft/Godot assembly prefixes
- **`SndWorld`** — unified SND entry point encapsulating the strategy pool (`SndStrategyPool`), type string mapping, DataSource converter registry, and JSON/Map codecs; exposes entity creation, serialization, and template resolution
- **`ISndContext`** — comprehensive facade interface for strategy hooks and game logic: three-tier blackboard access, session management, save/load/auto-save, level change, console registration, deferred action scheduling, and state machine access; does not expose internal framework details
- **`SndContext`** — full `ISndContext` implementation; orchestrates `OrigoRuntime`, `SystemRun` / `ProgressRun` / `SessionRun` lifecycles, `SndWorld`, and all built-in console commands; handles `ContinueGame`, `LoadGame`, `SaveGame`, `ChangeLevel`, `ClearEntities`
- **`SndRuntime`** — lightweight facade combining `SndWorld` and an `ISndSceneHost`; provides `Spawn`, `SpawnMany`, `SerializeMetaList`, `ClearAll`, and `FindByName` over the scene host
- **`LevelBuilder`** — fluent API for offline level construction using `StubSndSceneHost`; supports adding entities and session blackboard key-value pairs; produces a `LevelPayload` via `Build()` or commits directly to disk via `Commit()`; decoupled from concrete storage via `ISaveStorageService`
- **`StateMachineContainer`** — manages multiple named `StackStateMachine` instances keyed by string; lifecycle aligned with strategy pool reference counts; uses `IStateMachineContext` to remain compatible with both foreground and background sessions
- **`IStateMachineContext`** — minimal context interface exposing system/progress/session blackboards, scene access, and deferred schedulers for state machine strategy hooks; carries no foreground/background semantics
- **`SessionStateMachineContext`** — session-level adapter that binds an `IStateMachineContext` global with a specific session's `IBlackboard` and `ISndSceneAccess`; ensures foreground and background sessions have identical state machine hook semantics
- **In-memory scene infrastructure**:
  - `StubSndSceneHost` — pure in-memory `ISndSceneHost`; used by `LevelBuilder` and unit tests
  - `FullMemorySndSceneHost` — full-featured in-memory scene host creating real `SndEntity` instances via `SndWorld`; complete strategy lifecycle, data subscription, and `Process` support; used for background sessions created via `SndContext.CreateBackgroundSession`
  - `NullNodeFactory` — engine-free `INodeFactory` producing `NullNodeHandle` placeholders; used internally by `FullMemorySndSceneHost`
- **`MemoryFileSystem`** — pure in-memory `IFileSystem` implementation with full directory and file emulation; used for background levels, `LevelBuilder`, and unit tests
- **`INodeHost`** — internal abstraction for SND node container behavior: node recovery, query, release, and metadata export
- **Save storage abstraction layer**:
  - `ISaveStorageService` — abstract read/write service for save slots; decouples callers from concrete layout; supports current-directory writes, snapshot copies, progress JSON, level scenes, state machine snapshots, and metadata
  - `DefaultSaveStorageService` — default `ISaveStorageService` implementation backed by `IFileSystem` and `ISavePathPolicy`
  - `ISavePathPolicy` — pluggable path policy interface for all save-related directory and file paths
  - `DefaultSavePathPolicy` — default `ISavePathPolicy` implementation using `SavePathLayout` rules
  - `SavePathLayout` — internal static helper defining standard relative path constants and assembly rules (`current/`, `save_*`, `level_*`, `.write_in_progress`, etc.)
  - `SavePathResolver` — resolves full paths by combining a root with `ISavePathPolicy` outputs
  - `SavePayloadReader` — typed payload reader that deserializes progress, session blackboards, state machines, and SND scenes from a save directory
  - `SavePayloadWriter` — typed payload writer that serializes a `SaveGamePayload` into the `current/` directory layout
  - `SaveGamePayloadFactory` — assembles a `SaveGamePayload` from live scene and blackboard state
- **Save metadata pipeline**:
  - `SaveMetaBuildContext` — context object passed to `ISaveMetaContributor` implementations during meta-building
  - `DelegateSaveMetaContributor` — delegate-based `ISaveMetaContributor` for inline registration
  - `SaveMetaMerger` — merges contributions from multiple `ISaveMetaContributor` instances into a unified `meta.map` file
- **`LogMessageBuilder`** — structured log message builder with prefix/suffix key-value context and optional elapsed-milliseconds annotation; used internally for consistent log formatting
- **`ConcurrentActionQueue`** — thread-safe deferred execution queue; batches `Action` delegates and drains them in bulk; guards against infinite synchronous re-entrancy (internal)
- **`ActionScheduler`** — `IScheduler` implementation backed by `ConcurrentActionQueue`; host calls `Tick()` to drain queued actions
- **Strategy infrastructure**:
  - `BaseStrategy` — root abstract base for all strategy types; enforces stateless constraint (no instance fields) detected at registration time by `OrigoAutoInitializer`
  - `LifecycleStrategyBase` — entity strategy base class with full lifecycle hooks: `Process`, `AfterSpawn`, `AfterLoad`, `AfterAdd`, `BeforeRemove`, `BeforeSave`, `BeforeQuit`, `BeforeDead`
  - `SndStrategyManager` — internal per-entity strategy set manager; drives all lifecycle callbacks
- **Godot adapter — bootstrap infrastructure**:
  - `OrigoAutoHost` — Godot `[GlobalClass]` node implementing `IOrigoRuntimeProvider`; creates a new `OrigoRuntime` or binds to an existing host via `HostPath`
  - `OrigoDefaultEntry` — default entry-point node extending `OrigoAutoHost`; delegates full initialization to `OrigoAutoInitializer` with Godot-specific skip prefixes; exports `ConfigPath`, `SceneAliasMapPath`, `SndTemplateMapPath`, `SaveRootPath`, `InitialSaveRootPath`, and `AutoDiscoverStrategies`
  - `OrigoConsolePump` — Godot node that pumps console input from a UI source into `OrigoConsole` on each frame
  - `GodotSndBootstrap` — static helper binding `GodotSndManager` runtime dependencies and context in a single call
  - `GodotSndManager` — Godot `Node`-backed `ISndSceneHost` that manages `GodotSndEntity` nodes in the scene tree
  - `GodotSndEntity` — Godot `[GlobalClass]` node wrapping Core's `SndEntity`; binds Core strategy lifecycle to Godot's `_Process` / `_Ready` / `_ExitTree` callbacks
  - `GodotPackedSceneNodeFactory` — `INodeFactory` that instantiates a Godot `PackedScene` and mounts it under a parent node
  - `GodotJsonConverterRegistry` — one-stop registration of all Godot built-in type mappings (`Vector2`, `Vector3`, `Transform2D`, `Transform3D`, `Color`, `Rect2`, `Quaternion`, `Basis`, etc.) and DataSource converters
  - `GodotFileSystem` refactored into three focused classes: `GodotFileOperations`, `GodotDirectoryOperations`, `GodotPathHelper`
- **Extensive new test coverage** (40+ test classes):
  - `AutoInitializerGuardTests` — strategy registration guard and stateless enforcement
  - `BackgroundSessionTests` — full lifecycle of background sessions (create, process, save, load, dispose)
  - `ConsoleTests` — console command parsing, routing, and output channel
  - `EmptySessionManagerTests` — Null Object session manager contract
  - `EntityAndSerializationExtendedTests` — extended entity data, node, and strategy serialization
  - `ForegroundBackgroundContractTests` — contract parity between foreground and background sessions
  - `JsonAndMappingsTests` — JSON codec and `TypeStringMapping` round-trips
  - `LevelBuilderTests` — `LevelBuilder` fluent API, `Commit`, and `Build`
  - `LifecycleRunsTests` — `SystemRun` / `ProgressRun` / `SessionRun` lifecycle state transitions
  - `MemoryFileSystemTests` — `MemoryFileSystem` read/write/rename/delete contract
  - `NullNodeFactoryTests` — `NullNodeFactory` and `NullNodeHandle` contract
  - `PersistentBlackboardTests` — `PersistentBlackboard` read/write/persist contract
  - `RandomAndStateMachine.ContainerTests` — `StateMachineContainer` create/get/persistence
  - `RandomAndStateMachine.SessionAndAdapterTests` — session-level state machine adapter
  - `RandomAndStateMachine.StringStackTests` — `StackStateMachine` string-key push/pop/peek
  - `RandomNumberGeneratorTests` — XorShift128+ determinism and distribution
  - `SaveMetaMergerTests` — multi-contributor metadata merge
  - `SavePathPolicyContractTests` — `ISavePathPolicy` path composition contracts
  - `SaveSystemExtendedTests` — extended save/load round-trips across all payload components
  - `SchedulingAndTypeMappingTests` — `ActionScheduler` tick behaviour and type mapping
  - `SessionDecouplingTests` — session isolation (independent blackboards, entity sets, state machines)
  - `SessionManagerTests` — session manager create/get/destroy/serialize lifecycle
  - `SndContextChangeLevelContractTests` — `ChangeLevel` contract and scene transition
  - `SndContextContinueContractTests` — `ContinueGame` contract
  - `SndContextDeferredExecutionTests` — deferred action scheduling and flush
  - `SndContextFlowTests` — full new-game and load-game flow through `SndContext`
  - `SndContextListSavesContractTests` — `ListSaves` enumeration contract
  - `SndContextLoadGameContractTests` — `LoadGame` contract
  - `SndContextSaveGameContractTests` — `SaveGame` contract
  - `SndEntityAfterLoadTests` — `AfterLoad` hook invocation on deserialized entities
  - `SndEntityAndAutoInitializerTests` — entity creation via `OrigoAutoInitializer`
  - `SndWorldAndDiscoveryCoverageTests` — strategy discovery and `SndWorld` coverage
  - `SpawnTemplateCommandHandlerTests` — `SpawnTemplateCommandHandler` integration
  - `StrategyPoolAndRuntimeTests` — strategy pool reference counting and runtime integration
  - `SystemBlackboardPersistenceTests` — system blackboard persist/restore across runs
  - `UtilityTests` — `ConcurrentActionQueue`, `KeyValueFileParser`, and other utilities

### Changed

- `GodotFileSystem` decomposed into `GodotFileOperations`, `GodotDirectoryOperations`, and `GodotPathHelper` for improved separation of concerns
- Save storage responsibility separated: `SaveStorageFacade` now coexists with the new `ISaveStorageService` / `DefaultSaveStorageService` abstraction used by the lifecycle runtime, enabling pluggable storage backends for testing and non-Godot environments
- `SndStrategyPool` integrated with `SndStrategyManager` for per-entity lifecycle dispatch
- `StackStateMachine` wired through `StateMachineContainer` for keyed multi-machine management

---

## [0.0.3] - 2026-03-31

### Added
- **DataSource abstraction system** — a new tree-based data representation layer for structured data access and conversion:
  - `DataSourceNode`, `DataSourceNodeKind`, `DataSourceFactory`
  - `DataSourceConverter`, `DataSourceConverterRegistry`, `IDataSourceCodec`
  - Codecs: `JsonDataSourceCodec`, `MapDataSourceCodec`
  - Converters: `DomainConverters`, `PrimitiveConverters`, `TypedDataConverter`
- **Expanded console command system** — 13 new command handlers covering all major runtime operations:
  - `AutoSaveCommandHandler` (`auto_save`)
  - `BlackboardGetCommandHandler` (`bb_get`)
  - `BlackboardKeysCommandHandler` (`bb_keys`)
  - `BlackboardSetCommandHandler` (`bb_set`)
  - `ChangeLevelCommandHandler` (`change_level`)
  - `ClearEntitiesCommandHandler` (`clear_entities`)
  - `ContinueGameCommandHandler` (`continue_game`)
  - `FindEntityCommandHandler` (`find_entity`)
  - `HelpCommandHandler` (`help`)
  - `ListSavesCommandHandler` (`list_saves`)
  - `LoadGameCommandHandler` (`load_game`)
  - `SaveGameCommandHandler` (`save_game`)
  - `ConsoleCommandHandlerBase` — abstract base class for all command handlers
- New abstractions: `IOrigoRuntimeProvider`, `ISndSceneHost`, `IStateMachine`, `INodeHandle`
- `OrigoJson` — unified JSON serialization utilities
- `BlackboardSerializer` — refactored blackboard serialization
- `WellKnownKeys` — well-known save key constants
- `SaveMetaDataEntry`, `ISaveMetaContributor` — structured save metadata
- `NodeMetaData`, `DataMetaData`, `SndMetaData` — explicit metadata structures for entity components
- `TypedData` — type-aware data value wrapper
- `StrategyIndexAttribute` — attribute for strategy indexing
- `StateMachinePersistenceModels` — persistence model for state machines
- `GodotDataSourceConverters`, `GodotLogger`, `GodotNodeHandle` — Godot adapter additions
- Architecture guardrail tests (`AdapterArchitectureGuardrailTests`, `CoreArchitectureGuardrailTests`)
- New tests: `DataSourceTests`, `ConsoleCommandExtendedTests`, `TypeStringMappingTests`

### Changed
- Refactored `ConsoleCommandParser` and `ConsoleCommandRouter` with improved command dispatching
- `ConsoleCommandInvocation` renamed to `CommandInvocation`
- Random module relocated to `Origo.Core/Random/RandomNumberGenerator.cs`
- State machine refactored with new `StateMachinePersistenceModels`; `StateMachineDataKeys` replaced by `WellKnownKeys`
- `SndSceneJsonSerializer` renamed to `SndSceneSerializer`
- Updated README with expanded documentation

### Removed
- Legacy Godot serialization files: `GodotJsonPropertyNames`, `GodotJsonReaderStrict`, `GodotMiscConverters`, `GodotTransformConverters`, `GodotVectorConverters`
- Old Snd JSON converters: `DataMetaDataJsonConverter`, `SndMetaDataJsonConverter`, `StrategyMetaDataJsonConverter`, `TypedDataJsonConverter` (replaced by unified converters)
- `StateMachineStrategyEntityAdapter` (functionality integrated elsewhere)
- `SaveStorageAndPayloadTests` (replaced with more targeted tests)

---

## [0.0.2] - 2026-03-30

### Added
- New abstractions: `ISndDataAccess`, `ISndNodeAccess` for typed component access on entities
- `NullLogger` — no-op logger implementation
- `RunDependencies` — lifecycle dependency injection container
- `SndDefaults` — default configuration values
- `EntryPointWorkflow`, `SaveGameWorkflow` — orchestration helpers for common game flows
- `BclTypeNames` — BCL type name mapping for serialization
- `KeyValueFileParser` — configuration file parser
- `SndTemplateResolver` — entity template resolution
- Godot adapter serialization infrastructure: `GodotEngineTypeNames`, `GodotJsonPropertyNames`, `GodotJsonReaderStrict`
- New test coverage: `DataObserverManagerTests`, `ExtendedCoverageTests`, `StrategyPoolTypeSafetyAndExtensionTests`, `TechnicalDebtFixTests`, `SaveMetaMapCodecTests`, `SaveStorageAndPayloadTests`
- Chinese documentation (`README.zh-CN.md`)
- MIT License (`LICENSE`)
- CI workflow (`.github/workflows/ci.yml`)
- `.editorconfig` for consistent code style

### Changed
- Blackboard API: `ExportAll()` renamed to `SerializeAll()`, `ImportAll()` renamed to `DeserializeAll()`
- `IFileSystem` extended with `Rename()` and `DeleteDirectory()` methods
- `INodeFactory.Create()` now returns non-nullable `INodeHandle` (previously `INodeHandle?`)
- `ISndEntity` and related interfaces updated with improved component access patterns
- `ConsoleCommandParser` improved for robust command tokenisation
- `TypedDataJsonConverter` and `StrategyMetaDataJsonConverter` enhanced for better type mapping
- `Directory.Build.props` centralised project-wide build settings (nullable, analysers)
- Project file cleaned up — duplicate `TargetFramework`/`Nullable` properties removed from `Origo.Core.csproj`

### Removed
- `IClock` abstraction — time handling delegated to the scheduler
- `SaveFormat` — format handling simplified
- `SaveSnapshotService` — snapshot logic integrated into `SaveStorageFacade`
- `GodotScheduler` — scheduling moved to adapter configuration
- Partial `SndContext` files (`ActiveSaveState`, `Entry`, `SaveFlow`) — consolidated into `SndContext.cs`

### Fixed
- Strategy pool now enforces fail-fast type checking for type safety

---

## [0.0.1] - 2026-03-26

### Added
- Initial release of **Origo** — a game architecture framework targeting .NET 8 with a first-party Godot 4 adapter
- **SND entity model** — Data, Node, and Strategy component architecture for game entities
- **Three-layer lifecycle system**: `SystemRun`, `ProgressRun`, `SessionRun`
- **Typed blackboards** (`IBlackboard`) with `TypedData` serialization support
- **Slot-based save system** with `SaveMetaMapCodec`, `SaveMetaMerger`, `SaveStorageFacade`, `SaveSnapshotService`
- **Persistent blackboard** (`PersistentBlackboard`) for cross-session data persistence
- **Stack state machine** (`StackStateMachine`, `StateMachineStrategyBase`, `StateMachineStrategyEntityAdapter`)
- **Strategy pool** (`SndStrategyPool`) for stateless strategy management
- **Built-in console system** with `SndCountCommandHandler` and `SpawnTemplateCommandHandler`
- **Deterministic RNG** (`RandomNumberGenerator`) using XorShift128+ algorithm
- **Data observer manager** (`DataObserverManager`) for reactive data-change notifications
- **Godot 4 adapter** with file system, scheduling, serialization, and entity factory implementations
- Core abstractions: `IBlackboard`, `IClock`, `IFileSystem`, `INodeFactory`, `IScheduler`, `ISndEntity`, `ISndSceneAccess`, `ISndStrategyAccess`, `ISndDataAccess`, `ISndNodeAccess`
- Comprehensive test suite covering lifecycle, save/load, strategies, state machines, and serialization
