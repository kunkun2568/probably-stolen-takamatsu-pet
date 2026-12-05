using System;
using System.Collections.Generic;
using UnityEngine;

namespace TakamatsuPet
{
    public sealed class ModEntry : IMod
    {
        internal const string ModId = "takamatsu_pet";
        internal const string VoiceKey = "cou-penguin";
        internal const string DefaultDisplayName = "高松灯企鹅";

        // Character data overrides once the text library loads; constants are the fallback before that.
        internal static string ActiveVoiceKey => TextLibrary.CharacterVoiceKey ?? VoiceKey;
        internal static string ActiveDisplayName => TextLibrary.CharacterDisplayName ?? DefaultDisplayName;
        internal const string InstallDayKey = "install_day";
        internal const string InitialOfferDoneKey = "initial_offer_done";
        internal const string InitialOfferDayKey = "initial_offer_day";
        internal const string DesktopXKey = "desktop_x";
        internal const string DesktopYKey = "desktop_y";
        internal const string WakeSoundPendingKey = "wake_sound_pending";
        private const string DeskScanDayKey = "desk_scan_day";
        private static ModLog log;
        private static PetController pet;
        private static NestWatcher watcher;
        internal static bool RuntimeEnabled { get; private set; }

        public void Init(ModManifest manifest)
        {
            log = new ModLog(manifest);
            log.Log("Init completed");
        }

        public void OnEnable()
        {
            RuntimeEnabled = true;
            ResidentContent.RegisterSpecies();
            NestItemContent.RefreshItemDirectory();
            ModHook.OnModItemDirectoryInit += RegisterContent;
            ModHook.OnModAssetsLoaded += OnAssetsLoaded;
            ModHook.OnGameLoadedLate += OnGameLoaded;
            ModHook.OnGenerateCustomerVeryEarly += AdoptionService.OnGenerateCustomerVeryEarly;
            ModHook.OnShutterOpenedLate += OnOpening;
            ModHook.OnLeavingStoreLate += HidePetOutside;
            ModHook.OnReturningStoreLate += RestorePetInStore;
            AdoptionService.RegisterMerchantPool();
            PetMerchantPhone.Register();
            log.Log("Hooks enabled; vanilla save proxies active");
        }

        public void OnDisable()
        {
            RuntimeEnabled = false;
            ModHook.OnModItemDirectoryInit -= RegisterContent;
            ModHook.OnModAssetsLoaded -= OnAssetsLoaded;
            ModHook.OnGameLoadedLate -= OnGameLoaded;
            ModHook.OnGenerateCustomerVeryEarly -= AdoptionService.OnGenerateCustomerVeryEarly;
            ModHook.OnShutterOpenedLate -= OnOpening;
            ModHook.OnLeavingStoreLate -= HidePetOutside;
            ModHook.OnReturningStoreLate -= RestorePetInStore;
            DestroyPet();
            if (watcher != null)
            {
                UnityEngine.Object.Destroy(watcher.gameObject);
                watcher = null;
            }
            NestService.Clear();
            PetMerchantPhone.Unregister();
        }

        private static void RegisterContent(ModItemDirectory directory)
        {
            NestItemContent.RegisterContent(directory);
            log.Log("Native proxy mode: no custom item factories registered");
        }

        private static void OnAssetsLoaded(LoadedMod mod)
        {
            if (mod.Manifest.ID != ModId)
            {
                return;
            }
            log.Log($"Assets ready: {mod.Sprites.Count} sprites, {mod.Sounds.Count} sounds");
            NestItemContent.RefreshItemDirectory();
            TextLibrary.Reload();
            ResidentContent.RefreshVoiceKey();
            VoiceLibrary.Reload(mod.FolderPath);
            RegisterCustomerSprite();
            RefreshPet();
        }

        private static void OnGameLoaded()
        {
            NestItemContent.RefreshItemDirectory();
            RegisterCustomerSprite();
            PetMerchantPhone.EnsurePhoneContact();
            if (ModHelper.GetModDataInt(ModId, InstallDayKey, -1) < 0 && StoreStation.Instance != null)
            {
                ModHelper.SetModDataInt(ModId, InstallDayKey, StoreStation.Instance.dayCounter);
            }
            NestService.RebindAfterLoad();
            if (watcher == null)
            {
                watcher = NestWatcher.Create();
            }
            RefreshPet();
            log.Log($"Game loaded; nest present={NestService.HasNest}");
        }

