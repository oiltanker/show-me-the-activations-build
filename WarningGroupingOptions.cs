using System.Threading;
using Timberborn.Localization;
using Timberborn.StatusSystem;

namespace ActivationWarningGroups {
  public enum WarningGroupingMode {
    // One row per building type + absolute activation time. Distinct countdowns stay visible,
    // identical activation times share a row (count > 1).
    Grouped = 0,
    // Every activator gets its own row.
    Separate = 1,
    // One row per building type (water seep, badwater seep, unstable core, ...). Shows the
    // soonest countdown, the total count of that type, and cycles that type on click.
    ByType = 2,
    // All activation warnings share one row. Shows the soonest countdown and the total count;
    // clicking cycles through every activator, soonest first.
    MergeAll = 3,
    // Unmodified game behaviour: soonest countdown per building type only.
    Vanilla = 4
  }

  internal static class WarningGroupingOptions {
    public static WarningGroupingMode ModeValue = WarningGroupingMode.Grouped;

    // Captured by the DynamicStatusAggregator.UpdateSingleton patch so the setting can
    // re-group already-registered warnings immediately.
    public static DynamicStatusAggregator Aggregator;

    // Captured from ActivationWarningStatus.Awake, before any warning registers. Used for
    // the merged-row label.
    public static ILoc Loc;

    // Built from the game's own countdown pattern on first registration. Every MergeAll row
    // shares this key.
    public static string MergedAlertFormat = "All activation warnings: {0} days";

    // Bumped whenever the aggregator data can change. The aggregate row cache is rebuilt once
    // per version instead of once per UI query.
    public static long DataVersion;

    public static void BumpDataVersion() {
      Interlocked.Increment(ref DataVersion);
    }

    // Coalesces Grouped-key rebuilds for bulk paths (load, undo/redo, duplicate settings) into
    // one recompute + re-key on the next aggregator update.
    private static int _groupedKeyRebuildRequested;

    public static void RequestGroupedKeyRebuild() {
      Interlocked.Exchange(ref _groupedKeyRebuildRequested, 1);
    }

    public static bool ConsumeGroupedKeyRebuild() {
      return Interlocked.Exchange(ref _groupedKeyRebuildRequested, 0) == 1;
    }
  }
}
