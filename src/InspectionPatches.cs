using HarmonyLib;

namespace TakamatsuPet
{
    [HarmonyPatch(typeof(InspectionUIManager), nameof(InspectionUIManager.CloseUI))]
    internal static class InspectionClosePatch
    {
        private static void Postfix()
        {
            if (PetController.Active != null)
            {
                PetController.Active.EndManualReport();
            }
        }
    }

    [HarmonyPatch(typeof(InspectionUIManager), nameof(InspectionUIManager.OnInspectItem))]
    public static class InspectionPatches
    {
        private static void Postfix(GameItem gameItem)
        {
            if (PetController.Active != null && PetController.Active.gameObject.activeSelf && gameItem != null)
            {
                PetController.Active.StartManualReport(gameItem);
            }
        }
    }
}