        private static void OnOpening()
        {
            PetMerchantPhone.EnsurePhoneContact();
            RefreshPet();
            bool wake = ModHelper.GetModDataBool(ModId, WakeSoundPendingKey, false);
            if (wake)
            {
                ModHelper.SetModDataBool(ModId, WakeSoundPendingKey, false);
                PlayRandomGugugaga();
            }
            if (wake && pet != null)
            {
                // The gugugaga is on the pet source; keep the desk report from talking over it.
                VoiceRuntime.RunAfterSound(RunDailyDeskScan);
            }
            else
            {
                RunDailyDeskScan();
            }
        }

        private static void RunDailyDeskScan()
        {
            if (pet == null || !pet.gameObject.activeSelf || StoreStation.Instance == null)
            {
                return;
            }
            int day = StoreStation.Instance.dayCounter;
            if (ModHelper.GetModDataInt(ModId, DeskScanDayKey, -1) == day)
            {
                return;
            }
            ModHelper.SetModDataInt(ModId, DeskScanDayKey, day);
            pet.StartDeskReport();
            log.Log($"Daily desk appraisal started for day {day}");
        }

        internal static void RefreshPet()
        {
            try
            {
                if (!RuntimeEnabled)
                {
                    DestroyPet();
                    return;
                }
                GameItem nest = NestService.CurrentNest;
                bool shouldShow = nest != null
                    && nest.IsTag(NestItemContent.EnabledTag)
                    && NestItemContent.GetResident(nest) != null
                    && NestService.IsNestAvailableInStore(nest);
                if (!shouldShow)
                {
                    DestroyPet();
                    return;
                }
                if (pet == null)
                {
                    pet = PetController.Create(log);
                }
                pet.BindNest(nest);
            }
            catch (Exception ex)
            {
                LogError($"Pet refresh failed: {ex}");
            }
        }

        internal static void DetachPetWithLoss(string message)
        {
            LogInfo(message);
            if (pet != null)
            {
                PetController closing = pet;
                pet = null;
                closing.ShowLossAndDestroy(message);
            }
        }

        private static void DestroyPet()
        {
            if (pet != null)
            {
                pet.BindNest(null);
                UnityEngine.Object.Destroy(pet.gameObject);
                pet = null;
            }
        }

        internal static void RegisterCustomerSprite()
        {
            if (SpriteDict.Instance == null || SpriteDict.Instance.spriteDictionary == null)
            {
                return;
            }
            LoadedMod mod = ModLoader.Mods.Find(m => m.Manifest.ID == ModId);
            if (mod != null && mod.Sprites.TryGetValue("pet_00", out Sprite sprite) && sprite != null)
            {
                SpriteDict.Instance.spriteDictionary[AdoptionService.CustomerSpriteKey] = sprite;
            }
            if (!string.IsNullOrEmpty(AdoptionService.MerchantBaseSpriteKey)
                && SpriteDict.Instance.spriteDictionary.TryGetValue(AdoptionService.MerchantBaseSpriteKey, out Sprite merchantBase))
            {
                Sprite merchantSprite = SpriteGeometry.Create("merchant_placeholder", merchantBase);
                if (merchantSprite != null)
                {
                    SpriteDict.Instance.spriteDictionary[AdoptionService.MerchantSpriteKey] = merchantSprite;
                }
            }
        }

// StoreClient dialogues are not pet bubbles, so they use the loader's top-level sounds.
        internal static void PlaySoundKey(string key)
        {
            VoiceRuntime.PlayGame(key);
        }

        internal static void CheerPet()
        {
            if (pet != null)
            {
                pet.Cheer();
            }
        }

