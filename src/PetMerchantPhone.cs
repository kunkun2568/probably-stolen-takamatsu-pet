namespace TakamatsuPet
{
    internal static class PetMerchantPhone
    {
        internal const long PhoneNumber = 7288L;
        private const string DialogFuncId = "TakamatsuPetMerchant";

        internal static void Register()
        {
            if (!PhoneClientList.DialogFuncs.ContainsKey(DialogFuncId))
            {
                PhoneClientList.DialogFuncs.Add(DialogFuncId, BuildCallDialog);
            }
        }

        internal static void Unregister()
        {
            PhoneClientList.DialogFuncs.Remove(DialogFuncId);
            // Remove the contact this mod added, not someone else's number: on re-enable the
            // contact is created again by EnsurePhoneContact.
            if (PlayerStore.HasInstance && PlayerStore.Instance != null && PlayerStore.Instance.PhoneClientDict != null
                && PlayerStore.Instance.PhoneClientDict.TryGetValue(PhoneNumber, out StorePhoneClient client)
                && client != null && client.locID == "takamatsu_pet_merchant")
            {
                PlayerStore.Instance.PhoneClientDict.Remove(PhoneNumber);
                ModEntry.LogInfo("Phone contact removed: 7288");
            }
        }

        internal static void EnsurePhoneContact()
        {
            if (!ModEntry.RuntimeEnabled)
            {
                return;
            }
            if (!PlayerStore.HasInstance || PlayerStore.Instance == null || PlayerStore.Instance.PhoneClientDict == null)
            {
                return;
            }
            if (!PlayerStore.Instance.PhoneClientDict.TryGetValue(PhoneNumber, out StorePhoneClient client) || client == null)
            {
                client = new StorePhoneClient();
                PlayerStore.Instance.PhoneClientDict[PhoneNumber] = client;
                ModEntry.LogInfo("Phone contact added: 7288");
            }
            client.displayName = "高松灯";
            client.locID = "takamatsu_pet_merchant";
            client.dialogFuncId = DialogFuncId;
            client.phoneClientType = StorePhoneClient.PhoneClientType.Supplier;
            client.cooldownDuration = 0;
            client.phoneState = StorePhoneClient.PhoneState.Regular;
            client.dialedBefore = true;
        }

        private static Dialogue BuildCallDialog(StorePhoneClient client)
        {
            Dialogue summonReply = new Dialogue()
                .SetText("高松灯", "好，我这就到店。")
                .SetEndAction(delegate
                {
                    AdoptionService.SummonMerchant();
                    PhoneUIManager.Instance.OnPhoneDialogEnd();
                });
            Dialogue playerSummon = new Dialogue()
                .SetText("PLAYER", "现在过来一趟。")
                .SetNextDialogue(summonReply);

            Dialogue cancelReply = new Dialogue()
                .SetText("高松灯", "需要时再打给我。")
                .SetEndAction(delegate { PhoneUIManager.Instance.OnPhoneDialogEnd(); });
            Dialogue playerCancel = new Dialogue()
                .SetText("PLAYER", "先不用了。")
                .SetNextDialogue(cancelReply);

            return new Dialogue()
                .SetText("高松灯", "需要食物或者企鹅窝吗？")
                .AddChoice(DirectoryMaster.Item("$"), "现在过来一趟", "让商人成为下一位顾客", playerSummon, null)
                .AddChoice(DirectoryMaster.Item("$"), "先不用了", "挂断电话", playerCancel, null);
        }
    }
}
