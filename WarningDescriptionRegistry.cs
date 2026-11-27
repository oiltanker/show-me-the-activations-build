using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using Timberborn.ActivatorSystem;
using Timberborn.StatusSystem;

namespace ActivationWarningGroups {
  internal sealed class WarningDescriptionInfo {
    public string Base;
    public string Separate;
    public string Grouped;
    public int Order;
    public TimedComponentActivator Activator;

    public string ForMode(WarningGroupingMode mode) {
      switch (mode) {
        case WarningGroupingMode.MergeAll:
          return WarningGroupingOptions.MergedAlertFormat;
        case WarningGroupingMode.ByType:
        case WarningGroupingMode.Vanilla:
          return Base;
        case WarningGroupingMode.Separate:
          return Separate;
        default:
          return Grouped;
      }
    }
  }

  // Keeps a mode-independent base description plus the pre-built mode keys for each activation
  // warning. The StatusInstance.get_AlertDescription getter patch returns the key for the
  // current mode, so changing the setting can re-key warnings without reloading.
  internal static class WarningDescriptionRegistry {
    private const string MergedLocKey = "Oiltanker.ShowMeTheActivations.Merged";

    private static readonly ConditionalWeakTable<StatusInstance, WarningDescriptionInfo> Infos =
      new ConditionalWeakTable<StatusInstance, WarningDescriptionInfo>();

    private static readonly List<WeakReference<WarningDescriptionInfo>> LiveInfos =
      new List<WeakReference<WarningDescriptionInfo>>();

    private static readonly ConcurrentDictionary<string, int> GroupIds =
      new ConcurrentDictionary<string, int>();

    private static int _nextId;
    private static int _mergedFormatBuilt;
    private static int _nextCompactAt = 64;

    public static void Register(StatusInstance instance, StatusSubject subject) {
      if (Infos.TryGetValue(instance, out _)) {
        return;
      }
      var activator = subject.GetComponent<TimedComponentActivator>();
      if (activator == null) {
        return;
      }

      string baseDescription = instance.AlertDescription;
      int separateId = Interlocked.Increment(ref _nextId);
      int groupId = GroupIds.GetOrAdd(GroupKey(baseDescription, activator),
        _ => Interlocked.Increment(ref _nextId));

      BuildMergedFormat(CountdownPattern(baseDescription));

      var info = new WarningDescriptionInfo {
        Base = baseDescription,
        Separate = baseDescription + Marker(separateId),
        Grouped = baseDescription + Marker(groupId),
        Order = separateId,
        Activator = activator
      };
      Infos.Add(instance, info);
      LiveInfos.Add(new WeakReference<WarningDescriptionInfo>(info));
      if (LiveInfos.Count >= _nextCompactAt) {
        CompactLiveInfos();
        _nextCompactAt = Math.Max(64, LiveInfos.Count * 2);
      }
    }

    // Aggregator lifetime boundaries (scene/game change) make old group keys unreachable.
    public static void OnAggregatorChanged() {
      CompactLiveInfos();
      GroupIds.Clear();
      _nextCompactAt = Math.Max(64, LiveInfos.Count * 2);
    }

    private static void CompactLiveInfos() {
      for (int i = LiveInfos.Count - 1; i >= 0; i--) {
        if (!LiveInfos[i].TryGetTarget(out _)) {
          LiveInfos.RemoveAt(i);
        }
      }
    }

    // Activators can be retimed in the map editor. Rebuild the Grouped keys from the current
    // cycle/day pair before the aggregator is re-keyed.
    public static void RecomputeGroupedKeys() {
      var liveGroups = new HashSet<string>();
      for (int i = LiveInfos.Count - 1; i >= 0; i--) {
        if (!LiveInfos[i].TryGetTarget(out WarningDescriptionInfo info)) {
          LiveInfos.RemoveAt(i);
          continue;
        }
        string groupKey = GroupKey(info.Base, info.Activator);
        liveGroups.Add(groupKey);
        int id = GroupIds.GetOrAdd(groupKey, _ => Interlocked.Increment(ref _nextId));
        info.Grouped = info.Base + Marker(id);
      }
      foreach (var pair in GroupIds) {
        if (!liveGroups.Contains(pair.Key)) {
          GroupIds.TryRemove(pair.Key, out _);
        }
      }
    }

    public static bool TryGet(StatusInstance instance, out WarningDescriptionInfo info) {
      return Infos.TryGetValue(instance, out info);
    }

    public static string GetKey(StatusInstance instance) {
      return Infos.TryGetValue(instance, out WarningDescriptionInfo info)
        ? info.ForMode(WarningGroupingOptions.ModeValue)
        : instance.AlertDescription;
    }

    private static void BuildMergedFormat(string countdownPattern) {
      if (Interlocked.Exchange(ref _mergedFormatBuilt, 1) == 1) {
        return;
      }
      string label = Localize(MergedLocKey, "All activation warnings");
      WarningGroupingOptions.MergedAlertFormat = label + ": " + countdownPattern;
    }

    private static string Localize(string key, string fallback) {
      string text = WarningGroupingOptions.Loc?.T(key);
      return string.IsNullOrEmpty(text) || text == key ? fallback : text;
    }

    // The countdown text after the building name, e.g. "{0} days". Keeping the game's own
    // pattern makes the row follow the active language.
    private static string CountdownPattern(string alertDescription) {
      int separator = alertDescription.LastIndexOf(": ", StringComparison.Ordinal);
      return separator >= 0 ? alertDescription.Substring(separator + 2) : alertDescription;
    }

    private static string GroupKey(string alertDescription, TimedComponentActivator activator) {
      // Cycles and days are different units; keep the pair instead of summing them. Cycle
      // lengths are not constant (drought/badtide ICycleDuration), so a sum would be wrong.
      string days = Math.Round(activator.DaysUntilActivation, 1).ToString("F1", CultureInfo.InvariantCulture);
      return alertDescription + "|" + activator.CyclesUntilCountdownActivation + ":" + days;
    }

    // Zero-width suffix (U+200B = 0, U+200C = 1). Changes the grouping key, not the display:
    // StatusAlertFragmentRow.GetAlertText is patched to strip these before rendering.
    private static string Marker(int id) {
      var builder = new StringBuilder(32);
      for (int bit = 0; bit < 32; bit++) {
        builder.Append(((id >> bit) & 1) == 0 ? '\u200B' : '\u200C');
      }
      return builder.ToString();
    }

    public static string StripMarkers(string text) {
      if (string.IsNullOrEmpty(text)) {
        return text;
      }
      bool hasMarker = false;
      foreach (char character in text) {
        if (IsMarker(character)) {
          hasMarker = true;
          break;
        }
      }
      if (!hasMarker) {
        return text;
      }

      var builder = new StringBuilder(text.Length);
      foreach (char character in text) {
        if (!IsMarker(character)) {
          builder.Append(character);
        }
      }
      return builder.ToString();
    }

    private static bool IsMarker(char character) {
      return character == '\u200B' || character == '\u200C';
    }
  }
}
