using System;
using HarmonyLib;
using UnityEngine;

namespace TakamatsuPet
{
    internal static class NestItemContent
    {
        internal const string ItemId = "animal_cage";
        internal const string NestTag = "TAKAMATSU_NEST_TAG";
        internal const string EnabledTag = "TAKAMATSU_PET_ENABLED";
        internal const string GuideItemId = "hydroponic_guide";
        internal const string GuideTag = "TAKAMATSU_PENGUIN_GUIDE";
        internal const int FoodWidth = 10;
        internal const int FoodHeight = 4;

        internal static GameItem CreateNest()
        {
            GameItem nest = DirectoryMaster.Item(ItemId);
            if (nest == null)
            {
                ModEntry.LogError("The vanilla animal_cage proxy is unavailable.");
                return null;
            }
            ConfigureNest(nest);
            return nest;
        }

        internal static void ConfigureNest(GameItem nest)
        {
            if (nest == null)
            {
                return;
            }
            nest.SetSpriteAndShape("Items/items_husbandry", "animal_cage");
            nest.useSpriteFromMod = false;
            nest.SetShape(new GridShapeBuilder(2, 2).SetDataFill(1).Build());
            nest.name = "高松灯企鹅窝";
            nest.shortDescription = "双击打开。窝内有 2×3 企鹅居民、40 格食物栏和说明书；右键切换放出或回窝。";
            nest.flavorText = "窝在，鹅就在。";
            nest.unitValue = 100L;
            nest.unitBaseValue = 100L;
            nest.lateUnitValue = 100L;
            nest.EnableTag(NestTag);
            nest.DisableTag(GeneralHelper.IMPORTANT_TAG);
            nest.ModifyTag("CAGE_SIZE_TAG", delegate(TagState state)
            {
                state.Enable().SetInt(4);
            });
            ModHelper.SetSource(nest, ModEntry.ModId, "高松灯企鹅桌宠");

            GameGridInventory foodGrid = GetFoodGrid(nest);
            GameSlotInventory residentSlot = GetResidentSlot(nest);
            GameSlotInventory guideSlot = GetGuideSlot(nest);
            if (foodGrid == null || residentSlot == null || guideSlot == null)
            {
                ModEntry.LogError("The vanilla cage storage contract is incomplete.");
                return;
            }
            foodGrid.SetShape(FoodWidth, FoodHeight);
            foodGrid.mayInventoryAddItemFunc = (GameItem food, GameInventory _) =>
            {
                bool allowed = IsAllowedFood(nest, food);
                if (!allowed)
                {
                    ModEntry.PlayShakePet();
                }
                return allowed;
            };
            residentSlot.mayInventoryAddItemFunc = (GameItem item, GameInventory _) => item.IsID(ResidentContent.ItemId) && item.IsTag(ResidentContent.ResidentTag);
            residentSlot.mayInventoryRemoveItemFunc = (GameItem _, GameInventory _) => false;
            guideSlot.mayInventoryAddItemFunc = (GameItem item, GameInventory _) => item.IsID(GuideItemId) && item.IsTag(GuideTag);
            guideSlot.mayInventoryRemoveItemFunc = (GameItem _, GameInventory _) => false;

            nest.mayToggleSlotItemFunc = (GameItem item, GameInventory _, SlotMarker _) => GeneralHelper.IsItemOwned(item);
            nest.canToggleSlotItemFunc = (GameItem item, GameInventory _, SlotMarker _) => GeneralHelper.IsItemOwned(item);
            nest.onToggleSlotItemFunc = delegate(GameItem item, GameInventory _, SlotMarker _)
            {
                HungerService.OnNestToggled(item);
            };
            nest.Validate();
        }

        internal static GameItem CreateGuide()
        {
            GameItem guide = DirectoryMaster.Item(GuideItemId);
            if (guide == null)
            {
                ModEntry.LogError("The vanilla hydroponic_guide proxy is unavailable.");
                return null;
            }
            ConfigureGuide(guide);
            return guide;
        }

