using HarmonyLib;

namespace TakamatsuPet
{
    [HarmonyPatch(typeof(PhoneUIManager), "HandleCall")]
    internal static class PetManualCallPatch
    {
        private static void Prefix()
        {
            PetMerchantPhone.EnsurePhoneContact();
        }
    }

    [HarmonyPatch(typeof(PhoneUIManager), "OpenUI")]
    internal static class PetPhoneOpenPatch
    {
        private static void Prefix()
        {
            PetMerchantPhone.EnsurePhoneContact();
        }
    }

    [HarmonyPatch(typeof(StorePhoneClient), "GetLocalizedDisplayName")]
    internal static class PetPhoneNamePatch
    {
        private static void Postfix(StorePhoneClient __instance, ref string __result)
        {
            if (!ModEntry.RuntimeEnabled)
            {
                return;
            }
            if (__instance != null && __instance.locID == "takamatsu_pet_merchant")
            {
                __result = "高松灯";
            }
        }
    }

    [HarmonyPatch(typeof(PhoneUIManager), "AutoCall")]
    internal static class PetQuickCallPatch
    {
        private static void Prefix()
        {
            PetMerchantPhone.EnsurePhoneContact();
        }
    }
}
