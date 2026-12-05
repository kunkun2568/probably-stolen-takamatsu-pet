using System;
using System.Collections.Generic;
using System.Linq;

namespace TakamatsuPet
{
    internal static class NestService
    {
        internal const string LostIdKey = "lost_nest_id";
        internal const string LostKindKey = "lost_nest_kind";
        internal const string LostDayKey = "lost_nest_day";
        internal const string RecoveringKey = "nest_recovering";
        private static readonly HashSet<GameItem> lifecycleHooks = new HashSet<GameItem>();
        private static GameItem current;

        internal static GameItem CurrentNest
        {
            get
            {
                ValidateCurrent();
                if (IsOwnedAndAlive(current))
                {
                    return current;
                }
                current = null;
                RebindAfterLoad();
                return current;
            }
        }

        internal static bool HasNest => CurrentNest != null;
        internal static bool HasTrackedNest => IsOwnedAndAlive(current);

        internal static void Register(GameItem nest)
        {
            if (!IsOwnedAndAlive(nest))
            {
                return;
            }
            if (current != null && !ReferenceEquals(current, nest) && IsOwnedAndAlive(current))
            {
                ModEntry.LogError("Duplicate penguin nest detected; existing nest kept.");
                return;
            }
            current = nest;
            MarkRecovered(nest);
        }

        internal static GameItem CreateNest(bool owned)
        {
            if (HasNest)
            {
                ModEntry.LogError("Nest creation blocked because a live nest already exists.");
                return null;
            }
            GameItem nest = NestItemContent.CreateNest();
            if (nest == null)
            {
                return null;
            }
            GeneralHelper.SetItemOwned(nest, owned);
            if (!EnsureContents(nest))
            {
                nest.Destroy();
                current = null;
                return null;
            }
            nest.DisableTag(NestItemContent.EnabledTag);
            current = owned ? nest : null;
            if (owned)
            {
                MarkRecovered(nest);
            }
            return nest;
        }

        internal static bool EnsureContents(GameItem nest)
        {
            if (nest == null || SaveManager.IsDecoding)
            {
                return false;
            }
            NestItemContent.ConfigureNest(nest);
            AttachLifecycleHook(nest);
            GameSlotInventory residentSlot = NestItemContent.GetResidentSlot(nest);
            GameSlotInventory guideSlot = NestItemContent.GetGuideSlot(nest);
            if (residentSlot == null || guideSlot == null || NestItemContent.GetFoodGrid(nest) == null)
            {
                ModEntry.LogError("Nest window storage is incomplete.");
                return false;
            }
            if (residentSlot.childItem == null)
            {
                GameItem resident = ResidentContent.CreateResident();
                if (resident == null || !residentSlot.UncheckedAccept(resident))
                {
                    ModEntry.LogError("Could not create the penguin resident.");
                    return false;
                }
                GeneralHelper.SetItemOwned(resident, GeneralHelper.IsItemOwned(nest));
            }
            if (guideSlot.childItem == null)
            {
                GameItem guide = NestItemContent.CreateGuide();
                if (guide == null || !guideSlot.UncheckedAccept(guide))
                {
                    ModEntry.LogError("Could not create the nest guide item.");
                    return false;
                }
                GeneralHelper.SetItemOwned(guide, GeneralHelper.IsItemOwned(nest));
            }
            if (!residentSlot.childItem.IsID(ResidentContent.ItemId) || !guideSlot.childItem.IsID(NestItemContent.GuideItemId))
            {
                ModEntry.LogError("Nest proxy children have unexpected item identifiers.");
                return false;
            }
            ResidentContent.ConfigureResident(residentSlot.childItem);
            NestItemContent.ConfigureGuide(guideSlot.childItem);
            return true;
        }

        internal static void RebindAfterLoad()
        {
            if (EmporiumEntry.Instance == null || EmporiumEntry.Instance.invElement == null)
            {
                return;
            }
            List<GameItem> nests = GraphUtils.FindAllChildrenType<GameItem>(
                EmporiumEntry.Instance.invElement,
                item => item != null && item.IsTag(NestItemContent.NestTag));
            List<GameItem> liveOwned = nests.Where(IsOwnedAndAlive).ToList();
            if (liveOwned.Count > 1)
            {
                ModEntry.LogError($"Found {liveOwned.Count} owned nests; only the first will be active.");
            }
            current = liveOwned.FirstOrDefault();
            if (current != null)
            {
                EnsureContents(current);
                MarkRecovered(current);
            }
        }

        internal static void Tick(bool allowSearch)
        {
            if (!ModEntry.RuntimeEnabled)
            {
                return;
            }
            ValidateCurrent();
            if (allowSearch && !IsOwnedAndAlive(current))
            {
                RebindAfterLoad();
            }
        }

        internal static void AttachLifecycleHook(GameItem nest)
        {
            if (nest == null || !lifecycleHooks.Add(nest))
            {
                return;
            }
            nest.onSlotAddItemFunc = (Action<GameItem, GameInventory, SlotMarker>)Delegate.Combine(
                nest.onSlotAddItemFunc,
                new Action<GameItem, GameInventory, SlotMarker>(OnNestMoved));
        }