        internal static void ConfigureGuide(GameItem guide)
        {
            if (guide == null)
            {
                return;
            }
            guide.SetSprite("Items/items_misc", "book3");
            guide.useSpriteFromMod = false;
            guide.name = "企鹅窝说明";
            guide.shortDescription = "企鹅窝附带的饲养、鉴定与模组说明。";
            guide.unitValue = 0L;
            guide.EnableTag(GuideTag);
            guide.canActivateSlotItemFunc = (GameItem _, GameInventory _, SlotMarker _) => HealthData.CanRead();
            guide.mayActivateSlotItemFunc = (GameItem _, GameInventory _, SlotMarker _) => HealthData.CanRead();
            guide.onActivateSlotItemFunc = delegate
            {
                PaperBookRegistry.Open(PaperBookRegistry.FullId(ModEntry.ModId, "penguin_nest_guide"));
            };
            ModHelper.SetSource(guide, ModEntry.ModId, "高松灯企鹅桌宠");
        }

        internal static void RegisterContent(ModItemDirectory directory)
        {
            ResidentContent.RegisterSpecies();
        }

        internal static void RefreshItemDirectory()
        {
            ResidentContent.RegisterSpecies();
            if (PaperBookRegistry.Find(ModEntry.ModId, "penguin_nest_guide") == null)
            {
                LoadedMod mod = ModLoader.Mods.Find(m => m.Manifest.ID == ModEntry.ModId);
                if (mod != null)
                {
                    PaperBookRegistry.LoadMod(mod);
                }
            }
        }

        internal static GameSlotInventory GetResidentSlot(GameItem nest)
        {
            return AnimalCage.GetDispenserSlot(nest);
        }

        internal static GameGridInventory GetFoodGrid(GameItem nest)
        {
            return AnimalCage.GetCageInventory(nest);
        }

        internal static GameSlotInventory GetGuideSlot(GameItem nest)
        {
            return AnimalCage.GetButcherSlot(nest);
        }

        internal static GameItem GetResident(GameItem nest)
        {
            return GetResidentSlot(nest)?.childItem;
        }

        internal static bool IsAllowedFood(GameItem nest, GameItem food)
        {
            if (nest == null || food == null || !GeneralHelper.IsItemOwned(nest, food))
            {
                return false;
            }
            if (!food.IsTag(FoodItemHelper.CALORIE_VALUE_TAG) || food.GetTagReadonly(FoodItemHelper.CALORIE_VALUE_TAG).GetInt() <= 0)
            {
                return false;
            }
            if (food.IsTag("CANNED_FOOD_TAG") || GeneralHelper.IsHazardousWaste(food) || food.IsTag("CONTAINER_TAG"))
            {
                return false;
            }
            if (food.IsTag("FRESH_FOOD_TAG") && food.GetTagReadonly("FRESHNESS_TAG").GetInt() <= 0)
            {
                return false;
            }
            if (food.IsGameItemType(TypeHelper.MEDICAL) || food.IsGameItemType(TypeHelper.MEDICAL_TOOL) || food.IsGameItemType("CHEMICAL_SUPPLIES"))
            {
                return false;
            }
            return food.IsGameItemType(TypeHelper.FOOD)
                || food.IsGameItemType(TypeHelper.FRESH_FOOD)
                || food.IsGameItemType(TypeHelper.PROCESSED_FOOD)
                || food.IsGameItemType(TypeHelper.TREAT)
                || food.IsID("gutterflow_pellet")
                || food.IsID("industrial_fish_feed");
        }
    }

    [HarmonyPatch(typeof(GameItemElement), "ResolveItemSprite")]
    internal static class NestSpritePatch
    {
        private static void Postfix(GameItemElement __instance, ref Sprite __result)
        {
            if (!ModEntry.RuntimeEnabled || __instance == null || !__instance.IsTag(NestItemContent.NestTag))
            {
                return;
            }
            // Penguin resting (release tag off) shows lying in the pod; released shows the empty pod.
            string key = __instance.IsTag(NestItemContent.EnabledTag) ? "nest_empty" : "nest_rest";
            Sprite replacement = SpriteGeometry.Create(key, __result, heightCells: 2);
            if (replacement != null)
            {
                __result = replacement;
            }
        }
    }
}
