using System.Linq;

namespace TakamatsuPet
{
    internal static class HungerService
    {
        internal const string LastFedDayTag = "TAKAMATSU_LAST_FED_DAY";
        internal const string LastHungerDayTag = "TAKAMATSU_LAST_HUNGER_DAY";
        internal const string ForcedAwakeDayTag = "TAKAMATSU_FORCED_AWAKE_DAY";

        internal static void Initialize(GameItem resident)
        {
            int day = CurrentDay();
            SetInt(resident, LastFedDayTag, day);
            SetInt(resident, LastHungerDayTag, day);
            SetInt(resident, ForcedAwakeDayTag, -1);
            resident.DisableTag("ANIMAL_IS_STARVING_TAG");
        }

        internal static bool ProcessDaily(GameItem resident)
        {
            if (!ModEntry.RuntimeEnabled || resident == null)
            {
                return false;
            }
            GameItem nest = resident.parentInventory?.GetParentItem();
            if (nest == null || !nest.IsTag(NestItemContent.NestTag))
            {
                return false;
            }
            int day = CurrentDay();
            if (GetInt(resident, LastHungerDayTag, -1) == day)
            {
                return false;
            }

            float calories = resident.GetTagReadonly("ANIMAL_HUNGER_TAG").GetFloat();
            GameItem food = FindFood(nest);
            int foodCalories = food != null ? food.GetTagReadonly(FoodItemHelper.CALORIE_VALUE_TAG).GetInt() : 0;
            DailyTick tick = HungerMath.Advance(
                calories,
                GetInt(resident, LastFedDayTag, -1),
                day,
                foodCalories);
            if (tick.Ate && !ConsumeOne(food))
            {
                ModEntry.LogError("Food consumption failed; hunger settlement was not committed.");
                return false;
            }

            resident.ModifyTag("ANIMAL_HUNGER_TAG", delegate(TagState state)
            {
                state.Enable().SetFloat(tick.Calories);
            });
            SetInt(resident, LastFedDayTag, tick.LastFedDay);
            SetInt(resident, LastHungerDayTag, day);
            if (tick.Calories <= 0f)
            {
                resident.EnableTag("ANIMAL_IS_STARVING_TAG");
            }
            else
            {
                resident.DisableTag("ANIMAL_IS_STARVING_TAG");
            }
            if (tick.Sleeping)
            {
                nest.DisableTag(NestItemContent.EnabledTag);
            }
            else if (tick.Calories > 0f)
            {
                // Wake with gugugaga + stretch at the next store opening / daily report.
                ModHelper.SetModDataBool(ModEntry.ModId, ModEntry.WakeSoundPendingKey, true);
            }
            RefreshResidentVisual(nest);
            ModEntry.LogInfo($"Hunger day {day}: calories={tick.Calories}, ate={tick.Ate}, sleeping={tick.Sleeping}");
            ModEntry.RefreshPet();
            return true;
        }

        internal static void OnNestToggled(GameItem nest)
        {
            if (!ModEntry.RuntimeEnabled || nest == null)
            {
                return;
            }
            if (nest.IsTag(NestItemContent.EnabledTag))
            {
                nest.DisableTag(NestItemContent.EnabledTag);
                RefreshResidentVisual(nest);
                ModEntry.RefreshPet();
                return;
            }
            GameItem resident = NestItemContent.GetResident(nest);
            if (resident != null)
            {
                float calories = resident.GetTagReadonly("ANIMAL_HUNGER_TAG").GetFloat();
                int day = CurrentDay();
                if (calories <= 0f && GetInt(resident, LastFedDayTag, -1) != day)
                {
                    SetInt(resident, ForcedAwakeDayTag, day);
                }
            }
            nest.EnableTag(NestItemContent.EnabledTag);
            RefreshResidentVisual(nest);
            ModEntry.RefreshPet();
            ModEntry.PlayRandomSwear();
        }

        private static void RefreshResidentVisual(GameItem nest)
        {
            GameItem resident = NestItemContent.GetResident(nest);
            if (resident != null)
            {
                resident.SetSprite("Items/items_husbandry", "rat_s_m");
                resident.useSpriteFromMod = false;
                resident.Validate();
            }
            if (OverlayHandler.current != null)
            {
                OverlayHandler.current.UpdateInventoryStateUI();
            }
        }

        internal static PetMood GetMood(GameItem nest)
        {
            GameItem resident = NestItemContent.GetResident(nest);
            if (resident == null)
            {
                return PetMood.Starving;
            }
            int day = CurrentDay();
            return HungerMath.GetMood(
                resident.GetTagReadonly("ANIMAL_HUNGER_TAG").GetFloat(),
                GetInt(resident, ForcedAwakeDayTag, -1),
                day,
                nest.IsTag(NestItemContent.EnabledTag));
        }

        internal static string GetLossDialogue(GameItem nest, string kind)
        {
            if (kind != "trashed")
            {
                return "窝都没了，我先撤了。";
            }
            switch (GetMood(nest))
            {
                case PetMood.Fed:
                    return "我去，这下转生异世界了。";
                case PetMood.Hungry:
                    return "跟着你饿死企鹅了。";
                case PetMood.Furious:
                case PetMood.Starving:
                case PetMood.ForcedAwake:
                default:
                    return "我宁愿去翻垃圾堆，也不回来了。";
            }
        }

        private static GameItem FindFood(GameItem nest)
        {
            GameGridInventory grid = NestItemContent.GetFoodGrid(nest);
            return grid?.childItems.FirstOrDefault(food => NestItemContent.IsAllowedFood(nest, food));
        }

        private static bool ConsumeOne(GameItem food)
        {
            if (food == null)
            {
                return false;
            }
            if (food.unitCount > 1)
            {
                GameItem split = food.GetSplitItem(1);
                if (split == null)
                {
                    return false;
                }
                split.Destroy();
            }
            else
            {
                food.Destroy();
            }
            return true;
        }

        private static int CurrentDay()
        {
            return StoreStation.Instance != null ? StoreStation.Instance.dayCounter : 0;
        }

        private static int GetInt(GameItem item, string tag, int fallback)
        {
            TagState state = item.GetTagReadonly(tag);
            return state.valueEnabled ? state.GetInt() : fallback;
        }

        private static void SetInt(GameItem item, string tag, int value)
        {
            item.ModifyTag(tag, delegate(TagState state)
            {
                state.Enable().SetInt(value);
            });
        }
    }
}
