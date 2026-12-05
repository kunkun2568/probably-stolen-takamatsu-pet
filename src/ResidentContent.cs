using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace TakamatsuPet
{
    internal static class ResidentContent
    {
        internal const string ItemId = "rat";
        internal const string ResidentTag = "TAKAMATSU_PENGUIN_RESIDENT";
        internal const string SpeciesId = "TAKAMATSU_PENGUIN";
        internal static AnimalSpecies Species { get; private set; }

        internal static void RegisterSpecies()
        {
            if (Species != null)
            {
                return;
            }
            Species = new AnimalSpecies
            {
                speciesID = SpeciesId,
                displayNameKey = "takamatsu_penguin_species",
                spritePrefix = "pet_00",
                immunityThreshold = 50f,
                immunityRegenThreshold = 25f,
                happySoundEffect = ModEntry.VoiceKey, // registration runs before text load; refreshed by RefreshVoiceKey
                growthStages = new[] { 0, 1, 3, 5, 11, 14 },
                weightStages = new[] { 5, 50, 200, 350, 450, 400 },
                spriteByWeight = new Dictionary<int, string> { { 0, "pet_00" } },
                geneticTraitIDs = new List<string>
                {
                    "ANIMAL_GROWTH_RATE_TAG",
                    "ANIMAL_HUNGER_RATE_TAG",
                    "ANIMAL_FERTILITY_TAG",
                    "ANIMAL_LITTER_SIZE_TAG",
                    "ANIMAL_IMMUNITY_TAG",
                    "ANIMAL_MAX_HEALTH_TAG",
                    "ANIMAL_LONGEVITY_TAG"
                },
                geneticBaseValues = new Dictionary<string, float>
                {
                    { "ANIMAL_GROWTH_RATE_TAG", 1f },
                    { "ANIMAL_HUNGER_RATE_TAG", 200f },
                    { "ANIMAL_FERTILITY_TAG", 0f },
                    { "ANIMAL_LITTER_SIZE_TAG", 1f },
                    { "ANIMAL_IMMUNITY_TAG", 100f },
                    { "ANIMAL_MAX_HEALTH_TAG", 100f },
                    { "ANIMAL_LONGEVITY_TAG", 1f }
                },
                baseStats = new Dictionary<string, float>
                {
                    { "ANIMAL_GESTATION_PERIOD_TAG", 3f },
                    { "ANIMAL_FERTILITY_TAG", 0f },
                    { "ANIMAL_LITTER_SIZE_TAG", 1f },
                    { "ANIMAL_LITTER_SIZE_VARIANCE_TAG", 0f },
                    { "ANIMAL_HUNGER_TAG", 1000f },
                    { "ANIMAL_MAX_HUNGER_TAG", 1000f },
                    { "ANIMAL_GROWTH_RATE_TAG", -1f },
                    { "ANIMAL_HUNGER_RATE_TAG", -1f },
                    { "ANIMAL_MAX_MATING_COUNT_TAG", 0f },
                    { "ANIMAL_IMMUNITY_TAG", -1f },
                    { "ANIMAL_MAX_HEALTH_TAG", -1f },
                    { "ANIMAL_LONGEVITY_TAG", -1f },
                    { "ANIMAL_HEALTH_TAG", 0f }
                }
            };
            AnimalSpecies.All[SpeciesId] = Species;
        }

        internal static void RefreshVoiceKey()
        {
            if (Species != null)
            {
                Species.happySoundEffect = ModEntry.ActiveVoiceKey;
            }
        }

        internal static GameItem CreateResident()
        {
            RegisterSpecies();
            GameItem item = DirectoryMaster.Item(ItemId);
            if (item == null)
            {
                ModEntry.LogError("The vanilla rat proxy is unavailable.");
                return null;
            }
            ConfigureResident(item);
            return item;
        }

        internal static void ConfigureResident(GameItem item)
        {
            if (item == null)
            {
                return;
            }
            bool initialize = !item.IsTag(ResidentTag);
            item.SetSprite("Items/items_husbandry", "rat_s_m");
            item.useSpriteFromMod = false;
            item.SetShape(new GridShapeBuilder(2, 3).SetDataFill(1).Build());
            item.name = ModEntry.ActiveDisplayName;
            item.shortDescription = "企鹅窝的居民。悬停查看动物属性；开启基因扫描仪可查看基因。";
            item.flavorText = "咕咕嘎嘎。";
            item.unitValue = 0L;
            item.SetGameItemType("NOT_FOR_RESALE");
            if (initialize)
            {
                GeneticHelper.SetToDefault(item, Species);
                item.ModifyTag("ANIMAL_MAX_HUNGER_TAG", delegate(TagState state)
                {
                    state.Enable().SetFloat(1000f);
                });
                item.ModifyTag("ANIMAL_HUNGER_TAG", delegate(TagState state)
                {
                    state.Enable().SetFloat(1000f);
                });
                HungerService.Initialize(item);
            }
            item.EnableTag(ResidentTag);
            item.onCycleEndSlotItemFunc = delegate(GameItem current, GameInventory _, SlotMarker _)
            {
                HungerService.ProcessDaily(current);
            };
            item.mayInventoryRemoveItemFunc = (GameItem _, GameInventory _) => false;
            item.mayStackItemFunc = (GameItem _, GameItem _) => false;
            item.mayToggleSlotItemFunc = (GameItem current, GameInventory _, SlotMarker _) => GeneralHelper.IsItemOwned(current);
            item.canToggleSlotItemFunc = (GameItem current, GameInventory _, SlotMarker _) => GeneralHelper.IsItemOwned(current);
            item.onToggleSlotItemFunc = delegate(GameItem current, GameInventory _, SlotMarker _)
            {
                GameItem nest = current.parentInventory?.GetParentItem();
                if (nest != null && nest.IsTag(NestItemContent.NestTag))
                {
                    nest.ToggleSlotItem();
                }
            };
            ModHelper.SetSource(item, ModEntry.ModId, "高松灯企鹅桌宠");
            item.Validate();
        }
    }

    [HarmonyPatch(typeof(AnimalSpecies), nameof(AnimalSpecies.GetDisplayName))]
    internal static class ResidentSpeciesNamePatch
    {
        private static bool Prefix(AnimalSpecies __instance, ref string __result)
        {
            if (!ModEntry.RuntimeEnabled || __instance == null || __instance.speciesID != ResidentContent.SpeciesId)
            {
                return true;
            }
            __result = ModEntry.ActiveDisplayName;
            return false;
        }
    }

    [HarmonyPatch(typeof(HusbandryHelper), nameof(HusbandryHelper.GetSpecies))]
    internal static class ResidentSpeciesLookupPatch
    {
        private static void Postfix(GameItem item, ref AnimalSpecies __result)
        {
            if (!ModEntry.RuntimeEnabled)
            {
                return;
            }
            if (item != null && item.IsTag(ResidentContent.ResidentTag) && ResidentContent.Species != null)
            {
                __result = ResidentContent.Species;
            }
        }
    }

    [HarmonyPatch(typeof(GameItemElement), "ResolveItemSprite")]
    internal static class ResidentSpritePatch
    {
        private static void Postfix(GameItemElement __instance, ref Sprite __result)
        {
            if (!ModEntry.RuntimeEnabled || __instance == null || !__instance.IsTag(ResidentContent.ResidentTag))
            {
                return;
            }
            GameItem nest = __instance.parentInventory?.GetParentItem();
            string spriteKey = nest != null && nest.IsTag(NestItemContent.EnabledTag) ? "resident_outside" : "resident_rest";
            Sprite replacement = SpriteGeometry.Create(spriteKey, __result, heightCells: 3);
            if (replacement != null)
            {
                __result = replacement;
            }
        }
    }
}