        private static void OnNestMoved(GameItem nest, GameInventory inventory, SlotMarker marker)
        {
            if (!ModEntry.RuntimeEnabled || !ReferenceEquals(current, nest))
            {
                return;
            }
            if (IsInTrash(nest))
            {
                MarkLost(nest, "trashed");
            }
            else if (!GeneralHelper.IsItemEffectivelyOwned(nest))
            {
                MarkLost(nest, "stolen");
            }
            ModEntry.RefreshPet();
        }

        private static void ValidateCurrent()
        {
            if (current == null)
            {
                return;
            }
            if (current is GameItemElement element && element.IsDestroyed())
            {
                MarkLost(current, "destroyed");
                return;
            }
            if (IsInTrash(current))
            {
                MarkLost(current, "trashed");
                return;
            }
            if (!GeneralHelper.IsItemEffectivelyOwned(current))
            {
                MarkLost(current, "stolen");
            }
        }

        internal static bool IsInTrash(GameItem nest)
        {
            if (nest?.parentInventory == null || EmporiumEntry.Instance == null)
            {
                return false;
            }
            if (ReferenceEquals(nest.parentInventory, EmporiumEntry.Instance.trashcanInvElement))
            {
                return true;
            }
            return GraphUtils.FindParentsType<GameItem>(nest.parentInventory).Any(parent => parent.IsID("trashcan"));
        }

        internal static void MarkStolen(GameItem nest)
        {
            if (nest != null && nest.IsTag(NestItemContent.NestTag))
            {
                MarkLost(nest, "stolen");
            }
        }

        internal static void MarkTrashed(GameItem nest)
        {
            if (nest != null && nest.IsTag(NestItemContent.NestTag))
            {
                MarkLost(nest, "trashed");
            }
        }

        private static void MarkLost(GameItem nest, string kind)
        {
            if (nest == null)
            {
                return;
            }
            int id = nest.GetUniqueID();
            if (ModHelper.GetModDataInt(ModEntry.ModId, LostIdKey, 0) == id && id != 0)
            {
                current = null;
                return;
            }
            int day = StoreStation.Instance != null ? StoreStation.Instance.dayCounter : 0;
            ModHelper.SetModDataInt(ModEntry.ModId, LostIdKey, id);
            ModHelper.SetModData(ModEntry.ModId, LostKindKey, kind);
            ModHelper.SetModDataInt(ModEntry.ModId, LostDayKey, day);
            ModHelper.SetModDataBool(ModEntry.ModId, RecoveringKey, true);
            string message = HungerService.GetLossDialogue(nest, kind);
            ModEntry.DetachPetWithLoss(message);
            current = null;
            ModEntry.LogInfo($"Nest lost: kind={kind}, id={id}, day={day}");
        }

        private static void MarkRecovered(GameItem nest)
        {
            if (!ModHelper.GetModDataBool(ModEntry.ModId, RecoveringKey, false))
            {
                return;
            }
            ModHelper.SetModDataBool(ModEntry.ModId, RecoveringKey, false);
            ModHelper.SetModDataInt(ModEntry.ModId, LostIdKey, 0);
            ModHelper.SetModData(ModEntry.ModId, LostKindKey, "");
            ModEntry.LogInfo("Nest recovered: " + nest.uniqueId);
        }

        internal static bool IsNestVisible(GameItem nest)
        {
            if (!IsOwnedAndAlive(nest))
            {
                return false;
            }
            GameItemElement element = nest as GameItemElement;
            return element != null
                && element.rectTransform != null
                && element.rectTransform.gameObject.activeInHierarchy;
        }

        internal static bool IsNestAvailableInStore(GameItem nest)
        {
            if (!IsOwnedAndAlive(nest) || PlayerStore.Instance == null || EmporiumEntry.Instance == null)
            {
                return false;
            }
            if (MapUIManager.Instance != null && MapUIManager.Instance.isOutside)
            {
                return false;
            }
            GameInventory inventory = nest.parentInventory;
            GameItem parent = inventory?.GetParentItem();
            while (parent != null)
            {
                inventory = parent.parentInventory;
                parent = inventory?.GetParentItem();
            }
            return ReferenceEquals(inventory, EmporiumEntry.Instance.invElement);
        }

        internal static bool IsOwnedAndAlive(GameItem nest)
        {
            // The recovering marker identifies the lost item for the save, not a permanent ban:
            // once the same nest is back, owned and not in the trash, RebindAfterLoad may recover it.
            if (nest == null || !nest.IsTag(NestItemContent.NestTag) || !GeneralHelper.IsItemEffectivelyOwned(nest))
            {
                return false;
            }
            GameItemElement element = nest as GameItemElement;
            return element == null || !element.IsDestroyed();
        }

        internal static void Clear()
        {
            current = null;
            lifecycleHooks.Clear();
        }
    }
}
