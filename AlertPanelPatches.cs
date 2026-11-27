using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Timberborn.StatusSystem;
using UnityEngine;
using UnityEngine.UIElements;

namespace ActivationWarningGroups {
  internal static class AlertTextMarkerStripPatch {
    public static void Postfix(ref string __result) {
      __result = WarningDescriptionRegistry.StripMarkers(__result);
    }
  }

  // Reimplements DynamicStatusAlertFragment.OnStatusAlertAddedEvent for activation warnings,
  // using the mode key instead of StatusInstance.AlertDescription. Also creates rows lazily so
  // an event posted before the fragment registered is recovered on the next UI update.
  internal static class DynamicStatusAlertRowPatch {
    private static readonly System.Type FragmentType =
      AccessTools.TypeByName("Timberborn.StatusSystemUI.DynamicStatusAlertFragment");

    private static readonly FieldInfo RowsField =
      FragmentType?.GetField("_rows", BindingFlags.Instance | BindingFlags.NonPublic);

    private static readonly FieldInfo RootField =
      FragmentType?.GetField("_root", BindingFlags.Instance | BindingFlags.NonPublic);

    private static readonly FieldInfo FactoryField =
      FragmentType?.GetField("_statusAlertFragmentRowFactory", BindingFlags.Instance | BindingFlags.NonPublic);

    private static readonly FieldInfo SelectorField =
      FragmentType?.GetField("_alertStatusSubjectSelector", BindingFlags.Instance | BindingFlags.NonPublic);

    private static readonly FieldInfo BlinkingRowField =
      FragmentType?.GetField("_blinkingRow", BindingFlags.Instance | BindingFlags.NonPublic);

    private static readonly FieldInfo InfiniteBlinkingRowField =
      FragmentType?.GetField("_infiniteBlinkingRow", BindingFlags.Instance | BindingFlags.NonPublic);

    private static readonly FieldInfo PreviousSelectedField =
      typeof(AlertStatusSubjectSelector).GetField("_previousSelectedStatuses",
        BindingFlags.Instance | BindingFlags.NonPublic);

    private static readonly FieldInfo BlinkerField =
      FragmentType?.GetField("_statusAlertRowBlinker", BindingFlags.Instance | BindingFlags.NonPublic);

    private static readonly MethodInfo StopBlinkingMethod =
      AccessTools.TypeByName("Timberborn.StatusSystemUI.StatusAlertRowBlinker")
        ?.GetMethod("StopBlinking", BindingFlags.Instance | BindingFlags.Public);

    private static readonly PropertyInfo RowRootProperty =
      AccessTools.TypeByName("Timberborn.StatusSystemUI.StatusAlertFragmentRow")
        ?.GetProperty("Root", BindingFlags.Instance | BindingFlags.Public);

    private static readonly MethodInfo CreateMethod = FindCreateMethod();

    public static bool Prefix(object __instance, DynamicStatusAlertAddedEvent statusAlertAddedEvent) {
      StatusInstance status = statusAlertAddedEvent?.StatusInstance;
      if (__instance == null || status == null || !WarningDescriptionRegistry.TryGet(status, out _)) {
        return true;
      }
      return !TryCreateRow(__instance, WarningDescriptionRegistry.GetKey(status), status);
    }

    public static IDictionary GetRows(object fragment) {
      return RowsField?.GetValue(fragment) as IDictionary;
    }

    // Removes rows whose keys are gone or whose status list is empty (deleted activators),
    // together with their visual element and per-key blinking/selector state.
    public static void PruneRows(object fragment, Dictionary<string, List<StatusInstance>> all) {
      try {
        PruneRowsInternal(fragment, all);
      } catch (Exception exception) {
        Debug.LogWarning("[ActivationWarningGroups] Could not prune alert rows: " + exception.Message);
      }
    }

