using System;
using System.Collections.Generic;
using System.Reflection;
using Timberborn.SingletonSystem;
using Timberborn.StatusSystem;
using UnityEngine;

namespace ActivationWarningGroups {
  // Re-keys the DynamicStatusAggregator dictionaries for the current mode. The dictionaries
  // are mutated in place because the fields are readonly.
  internal static class WarningGroupingRefresher {
    private static readonly FieldInfo AllStatusesField =
      typeof(DynamicStatusAggregator).GetField("_allStatuses", BindingFlags.Instance | BindingFlags.NonPublic);

    private static readonly FieldInfo VisibleStatusesField =
      typeof(DynamicStatusAggregator).GetField("_visibleStatuses", BindingFlags.Instance | BindingFlags.NonPublic);

    private static readonly FieldInfo EventBusField =
      typeof(DynamicStatusAggregator).GetField("_eventBus", BindingFlags.Instance | BindingFlags.NonPublic);

    public static void Refresh() {
      try {
        RefreshInternal();
      } catch (Exception exception) {
        Debug.LogWarning("[ActivationWarningGroups] Could not re-key alert panel: " + exception.Message);
      }
    }

    private static void RefreshInternal() {
      var aggregator = WarningGroupingOptions.Aggregator;
      if (aggregator == null) {
        return;
      }
      var all = AllStatusesField?.GetValue(aggregator) as Dictionary<string, List<StatusInstance>>;
      var visible = VisibleStatusesField?.GetValue(aggregator) as Dictionary<string, List<StatusInstance>>;
      if (all == null || visible == null) {
        return;
      }

      var oldKeys = new HashSet<string>(all.Keys);
      var statuses = new HashSet<StatusInstance>();
      foreach (var list in all.Values) {
        foreach (var status in list) {
          statuses.Add(status);
        }
      }

      var newAll = new Dictionary<string, List<StatusInstance>>();
      foreach (var status in statuses) {
        string key = WarningDescriptionRegistry.GetKey(status);
        if (!newAll.TryGetValue(key, out var list)) {
          list = new List<StatusInstance>();
          newAll[key] = list;
        }
        list.Add(status);
      }

      all.Clear();
      foreach (var pair in newAll) {
        all[pair.Key] = pair.Value;
      }

      visible.Clear();
      foreach (var key in all.Keys) {
        visible[key] = new List<StatusInstance>();
      }

      var eventBus = EventBusField?.GetValue(aggregator) as EventBus;
      if (eventBus != null) {
        foreach (var pair in newAll) {
          if (oldKeys.Contains(pair.Key)) {
            continue;
          }
          var status = pair.Value[0];
          if (!WarningDescriptionRegistry.TryGet(status, out _)) {
            continue;
          }
          eventBus.Post(new DynamicStatusAlertAddedEvent(status));
        }
      }

      aggregator.UpdateSingleton();
    }
  }
}
