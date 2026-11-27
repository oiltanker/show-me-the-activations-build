# Status — Show Me the Activations

**Stage: v1.0.0 built, user-tested, and ready for publishing.**
Last updated: 2026-11-27.

## Release state

- Display name: **Show Me the Activations**
- Mod ID: `Oiltanker.ShowMeTheActivations`
- Version: `1.0.0`
- Package: `show-me-the-activations-1.0.0.zip`
- Workshop ItemId: `3846721390`
- Thumbnail: `thumbnail.png` at the mod/package root
- Dependencies: Harmony `>= 2.3.0`, Mod Settings `>= 1.1.1.0`
- Localization: `enUS` only; other languages fall back to English and log missing-key notices.
- `STATUS.md` and `workshop_data.json` are local and excluded from the package.

## Development summary

- `Grouped` (default): building display name + the absolute `(CyclesUntilCountdownActivation,
  DaysUntilActivation)` pair. Identical schedules share a row; different countdowns stay
  separate. Keys are recomputed when an activator is retimed.
- `ByType`: the same building-type key with the schedule removed (`Base`). Aggregates every
  active warning of that building type, shows the soonest countdown and total count, and click
  cycles that type.
- `MergeAll`: one shared row for all activation warnings, soonest countdown plus total count;
  click cycles all activators, soonest first.
- `Separate`: one unique row per activator.
- `Vanilla`: `Base`, using vanilla's earliest-only visible list.
- Aggregate rows sort by `StatusValueGetter()` (true time remaining) with stable registration
  order as tiebreak.
- Mode changes re-key the aggregator and prune stale rows, roots, blinking state, blinker queue
  entries and selector history. Rows with empty status lists are pruned too.
- Retiming: `SetCyclesUntilCountdownActivation` / `SetDaysUntilActivation` rebuild immediately;
  `Load` (undo/redo) and `DuplicateFrom` (duplicate settings) request one coalesced rebuild on the
  next `UpdateSingleton` postfix.
- Aggregate results are cached per `DataVersion`; the `_allStatuses` dictionary reference is
  cached per aggregator. Registration order and retime bookkeeping are compacted.

## Verification

User-tested v1.0.0 in game. Checked modes, counts, cycling, mode changes and row cleanup.
Optional edge checks remain for Map Editor retiming, undo/redo and duplicate-settings, plus
non-English fallback labels.

## Building-type matching

`Group by building type` uses the alert's own building-type key: localized building name plus the
game's countdown pattern. That is exactly the key vanilla uses for its own grouping, so Water
seep and Badwater seep remain separate and Unstable core has its own row. No name parsing or
category table is involved. `Original game grouping` uses the same key but keeps vanilla's
earliest-only visible list.

## What the mod does

- `StatusInstanceFactory.CreateDynamicStatus` postfix registers a `WarningDescriptionInfo`
  (base description, mode keys, stable order, activator) per activation warning.
- `StatusInstance.get_AlertDescription` postfix returns the current mode key.
- Mode keys:
  - `Grouped` (default): building display name + schedule pair, recomputed on retime.
  - `Separate`: unique invisible suffix per instance.
  - `ByType`: base description (one key per building type).
  - `MergeAll`: one shared localized label + countdown pattern.
  - `Vanilla`: base description (per building type).
- `DynamicStatusAggregator.AddStatus` prefix uses the registry key (Mono may inline the
  `AlertDescription` getter at the original call site).
- `DynamicStatusAggregator.TryGetStatusData` / `GetVisibleStatuses` postfixes, in `ByType` and
  `MergeAll`, report all active statuses sorted by `StatusValueGetter()` then stable order. This
  gives the true count and full click cycling.
- `DynamicStatusAlertFragment.OnStatusAlertAddedEvent` prefix uses the registry key;
  `UpdateAlertFragment` postfix recreates missed rows and prunes stale ones.
- `StatusAlertFragmentRow.GetAlertText` postfix strips the invisible key marker.
- `ActivationWarningStatus.Awake` postfix captures `ILoc` for the merged label.