    private static void PruneRowsInternal(object fragment, Dictionary<string, List<StatusInstance>> all) {
      var rows = GetRows(fragment);
      if (rows == null || all == null) {
        return;
      }
      List<string> stale = null;
      foreach (object keyObject in rows.Keys) {
        if (keyObject is string key &&
            (!all.TryGetValue(key, out var statuses) || statuses.Count == 0)) {
          (stale ??= new List<string>()).Add(key);
        }
      }
      if (stale == null) {
        return;
      }

      var root = RootField?.GetValue(fragment) as VisualElement;
      var blinking = BlinkingRowField?.GetValue(fragment) as IDictionary;
      var infinite = InfiniteBlinkingRowField?.GetValue(fragment) as IDictionary;
      object selector = SelectorField?.GetValue(fragment);
      var previous = selector == null ? null : PreviousSelectedField?.GetValue(selector) as IDictionary;
      object blinker = BlinkerField?.GetValue(fragment);

      foreach (string key in stale) {
        object row = rows[key];
        if (row != null && blinker != null && StopBlinkingMethod != null) {
          StopBlinkingMethod.Invoke(blinker, new[] { row });
        }
        if (row != null && root != null) {
          var rowRoot = RowRootProperty?.GetValue(row) as VisualElement;
          if (rowRoot != null) {
            root.Remove(rowRoot);
          }
        }
        rows.Remove(key);
        blinking?.Remove(key);
        infinite?.Remove(key);
        previous?.Remove(key);
      }
    }

    public static bool TryCreateRow(object fragment, string key, StatusInstance status) {
      try {
        return TryCreateRowInternal(fragment, key, status);
      } catch (Exception exception) {
        Debug.LogWarning("[ActivationWarningGroups] Could not create alert row: " + exception.Message);
        return false;
      }
    }

    private static bool TryCreateRowInternal(object fragment, string key, StatusInstance status) {
      var rows = RowsField?.GetValue(fragment) as IDictionary;
      if (rows == null) {
        return false;
      }
      if (rows.Contains(key)) {
        return true;
      }

      var root = RootField?.GetValue(fragment) as VisualElement;
      object factory = FactoryField?.GetValue(fragment);
      object selector = SelectorField?.GetValue(fragment);
      if (root == null || factory == null || selector == null || CreateMethod == null) {
        return false;
      }

      object row = CreateMethod.Invoke(factory, new object[] { key, status.IconSmall, selector, status.WarningSound });
      if (row == null) {
        return false;
      }
      if (!(row.GetType().GetProperty("Root", BindingFlags.Instance | BindingFlags.Public)?.GetValue(row)
              is VisualElement rowRoot)) {
        return false;
      }

      rows.Add(key, row);
      root.Add(rowRoot);
      return true;
    }

    private static MethodInfo FindCreateMethod() {
      var factoryType = FactoryField?.FieldType;
      if (factoryType == null) {
        return null;
      }
      foreach (MethodInfo method in factoryType.GetMethods(BindingFlags.Instance | BindingFlags.Public)) {
        if (method.Name == "Create" && method.GetParameters().Length == 4) {
          return method;
        }
      }
      return null;
    }
  }

  // Recovery path for keys whose DynamicStatusAlertAddedEvent was missed (e.g. mode change
  // before the fragment finished initializing).
  internal static class DynamicStatusAlertEnsureRowsPatch {
    private static readonly FieldInfo AllStatusesField =
      typeof(DynamicStatusAggregator).GetField("_allStatuses", BindingFlags.Instance | BindingFlags.NonPublic);

    public static void Postfix(object __instance) {
      var aggregator = WarningGroupingOptions.Aggregator;
      var all = aggregator == null
        ? null
        : AllStatusesField?.GetValue(aggregator) as Dictionary<string, List<StatusInstance>>;
      var rows = all == null ? null : DynamicStatusAlertRowPatch.GetRows(__instance);
      if (all == null || rows == null) {
        return;
      }

      foreach (var pair in all) {
        if (pair.Value.Count > 0 && !rows.Contains(pair.Key)) {
          DynamicStatusAlertRowPatch.TryCreateRow(__instance, pair.Key, pair.Value[0]);
        }
      }
      DynamicStatusAlertRowPatch.PruneRows(__instance, all);
    }
  }
}
