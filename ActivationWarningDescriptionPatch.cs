using System.Collections.Generic;
using System.Collections.Immutable;
using System.Reflection;
using HarmonyLib;
using Timberborn.ActivatorSystem;
using Timberborn.Localization;
using Timberborn.SingletonSystem;
using Timberborn.StatusSystem;

namespace ActivationWarningGroups {
  [HarmonyPatch(typeof(StatusInstanceFactory), nameof(StatusInstanceFactory.CreateDynamicStatus))]
  internal static class ActivationWarningDescriptionPatch {
    private static void Postfix(StatusSubject statusSubject, StatusInstance __result) {
      if ((object)__result == null || statusSubject == null) {
        return;
      }
      if (statusSubject.GetComponent<ActivationWarningStatus>() == null) {
        return;
      }
      WarningDescriptionRegistry.Register(__result, statusSubject);
    }
  }

  // The aggregator and the alert UI read AlertDescription through this getter. Returning the
  // key for the current mode makes an in-game setting change affect existing warnings.
  [HarmonyPatch(typeof(StatusInstance), "get_AlertDescription")]
  internal static class AlertDescriptionGetterPatch {
    private static void Postfix(StatusInstance __instance, ref string __result) {
      if ((object)__instance == null) {
        return;
      }
      if (WarningDescriptionRegistry.TryGet(__instance, out WarningDescriptionInfo info)) {
        __result = info.ForMode(WarningGroupingOptions.ModeValue);
      }
    }
  }

  // The merged-row label needs the game's localizer. ActivationWarningStatus.Awake runs
  // before the status registers, so this is always populated in time.
  [HarmonyPatch(typeof(ActivationWarningStatus), "Awake")]
  internal static class ActivationWarningLocPatch {
    private static readonly FieldInfo LocField =
      typeof(ActivationWarningStatus).GetField("_loc", BindingFlags.Instance | BindingFlags.NonPublic);

    private static void Postfix(ActivationWarningStatus __instance) {
      if (WarningGroupingOptions.Loc == null && LocField != null) {
        WarningGroupingOptions.Loc = LocField.GetValue(__instance) as ILoc;
      }
    }
  }

  [HarmonyPatch(typeof(DynamicStatusAggregator), MethodType.Constructor, new[] { typeof(EventBus) })]
  internal static class AggregatorConstructorPatch {
    private static void Postfix(DynamicStatusAggregator __instance) {
      WarningGroupingOptions.Aggregator = __instance;
      WarningDescriptionRegistry.OnAggregatorChanged();
    }
  }

  [HarmonyPatch(typeof(DynamicStatusAggregator), nameof(DynamicStatusAggregator.UpdateSingleton))]
  internal static class AggregatorCapturePatch {
    private static void Prefix(DynamicStatusAggregator __instance) {
      WarningGroupingOptions.Aggregator = __instance;
      WarningGroupingOptions.BumpDataVersion();
    }

    private static void Postfix() {
      if (WarningGroupingOptions.ConsumeGroupedKeyRebuild()) {
        WarningDescriptionRegistry.RecomputeGroupedKeys();
        WarningGroupingRefresher.Refresh();
      }
    }
  }

  [HarmonyPatch(typeof(DynamicStatusAggregator), nameof(DynamicStatusAggregator.RemoveStatuses))]
  internal static class AggregatorRemoveStatusesPatch {
    private static void Postfix() {
      WarningGroupingOptions.BumpDataVersion();
    }
  }

  // Map editor retiming changes the absolute activation time used by the Grouped key.
  [HarmonyPatch(typeof(TimedComponentActivator), nameof(TimedComponentActivator.SetCyclesUntilCountdownActivation))]
  internal static class ActivatorCyclesChangedPatch {
    private static void Postfix(TimedComponentActivator __instance) {
      ActivatorRetime.RebuildIfActivationWarning(__instance);
    }
  }

  [HarmonyPatch(typeof(TimedComponentActivator), nameof(TimedComponentActivator.SetDaysUntilActivation))]
  internal static class ActivatorDaysChangedPatch {
    private static void Postfix(TimedComponentActivator __instance) {
      ActivatorRetime.RebuildIfActivationWarning(__instance);
    }
  }

  // Load, undo/redo and duplicate-settings write the fields directly, bypassing the setters.
  // Coalesce these bulk paths into one rebuild on the next aggregator update.
  [HarmonyPatch(typeof(TimedComponentActivator), nameof(TimedComponentActivator.Load))]
  internal static class ActivatorLoadPatch {
    private static void Postfix(TimedComponentActivator __instance) {
      if (__instance.GetComponent<ActivationWarningStatus>() != null) {
        WarningGroupingOptions.RequestGroupedKeyRebuild();
      }
    }
  }

