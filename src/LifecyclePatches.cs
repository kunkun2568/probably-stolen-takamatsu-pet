using HarmonyLib;

namespace TakamatsuPet
{
    [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.StealItem))]
    internal static class NestTheftPatch
    {
        private static void Prefix(GameItem gameItem)
        {
            if (ModEntry.RuntimeEnabled)
            {
                NestService.MarkStolen(gameItem);
            }
        }
    }

    [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.ClearTrash))]
    internal static class NestTrashPatch
    {
        private static void Prefix()
        {
            if (!ModEntry.RuntimeEnabled || EmporiumEntry.Instance == null || EmporiumEntry.Instance.trashcan == null)
            {
                return;
            }
            foreach (GameItem item in GraphUtils.FindAllChildrenType<GameItem>(EmporiumEntry.Instance.trashcan))
            {
                NestService.MarkTrashed(item);
            }
        }
    }
}
