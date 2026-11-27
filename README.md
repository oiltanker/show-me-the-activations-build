# Show Me the Activations — source tree

Local Timberborn mod that changes how dormant/timed activation warnings are grouped in the
alert panel, with a dropdown in **Mod Settings**.

## Modes

- `Group by building type` — one row per building type (Water seep, Badwater seep, Water
  source, Badwater source, Badtide drain, Unstable core). Shows the soonest activation and the
  total count; clicking the row cycles through every activator of that type.
- `Group by building type and start time` (default) — one alert row per building type and
  absolute activation time. Different countdowns stay visible; identical activation times share
  a row with a count.
- `One row per building` — every activator gets its own row.
- `Merge all warnings` — one shared row for all activation warnings, showing the soonest
  countdown and the total count. Clicking the row cycles through every activator, soonest first.
- `Original game grouping` — one row per building type, soonest countdown only.

Changing the mode re-keys visible warnings immediately.

## Building-type matching

`Group by building type` uses the alert's own building-type key: the localized building name
plus the game's countdown pattern. That is the same identity vanilla uses to group warnings, so
Water seep and Badwater seep stay separate, and Unstable core has its own row. No name parsing
or category table is involved. The row aggregates every active warning of that type, shows the
soonest countdown and the total count, and clicking cycles that type.

`Original game grouping` uses the same key but keeps vanilla's earliest-only visible list.

## What it patches

- `StatusInstanceFactory.CreateDynamicStatus` postfix — registers a mode-independent base
  description plus precomputed mode keys per activation warning.
- `DynamicStatusAggregator.AddStatus` prefix and
  `DynamicStatusAlertFragment.OnStatusAlertAddedEvent` prefix — use the current mode key
  instead of `StatusInstance.AlertDescription` (Mono may inline that getter).
- `StatusInstance.get_AlertDescription` postfix — fallback to the current mode key.
- `DynamicStatusAggregator.TryGetStatusData` / `GetVisibleStatuses` postfixes — for
  `Group by type` and `Merge all warnings`, report every active status (ordered by true time
  remaining) so the row count is the true total and the click selector cycles all of them.
  Results are cached per data version.
- `DynamicStatusAggregator.UpdateSingleton` / `AddStatus` / `RemoveStatuses` — bump the cache
  version.
- `TimedComponentActivator.SetCyclesUntilCountdownActivation` / `SetDaysUntilActivation` —
  recompute the `Grouped` keys and re-key the panel after map editor retiming.
- `TimedComponentActivator.Load` / `DuplicateFrom` — request a coalesced `Grouped` rebuild for
  undo/redo and duplicate-settings paths that bypass the setters.
- `StatusAlertFragmentRow.GetAlertText` postfix — strips the invisible U+200B/U+200C key suffix
  from the rendered text.
- `DynamicStatusAlertFragment.UpdateAlertFragment` postfix — creates rows whose
  `DynamicStatusAlertAddedEvent` was missed and prunes rows/state for missing or empty keys.
- `DynamicStatusAggregator` constructor postfix + `UpdateSingleton` prefix — capture the live
  aggregator for re-keying, including after a scene change.
- `ActivationWarningStatus.Awake` postfix — captures `ILoc` for the merged label.

## Settings integration

`WarningGroupingSettings : ModSettingsOwner` (`ModId = Oiltanker.ShowMeTheActivations`)
registers a `LimitedStringModSetting` (dropdown). It is bound by
`WarningGroupingSettingsConfigurator` in Game/MainMenu/MapEditor contexts. Labels live in
`localizations/enUS.csv`.

Requires **Mod Settings** (`eMka.ModSettings >= 1.1.1.0`) and **Harmony** (`>= 2.3.0`).

Labels ship in `enUS` only. Other languages fall back to the English labels and the game logs
one missing-key notice per label; this is informational and does not affect behaviour. Add
translated CSVs under `localizations/` to silence those notices.

## Build

```bash
python build.py            # compile only
python build.py --deploy   # compile + install + build mod.io zip
```

`--deploy` installs into `../show-me-the-activations/` and writes
`show-me-the-activations-<manifest Version>.zip` next to this script (currently
`show-me-the-activations-1.0.0.zip`). The zip has `version-1.1/` at its root and omits
`STATUS.md` and `workshop_data.json`.

Requires .NET SDK 8 (detected at `~/dotnet-sdk` first). Mod Settings is auto-detected from the
Steam Workshop; override with `--modsettings-dir`.

