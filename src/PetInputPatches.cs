using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace TakamatsuPet
{
    [HarmonyPatch(typeof(StoreUIManager), "CheckRaycast")]
    internal static class PetRaycastPatch
    {
        private static void Postfix(StoreUIManager __instance)
        {
            if (__instance != null && PetController.InputCaptured)
            {
                __instance.hoveringStoreUI = true;
            }
        }
    }

    [HarmonyPatch(typeof(InputActionManager), "UpdateKeys")]
    internal static class PetKeyPatch
    {
        private static void Postfix(List<KeyCode> keyListeners)
        {
            if (keyListeners == null || !PetController.InputCaptured)
            {
                return;
            }
            for (KeyCode key = KeyCode.Mouse0; key <= KeyCode.Mouse6; key++)
            {
                keyListeners.Remove(key);
            }
        }
    }

    [HarmonyPatch(typeof(CustomEventHandler), "HandleDoubleClickEvent")]
    internal static class PetDoubleClickPatch
    {
        private static bool Prefix()
        {
            if (!PetController.InputCaptured)
            {
                return true;
            }
            if (Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1) || Input.GetMouseButtonDown(2))
            {
                CustomEventHandler.ClearDoubleClickTarget();
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(StoreUIManager), "CanShoot")]
    internal static class PetShootPatch
    {
        private static void Postfix(ref bool __result)
        {
            if (PetController.InputCaptured)
            {
                __result = false;
            }
        }
    }
}
