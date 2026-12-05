// Stubs for the two game-side entry points the composer and library touch outside the game.
// The Verdict enum mirrors src/AppraisalEngine.cs (that file needs GameItem and is not compiled here).
namespace TakamatsuPet
{
    internal enum Verdict
    {
        Genuine,
        Fake,
        OtherIssue,
        NotApplicable,
        Unknown
    }

    internal static class ModEntry
    {
        internal const string ModId = "takamatsu_pet";
        internal static void LogInfo(string message) { }
        internal static void LogError(string message) => System.Console.Error.WriteLine("[mod] " + message);
    }

    internal sealed class ModManifestStub
    {
        public string ID = "";
    }

    internal sealed class LoadedMod
    {
        public ModManifestStub Manifest = new ModManifestStub();
        public string FolderPath = "";
    }

    internal static class ModLoader
    {
        internal static System.Collections.Generic.List<LoadedMod> Mods = new System.Collections.Generic.List<LoadedMod>();
    }

    // Minimal stand-ins for the game item graph: only what the composer reads (tags and names).
    internal sealed class GameItem
    {
        public string name = "";
        public string identifier = "";
        public string spritePath = "";
        public long Price;
        public System.Collections.Generic.HashSet<string> Tags = new System.Collections.Generic.HashSet<string>();
        public bool IsTag(string tag) => Tags.Contains(tag);
        public long GetValue(System.Collections.Generic.List<object> party = null, object vendor = null, bool singleValue = false) => Price;
    }

    internal sealed class AppraisalEntry
    {
        internal GameItem Item;
        internal Verdict Verdict;
        internal string Issue;
        internal string MemePool;
        internal bool PartLevel;
        internal string Name => string.IsNullOrWhiteSpace(Item.name) ? Item.identifier : Item.name;
    }

    internal sealed class AppraisalSummary
    {
        internal System.Collections.Generic.List<AppraisalEntry> Entries = new System.Collections.Generic.List<AppraisalEntry>();
    }
}