  [HarmonyPatch(typeof(TimedComponentActivator), nameof(TimedComponentActivator.DuplicateFrom))]
  internal static class ActivatorDuplicateFromPatch {
    private static void Postfix(TimedComponentActivator __instance) {
      if (__instance.GetComponent<ActivationWarningStatus>() != null) {
        WarningGroupingOptions.RequestGroupedKeyRebuild();
      }
    }
  }

  internal static class ActivatorRetime {
    public static void RebuildIfActivationWarning(TimedComponentActivator activator) {
      if (activator.GetComponent<ActivationWarningStatus>() == null) {
        return;
      }
      WarningDescriptionRegistry.RecomputeGroupedKeys();
      WarningGroupingRefresher.Refresh();
    }
  }

  // Vanilla keeps only the statuses tied for the soonest value. For ByType and MergeAll the
  // row must show the total count and the click must cycle through every activator. These are
  // public methods called from the UI assembly, so Mono cannot inline them at the call sites.
  internal static class AggregateStatusPatch {
    private static readonly FieldInfo AllStatusesField =
      typeof(DynamicStatusAggregator).GetField("_allStatuses", BindingFlags.Instance | BindingFlags.NonPublic);

    private static readonly Dictionary<string, List<StatusInstance>> Cache =
      new Dictionary<string, List<StatusInstance>>();

    private static DynamicStatusAggregator _cachedAggregator;
    private static Dictionary<string, List<StatusInstance>> _cachedAllStatuses;
    private static long _cacheVersion = -1;

    [HarmonyPatch(typeof(DynamicStatusAggregator), nameof(DynamicStatusAggregator.TryGetStatusData))]
    internal static class TryGetStatusDataPatch {
      private static void Postfix(DynamicStatusAggregator __instance, string alertDescription,
        ref StatusData statusData, bool __result) {
        if (!__result) {
          return;
        }
        var statuses = AggregateStatuses(__instance, alertDescription);
        if (statuses == null || statuses.Count == 0) {
          return;
        }
        StatusInstance first = statuses[0];
        statusData = new StatusData(statuses.Count, first.StatusValueGetter(), first.StatusWarningTypeGetter());
      }
    }

    [HarmonyPatch(typeof(DynamicStatusAggregator), nameof(DynamicStatusAggregator.GetVisibleStatuses))]
    internal static class GetVisibleStatusesPatch {
      private static void Postfix(DynamicStatusAggregator __instance, string alertDescription,
        ref ImmutableArray<StatusInstance> __result) {
        var statuses = AggregateStatuses(__instance, alertDescription);
        if (statuses != null) {
          __result = statuses.ToImmutableArray();
        }
      }
    }

    // Null when the key is not an aggregate row for the current mode.
    private static List<StatusInstance> AggregateStatuses(DynamicStatusAggregator aggregator, string key) {
      WarningGroupingMode mode = WarningGroupingOptions.ModeValue;
      if (mode != WarningGroupingMode.ByType && mode != WarningGroupingMode.MergeAll) {
        return null;
      }

      long version = WarningGroupingOptions.DataVersion;
      var all = AllStatusesOf(aggregator);
      if (all == null) {
        return null;
      }
      if (_cacheVersion != version) {
        _cacheVersion = version;
        Cache.Clear();
      }
      if (Cache.TryGetValue(key, out var cached)) {
        return cached;
      }

      if (!all.TryGetValue(key, out var allStatuses) || allStatuses.Count == 0) {
        return null;
      }
      if (!WarningDescriptionRegistry.TryGet(allStatuses[0], out var info) || info.ForMode(mode) != key) {
        return null;
      }

      var ordered = new List<StatusInstance>(allStatuses.Count);
      foreach (var status in allStatuses) {
        if (status.IsVisible()) {
          ordered.Add(status);
        }
      }
      // Every status here is already visible (its countdown has started), so StatusValueGetter
      // is the true time remaining. Order keeps equal values stable for the click cursor.
      ordered.Sort((left, right) => {
        int comparison = left.StatusValueGetter().CompareTo(right.StatusValueGetter());
        return comparison != 0 ? comparison : OrderOf(left).CompareTo(OrderOf(right));
      });
      Cache[key] = ordered;
      return ordered;
    }

    private static Dictionary<string, List<StatusInstance>> AllStatusesOf(DynamicStatusAggregator aggregator) {
      if (!ReferenceEquals(aggregator, _cachedAggregator)) {
        _cachedAggregator = aggregator;
        _cachedAllStatuses =
          AllStatusesField?.GetValue(aggregator) as Dictionary<string, List<StatusInstance>>;
        Cache.Clear();
        _cacheVersion = -1;
      }
      return _cachedAllStatuses;
    }

    private static int OrderOf(StatusInstance status) {
      return WarningDescriptionRegistry.TryGet(status, out var info) ? info.Order : int.MaxValue;
    }
  }
}

