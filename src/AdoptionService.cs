using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace TakamatsuPet
{
    internal static class AdoptionService
    {
        internal const string CustomerSpriteKey = "takamatsu_pet_customer";
        internal const string MerchantSpriteKey = "takamatsu_pet_merchant_sprite";
        internal const string AdoptedText =
            "你不能骂我 呀!我被骂之后 小脑袋会晕乎乎的 然后呢 我就会生气呀 然后我心里会格外委屈 "
            + "你不能这样对待我 要好好和我说话才行 要多多夸赞我很乖巧懂事 给我准备好吃的东西 "
            + "那我肯定会安安分分 乖乖听话 要是你欺负我 我会难过落泪 心情会变得很低落 "
            + "你为什么要欺负我呢？";
        internal static string MerchantBaseSpriteKey;
        internal const string VisitorId = "takamatsu_penguin_visitor";
        internal const string RejectedText = "好、好吧……那我走了。";
        private const string MerchantId = "takamatsu_pet_merchant";
        private static bool merchantPoolRegistered;

        internal static void RegisterMerchantPool()
        {
            if (merchantPoolRegistered)
            {
                return;
            }
            StoreClientList.generalPool.Add(CreatePetMerchant, 35);
            merchantPoolRegistered = true;
        }

        internal static void OnGenerateCustomerVeryEarly(StoreClientManager manager)
        {
            if (!ModEntry.RuntimeEnabled || manager == null || StoreStation.Instance == null)
            {
                return;
            }
            int day = StoreStation.Instance.dayCounter;
            int installDay = ModHelper.GetModDataInt(ModEntry.ModId, ModEntry.InstallDayKey, -1);
            if (installDay < 0)
            {
                ModHelper.SetModDataInt(ModEntry.ModId, ModEntry.InstallDayKey, day);
                return;
            }
            if (NestService.HasNest)
            {
                ModHelper.SetModDataBool(ModEntry.ModId, ModEntry.InitialOfferDoneKey, true);
                return;
            }
            if (day <= installDay
                || ModHelper.GetModDataBool(ModEntry.ModId, ModEntry.InitialOfferDoneKey, false)
                || ModHelper.GetModDataInt(ModEntry.ModId, ModEntry.InitialOfferDayKey, -1) == day
                || manager.clientStack.Any(client => client != null && client.identifier == VisitorId))
            {
                return;
            }

            ModEntry.RegisterCustomerSprite();
            StoreClient visitor = CreateInitialVisitor();
            ModHelper.SetClientSource(visitor, ModEntry.ModId);
            manager.AddNextClient(visitor);
            ModHelper.SetModDataInt(ModEntry.ModId, ModEntry.InitialOfferDayKey, day);
        }

        private static StoreClient CreateInitialVisitor()
        {
            StoreClient client = new StoreClient();
            client.identifier = VisitorId;
            client.displayName = "高松灯企鹅";
            client.spriteName = CustomerSpriteKey;
            client.clientFaction = StoreClient.FACTION_LOWER;
            StoreClientFactionSetup.InitScav(client);
            client.clientIntent = StoreClient.ClientIntent.DIALOGUE;
            client.nonShootable = true;
            client.arrestable = false;
            client.isBargainAvailable = false;

            Dialogue acceptedReply = new Dialogue()
                .SetText(client.displayName, AdoptedText);
            // The choice bubble shows choices[i].Item2.plainText, and SelectChoice advances to
            // Item2.nextDialogue; so the label and the reply must be two separate dialogues.
            Dialogue acceptedChoice = new Dialogue()
                .SetText(client.displayName, "好可爱的企鹅，就是凑凑的。我养你啊")
                .SetNextDialogue(acceptedReply);
            Dialogue rejectedReply = new Dialogue().SetText(client.displayName, RejectedText);
            Dialogue rejectedChoice = new Dialogue()
                .SetText(client.displayName, "不相干")
                .SetNextDialogue(rejectedReply);
            client.mainDialogue
                .SetText(client.displayName, "卧槽，这给我干哪来了？这还是地球吗？")
                .SetStartAction(delegate
                {
                    ModEntry.PlaySoundKey("meet_first");
                })
                .AddChoice(DirectoryMaster.Item("$"), "我养你啊", "好可爱的企鹅，就是凑凑的。我养你啊", acceptedChoice, AcceptAdoption)
                .AddChoice(DirectoryMaster.Item("$"), "不相干", "不相干", rejectedChoice, RejectAdoption);
            client.AddBasicDialog();
            client.CompleteClientCreation();
            return client;
        }

        private static void AcceptAdoption()
        {
            if (!ModEntry.RuntimeEnabled)
            {
                return;
            }
            if (NestService.HasNest)
            {
                MarkInitialOfferDone();
                return;
            }
            GameItem nest = NestService.CreateNest(owned: true);
            if (nest == null)
            {
                return;
            }
            GraphUtils.EmporiumTryAdd(nest);
            if (!NestService.IsOwnedAndAlive(nest))
            {
                ModEntry.LogError("Adoption failed because the nest could not be placed.");
                return;
            }
            NestService.Register(nest);
            MarkInitialOfferDone();
            ModEntry.RefreshPet();
            // The reply dialogue's start action is skipped when the player clicks through fast;
            // the choice action always runs, and the pet's own source keeps the 28s line alive.
            ModEntry.PlayAdoptionLine();
            ModEntry.CheerPet();
        }

        private static void RejectAdoption()
        {
            MarkInitialOfferDone();
            // Same vanilla dismiss as the accepted path, just without a voice.
            VoiceRuntime.DismissVisitorIn(2.0f, RejectedText);
        }

        private static void MarkInitialOfferDone()
        {
            ModHelper.SetModDataBool(ModEntry.ModId, ModEntry.InitialOfferDoneKey, true);
        }

        internal static bool SummonMerchant()
        {
            if (!ModEntry.RuntimeEnabled || PlayerStore.Instance == null || PlayerStore.Instance.storeClientManager == null)
            {
                ModEntry.LogError("Pet merchant summon failed: the store is not available.");
                return false;
            }
            StoreClientManager manager = PlayerStore.Instance.storeClientManager;
            bool alreadyPresent = manager.clientStack.Any(client => client != null && client.identifier == MerchantId)
                || (PlayerStore.Instance != null
                    && PlayerStore.Instance.currentClientInstance != null
                    && PlayerStore.Instance.currentClientInstance.GetClientBlueprint()?.identifier == MerchantId);
            if (alreadyPresent)
            {
                ModEntry.LogInfo("Pet merchant summon ignored: merchant is already present or queued.");
                return true;
            }
            StoreClient merchant = CreatePetMerchant();
            if (merchant == null)
            {
                return false;
            }
            manager.AddNextClient(merchant);
            ModEntry.LogInfo("Pet merchant summoned as the next customer.");
            return true;
        }

        private static StoreClient CreatePetMerchant()
        {
            if (!ModEntry.RuntimeEnabled)
            {
                return null;
            }
            StoreClient client = new StoreClient();
            client.identifier = MerchantId;
            client.displayName = "高松灯";
            MerchantBaseSpriteKey = SpriteDict.GetRandomFarmerSpriteName();
            client.spriteName = MerchantSpriteKey;
            ModEntry.RegisterCustomerSprite();
            client.clientFaction = StoreClient.FACTION_LOWER;
            StoreClientFactionSetup.InitLowerLevelCitizen(client);
            client.clientIntent = StoreClient.ClientIntent.SELL;
            client.cooldown = 1;
            client.nonShootable = true;
            client.isBargainAvailable = false;
            bool stocked = false;
            client.mainDialogue.SetText(
                client.displayName,
                "你有看到一只凑企鹅吗？我带了它爱吃的鱼罐头。")
                .SetEndAction(delegate
                {
                    if (!stocked)
                    {
                        stocked = true;
                        StockMerchant();
                    }
                });
            client.onItemSold = delegate(GameItem item, int _)
            {
                if (item != null && item.IsTag(NestItemContent.NestTag))
                {
                    foreach (GameItem child in GraphUtils.FindAllChildrenType<GameItem>(item))
                    {
                        GeneralHelper.SetItemOwned(child, true);
                    }
                    NestService.Register(item);
                    // Do not reuse the 13.77 s cou-penguin clip here; it is not an opening line.
                    ModEntry.RefreshPet();
                    ModEntry.CheerPet();
                }
            };
            ModHelper.SetClientSource(client, ModEntry.ModId);
            client.AddBasicDialog();
            client.CompleteClientCreation();
            return client;
        }

        private static void StockMerchant()
        {
            if (!ModEntry.RuntimeEnabled || PlayerStore.Instance == null)
            {
                return;
            }
            if (!NestService.HasNest)
            {
                GameItem nest = NestService.CreateNest(owned: false);
                if (nest != null)
                {
                    PlayerStore.Instance.AddDirectSellingItemToTable(nest, isOwend: false);
                }
            }
            List<string> candidates = new List<string>
            {
                "small_morsel",
                "morsel",
                "small_fish_fillet",
                "cup_noodle",
                "processed_cheese",
                "processed_milk",
                "processed_juice",
                "processed_meat",
                "li_eat_snackbar"
            };
            int stockCount = Math.Min(candidates.Count, UnityEngine.Random.Range(4, 11));
            List<string> stockedFood = new List<string>();
            while (candidates.Count > 0 && stockedFood.Count < stockCount)
            {
                int index = UnityEngine.Random.Range(0, candidates.Count);
                string foodId = candidates[index];
                candidates.RemoveAt(index);
                if (!DirectoryMaster.Has<GameItem>(foodId))
                {
                    continue;
                }
                GameItem food = ItemSpawner.Spawn(foodId);
                if (food == null)
                {
                    ModEntry.LogError("Pet merchant food is unavailable: " + foodId);
                    continue;
                }
                PlayerStore.Instance.AddDirectSellingItemToTable(food, isOwend: false);
                stockedFood.Add(foodId);
            }
            ModEntry.LogInfo("Pet merchant food stock: " + string.Join(", ", stockedFood));
        }
    }
}
