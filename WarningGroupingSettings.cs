using System;
using System.Collections.Generic;
using Bindito.Core;
using ModSettings.Common;
using ModSettings.Core;
using Timberborn.Modding;
using Timberborn.SettingsSystem;

namespace ActivationWarningGroups {
  [Context("Game")]
  [Context("MainMenu")]
  [Context("MapEditor")]
  public class WarningGroupingSettingsConfigurator : Configurator {
    protected override void Configure() {
      Bind<WarningGroupingSettings>().AsSingleton();
    }
  }

  public class WarningGroupingSettings : ModSettingsOwner {
    private const string SettingId = "GroupingMode";
    private const string ModeLocPrefix = "Oiltanker.ShowMeTheActivations.Mode";

    private LimitedStringModSetting _groupingMode;

    protected override string ModId => "Oiltanker.ShowMeTheActivations";

    public override ModSettingsContext ChangeableOn => ModSettingsContext.All;

    public WarningGroupingSettings(ISettings settings, ModSettingsOwnerRegistry registry, ModRepository modRepository)
      : base(settings, registry, modRepository) {
    }

    protected override void OnBeforeLoad() {
      _groupingMode = new LimitedStringModSetting(
        (int)WarningGroupingMode.Grouped,
        new List<LimitedStringModSettingValue> {
          new("Grouped", ModeLocPrefix + ".Grouped"),
          new("Separate", ModeLocPrefix + ".Separate"),
          new("ByType", ModeLocPrefix + ".ByType"),
          new("MergeAll", ModeLocPrefix + ".MergeAll"),
          new("Vanilla", ModeLocPrefix + ".Vanilla")
        },
        ModSettingDescriptor.CreateLocalized(ModeLocPrefix)
          .SetLocalizedTooltip(ModeLocPrefix + ".Tooltip"));
      AddCustomModSetting(_groupingMode, SettingId);
      _groupingMode.ValueChanged += OnGroupingModeChanged;
    }

    protected override void OnAfterLoad() {
      Apply(_groupingMode.Value);
      WarningGroupingRefresher.Refresh();
    }

    private void OnGroupingModeChanged(object sender, string value) {
      Apply(value);
      WarningGroupingRefresher.Refresh();
    }

    private static void Apply(string value) {
      WarningGroupingOptions.ModeValue = Enum.TryParse(value, ignoreCase: true, out WarningGroupingMode mode)
        ? mode
        : WarningGroupingMode.Grouped;
    }
  }
}
