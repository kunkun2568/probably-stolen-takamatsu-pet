using HarmonyLib;

namespace TakamatsuPet
{
    // UpdateConditions is an empty stub in the shipped game code; the context menu labels come from
    // a prefab node ("ContextMenuNode"), so the nest label must be enforced every frame while the
    // handler is active. OnEventUpdate runs per frame with the menu open.
    [HarmonyPatch(typeof(ItemContextHandler), "OnEventUpdate")]
    internal static class ContextTextPatches
    {
        private static readonly AccessTools.FieldRef<ItemContextHandler, GameItem> currentItem =
            AccessTools.FieldRefAccess<ItemContextHandler, GameItem>("currentItem");
        private static readonly AccessTools.FieldRef<ItemContextHandler, RichTextElement> buttonToggle =
            AccessTools.FieldRefAccess<ItemContextHandler, RichTextElement>("buttonToggle");
        private static readonly AccessTools.FieldRef<RichTextElement, TreeNodeRender> textNode =
            AccessTools.FieldRefAccess<RichTextElement, TreeNodeRender>("textNode");
        private static bool loggedOnce;

        private static void Postfix(ItemContextHandler __instance)
        {
            if (!ModEntry.RuntimeEnabled)
            {
                return;
            }
            try
            {
                GameItem item = currentItem(__instance);
                RichTextElement button = buttonToggle(__instance);
                if (item == null || button == null)
                {
                    return;
                }
                GameItem nest = item.IsTag(NestItemContent.NestTag)
                    ? item
                    : item.parentInventory?.GetParentItem();
                if (nest == null || !nest.IsTag(NestItemContent.NestTag))
                {
                    return;
                }
                TreeNodeRender node = textNode(button);
                if (node?.text == null)
                {
                    if (!loggedOnce)
                    {
                        loggedOnce = true;
                        ModEntry.LogInfo("Nest context label skipped: toggle text node not ready");
                    }
                    return;
                }
                string label = nest.IsTag(NestItemContent.EnabledTag) ? "回窝" : "放出";
                if (node.text.text != label)
                {
                    node.text.text = label;
                    if (!loggedOnce)
                    {
                        loggedOnce = true;
                        ModEntry.LogInfo("Nest context label set: " + label);
                    }
                }
            }
            catch (System.Exception ex)
            {
                if (!loggedOnce)
                {
                    loggedOnce = true;
                    ModEntry.LogError("Nest context label patch failed: " + ex);
                }
            }
        }
    }
}