        // The click rotation prefers the owner's 凑企鹅 zip audio; local TTS lines fill the rest.
        private static readonly string[] ClickZipKeys =
        {
            "gugugaga-00", "gugugaga-01", "gugugaga-02", "gugugaga-03", "gugugaga-04",
            "click-hey", "click-ha", "click-tangxiao", "click-tangku", "click-dasima1",
            "click-dasima2", "click-cnmd", "click-cnmd-qianzao", "click-chunriying",
            "click-ouneigai", "click-nangnangnang", "click-shouji", "click-shouji2",
            "click-aiyin-tangxiao", "click-siren-xiaosheng", "click-kangkang", "click-linggangu"
        };
        private static readonly string[] ClickZipTexts =
        {
            "咕咕嘎嘎！", "咕咕嘎嘎！", "咕咕嘎嘎！", "咕咕嘎嘎！", "咕咕嘎嘎！",
            "hey？", "哈？", "嘿嘿……", "呜……呜……", "我操了老铁。", "哈哈哈……",
            "我操。", "我操。", "为什么要演奏春日影。", "偶内该……拜托。", "囔囔囔……",
            "呜啊！", "呜啊！", "嘿嘿……", "哈哈哈……", "看看企鹅。", "灵感菇。"
        };

        internal static void PlayAdoptionLine()
        {
            LoadedMod mod = ModLoader.Mods.Find(m => m.Manifest.ID == ModId);
            if (mod == null || !mod.Sounds.TryGetValue("adoption_line", out AudioClip clip) || clip == null)
            {
                log.Log("Adoption line missing");
                return;
            }
            VoiceRuntime.PlayAdoption(clip);
            log.Log($"Adoption line played, length={clip.length:0.00}s");
        }

        internal static void PlayClickLine()
        {
            if (!RuntimeEnabled || pet == null || !pet.gameObject.activeSelf)
            {
                return;
            }
            float roll = UnityEngine.Random.value;
            // 10% the old 13.77 s cou-penguin clip, no bubble (its text does not match 咕咕嘎嘎).
            if (roll < 0.1f)
            {
                VoiceRuntime.PlayPet(ActiveVoiceKey);
                return;
            }
            // 60% the owner's zip audio, with the matching onomatopoeia/meme text.
            if (roll < 0.7f)
            {
                int index = UnityEngine.Random.Range(0, ClickZipKeys.Length);
                pet.ShowText(ClickZipTexts[index]);
                VoiceRuntime.PlayPet(ClickZipKeys[index]);
                return;
            }
            // 30% local TTS pet.click pool.
            if (TextLibrary.TryGet("pet.click", out IReadOnlyList<string> texts) && texts != null && texts.Count > 0)
            {
                pet.Say(texts[UnityEngine.Random.Range(0, texts.Count)]);
            }
            else
            {
                pet.Say("咕咕嘎嘎！");
            }
        }

        internal static void PlayRandomGugugaga()
        {
            if (!RuntimeEnabled)
            {
                return;
            }
            string key = "gugugaga-" + UnityEngine.Random.Range(0, 7).ToString("00");
            bool visible = pet != null && pet.gameObject.activeSelf;
            if (visible)
            {
                VoiceRuntime.PlayPet(key);
                pet.ShowText("咕咕嘎嘎！");
                pet.PlayWakeAction();
            }
            else
            {
                PlaySoundKey(key);
            }
        }

        internal static void PlayShakePet()
        {
            if (RuntimeEnabled && pet != null && pet.gameObject.activeSelf)
            {
                pet.PlayShakeAction();
            }
        }

        internal static void PlayRandomSwear()
        {
            if (!RuntimeEnabled || pet == null || !pet.gameObject.activeSelf)
            {
                return;
            }
            GameItem nest = NestService.CurrentNest;
            int weight = nest != null ? HungerMath.ProfanityWeight(HungerService.GetMood(nest)) : 3;
            string pool = weight >= 3 ? "swear.strong" : weight >= 2 ? "swear.harmonic" : "swear.light";
            if (TextLibrary.TryGet(pool, out IReadOnlyList<string> texts) && texts != null && texts.Count > 0)
            {
                string text = texts[UnityEngine.Random.Range(0, texts.Count)];
                pet.Say(text);
                log.Log($"Manual wake line: {text}");
            }
        }

        internal static void LogInfo(string message)
        {
            if (log != null)
            {
                log.Log(message);
            }
            else
            {
                Debug.Log("[高松灯企鹅桌宠]: " + message);
            }
        }

        internal static void LogError(string message)
        {
            if (log != null)
            {
                log.Error(message);
            }
            else
            {
                Debug.LogError("[高松灯企鹅桌宠]: " + message);
            }
        }

        private static void HidePetOutside()
        {
            DestroyPet();
        }

        private static void RestorePetInStore()
        {
            NestService.RebindAfterLoad();
            RefreshPet();
        }
    }
}
