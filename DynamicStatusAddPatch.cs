using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Timberborn.SingletonSystem;
using Timberborn.StatusSystem;

namespace ActivationWarningGroups {
  // Reimplements DynamicStatusAggregator.AddStatus for activation warnings using the current
  // mode key. This avoids depending on StatusInstance.AlertDescription, whose getter may be
  // inlined by Mono at the original call site.
  [HarmonyPatch(typeof(DynamicStatusAggregator), nameof(DynamicStatusAggregator.AddStatus))]
  internal static class DynamicStatusAddPatch {
    private static readonly FieldInfo AllStatusesField =
      typeof(DynamicStatusAggregator).GetField("_allStatuses", BindingFlags.Instance | BindingFlags.NonPublic);

    private static readonly FieldInfo VisibleStatusesField =
      typeof(DynamicStatusAggregator).GetField("_visibleStatuses", BindingFlags.Instance | BindingFlags.NonPublic);

    private static readonly FieldInfo EventBusField =
      typeof(DynamicStatusAggregator).GetField("_eventBus", BindingFlags.Instance | BindingFlags.NonPublic);

    private static readonly MethodInfo UpdateVisibleStatusesMethod =
      typeof(DynamicStatusAggregator).GetMethod("UpdateVisibleStatuses", BindingFlags.Instance | BindingFlags.NonPublic);

    private static bool Prefix(DynamicStatusAggregator __instance, StatusInstance statusInstance) {
      if (!WarningDescriptionRegistry.TryGet(statusInstance, out _)) {
        return true;
      }
      if (!statusInstance.ShowAlert) {
        return false;
      }

      var all = AllStatusesField?.GetValue(__instance) as Dictionary<string, List<StatusInstance>>;
      var visible = VisibleStatusesField?.GetValue(__instance) as Dictionary<string, List<StatusInstance>>;
      var eventBus = EventBusField?.GetValue(__instance) as EventBus;
      if (all == null || visible == null || eventBus == null) {
        return true;
      }

      string key = WarningDescriptionRegistry.GetKey(statusInstance);
      if (!visible.ContainsKey(key)) {
        visible[key] = new List<StatusInstance>();
        all[key] = new List<StatusInstance>();
        eventBus.Post(new DynamicStatusAlertAddedEvent(statusInstance));
      }
      all[key].Add(statusInstance);
      UpdateVisibleStatusesMethod?.Invoke(__instance, new object[] { key });
      WarningGroupingOptions.BumpDataVersion();
      return false;
    }
  }
}
