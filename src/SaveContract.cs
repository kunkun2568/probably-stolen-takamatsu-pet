using System.Collections.Generic;
using HarmonyLib;

namespace TakamatsuPet
{
    internal static class SaveContract
    {
        internal static int NormalizeNodes(IEnumerable<SaveItemNode> nodes)
        {
            if (nodes == null)
            {
                return 0;
            }
            int changes = 0;
            foreach (SaveItemNode node in nodes)
            {
                if (node?.itemState == null)
                {
                    continue;
                }
                if (node.itemState.dict.ContainsKey(NestItemContent.NestTag))
                {
                    changes += Normalize(node, NestItemContent.ItemId, "Items/items_husbandry", "animal_cage");
                }
                if (node.itemState.dict.ContainsKey(ResidentContent.ResidentTag))
                {
                    changes += Normalize(node, ResidentContent.ItemId, "Items/items_husbandry", "rat_s_m");
                    TagState species = node.itemState.dict["ANIMAL_SPECIES_TAG"];
                    if (species == null || species.GetString() != "ANIMAL_RAT")
                    {
                        species = new TagState("ANIMAL_SPECIES_TAG");
                        species.Enable().SetString("ANIMAL_RAT");
                        node.itemState.dict["ANIMAL_SPECIES_TAG"] = species;
                        changes++;
                    }
                }
                if (node.itemState.dict.ContainsKey(NestItemContent.GuideTag))
                {
                    changes += Normalize(node, NestItemContent.GuideItemId, "Items/items_misc", "book3");
                }
            }
            return changes;
        }

        private static int Normalize(SaveItemNode node, string identifier, string atlas, string sprite)
        {
            int changes = 0;
            if (node.identifier != identifier)
            {
                node.identifier = identifier;
                changes++;
            }
            if (node.spriteAtlasPath != atlas)
            {
                node.spriteAtlasPath = atlas;
                changes++;
            }
            if (node.spritePath != sprite)
            {
                node.spritePath = sprite;
                changes++;
            }
            return changes;
        }
    }

    [HarmonyPatch(typeof(SaveManager), nameof(SaveManager.EncodeNodes))]
    internal static class SaveContractPatch
    {
        private static void Postfix(List<SaveItemNode> __result)
        {
            int changes = SaveContract.NormalizeNodes(__result);
            if (changes > 0)
            {
                ModEntry.LogInfo($"Save contract normalized {changes} field(s) to vanilla proxies.");
            }
        }
    }
}
