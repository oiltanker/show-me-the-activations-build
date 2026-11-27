using System;
using HarmonyLib;
using Timberborn.ModManagerScene;

namespace ActivationWarningGroups {
  internal class ModStarter : IModStarter {
    public void StartMod(IModEnvironment modEnvironment) {
      var harmony = new Harmony("Oiltanker.ShowMeTheActivations");
      harmony.PatchAll();

      PatchIfPresent(harmony, "Timberborn.StatusSystemUI.StatusAlertFragmentRow",
        "GetAlertText", typeof(AlertTextMarkerStripPatch), "Postfix");
      PatchIfPresent(harmony, "Timberborn.StatusSystemUI.DynamicStatusAlertFragment",
        "OnStatusAlertAddedEvent", typeof(DynamicStatusAlertRowPatch), "Prefix");
      PatchIfPresent(harmony, "Timberborn.StatusSystemUI.DynamicStatusAlertFragment",
        "UpdateAlertFragment", typeof(DynamicStatusAlertEnsureRowsPatch), "Postfix");
    }

    private static void PatchIfPresent(Harmony harmony, string typeName, string methodName,
      Type patchType, string patchMethodName) {
      var targetType = AccessTools.TypeByName(typeName);
      var target = targetType == null ? null : AccessTools.Method(targetType, methodName);
      var patchMethod = AccessTools.Method(patchType, patchMethodName);
      if (target == null || patchMethod == null) {
        return;
      }

      var harmonyMethod = new HarmonyMethod(patchMethod);
      if (patchMethodName == "Prefix") {
        harmony.Patch(target, prefix: harmonyMethod);
      } else {
        harmony.Patch(target, postfix: harmonyMethod);
      }
    }
  }
}
