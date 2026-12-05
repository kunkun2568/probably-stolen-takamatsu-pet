using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace TakamatsuPet
{
    internal static class TextLibrary
    {
        private static readonly string[] FileNames = { "common.json", "memes.json", "scenes.json" };
        private const string CharacterFolderName = "characters";
        private static volatile Snapshot cache;

        internal static int PoolCount => cache?.Pools.Count ?? 0;
        internal static int TextCount => cache?.TextCount ?? 0;
        internal static string CharacterId => cache?.Character?.Id;
        internal static string CharacterDisplayName => cache?.Character?.DisplayName;
        internal static string CharacterVoiceKey => cache?.Character?.VoiceKey;
        internal static int CharacterPoolCount => cache?.CharacterPoolCount ?? 0;

        internal static bool Reload()
        {
            LoadedMod mod = ModLoader.Mods.Find(m => m.Manifest.ID == ModEntry.ModId);
            if (mod == null)
            {
                ModEntry.LogError($"Text library reload failed: mod not loaded ({ModEntry.ModId})");
                return false;
            }
            return ReloadFrom(Path.Combine(mod.FolderPath, "Text"));
        }

        internal static bool ReloadFrom(string textFolder)
        {
            if (string.IsNullOrWhiteSpace(textFolder))
            {
                ModEntry.LogError("Text library reload failed: Text folder path is empty");
                return false;
            }

            var merged = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
            var owners = new Dictionary<string, string>(StringComparer.Ordinal);
            var errors = new List<string>();
            var stats = new List<string>();
            foreach (string fileName in FileNames)
            {
                string json;
                try
                {
                    json = File.ReadAllText(Path.Combine(textFolder, fileName));
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    errors.Add($"{fileName}: cannot read file ({ex.Message})");
                    continue;
                }

                var filePools = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
                TryParse(fileName, json, filePools, errors);
                int fileTexts = 0;
                foreach (KeyValuePair<string, IReadOnlyList<string>> pair in filePools)
                {
                    fileTexts += pair.Value.Count;
                    if (owners.TryGetValue(pair.Key, out string owner))
                    {
                        errors.Add($"{fileName}: duplicate pool '{pair.Key}' (already defined in {owner})");
                    }
                    else
                    {
                        merged[pair.Key] = pair.Value;
                        owners[pair.Key] = fileName;
                    }
                }
                stats.Add($"{fileName}: {filePools.Count} pools, {fileTexts} texts");
            }

            CharacterLayer layer = LoadCharacterLayer(Path.Combine(textFolder, CharacterFolderName), merged, errors);

            if (errors.Count > 0)
            {
                foreach (string error in errors)
                {
                    ModEntry.LogError("Text library " + error);
                }
                ModEntry.LogError($"Text library reload failed with {errors.Count} error(s); keeping previous cache ({PoolCount} pools, {TextCount} texts)");
                return false;
            }

            int textCount = 0;
            if (layer != null)
            {
                foreach (KeyValuePair<string, IReadOnlyList<string>> pair in layer.Pools)
                {
                    merged[pair.Key] = pair.Value;
                }
            }
            foreach (KeyValuePair<string, IReadOnlyList<string>> pair in merged)
            {
                textCount += pair.Value.Count;
            }
            cache = new Snapshot(merged, textCount, layer?.Info, layer?.Pools.Count ?? 0);
            foreach (string line in stats)
            {
                ModEntry.LogInfo("Text library " + line);
            }
            if (layer != null)
            {
                ModEntry.LogInfo($"Text library character '{layer.Info.Id}': {layer.Pools.Count} pools ({layer.OverrideCount} override shared, {layer.NewCount} character-only)");
            }
            ModEntry.LogInfo($"Text library loaded: {merged.Count} pools, {textCount} texts");
            return true;
        }

        // Character layer: whole-pool overrides under Text\characters\<id>\, shared pools stay the fallback.
        private static CharacterLayer LoadCharacterLayer(string charactersRoot, Dictionary<string, IReadOnlyList<string>> shared, List<string> errors)
        {
            string[] dirs;
            try
            {
                if (!System.IO.Directory.Exists(charactersRoot))
                {
                    return null;
                }
                dirs = System.IO.Directory.GetDirectories(charactersRoot);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                errors.Add("characters: cannot read directory (" + ex.Message + ")");
                return null;
            }
            Array.Sort(dirs, StringComparer.Ordinal);
            if (dirs.Length == 0)
            {
                return null;
            }
            if (dirs.Length > 1)
            {
                errors.Add($"characters: found {dirs.Length} character directories; only one is supported");
                return null;
            }
            string folder = dirs[0];
            string folderName = Path.GetFileName(folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (string.IsNullOrWhiteSpace(folderName))
            {
                errors.Add("characters: empty character folder name");
                return null;
            }

            string json;
            try
            {
                json = File.ReadAllText(Path.Combine(folder, "character.json"));
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                errors.Add($"character.json: cannot read file ({ex.Message})");
                return null;
            }
            var info = new CharacterInfo();
            if (!TryParseCharacter("character.json", json, info, errors))
            {
                return null;
            }
            if (info.Id != folderName)
            {
                errors.Add($"character.json: id '{info.Id}' does not match folder name '{folderName}'");
                return null;
            }

            var pools = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
            var owners = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string fileName in FileNames)
            {
                string path = Path.Combine(folder, fileName);
                if (!File.Exists(path))
                {
                    continue;
                }
                string fileJson;
                try
                {
                    fileJson = File.ReadAllText(path);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    errors.Add($"character {fileName}: cannot read file ({ex.Message})");
                    return null;
                }
                var filePools = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
                TryParse("character " + fileName, fileJson, filePools, errors);
                foreach (KeyValuePair<string, IReadOnlyList<string>> pair in filePools)
                {
                    if (owners.TryGetValue(pair.Key, out string owner))
                    {
                        errors.Add($"character {fileName}: duplicate pool '{pair.Key}' (already defined in {owner})");
                    }
                    else
                    {
                        pools[pair.Key] = pair.Value;
                        owners[pair.Key] = fileName;
                    }
                }
            }
            if (errors.Count > 0)
            {
                return null;
            }

            int overrideCount = 0;
            int newCount = 0;
            foreach (string key in pools.Keys)
            {
                if (shared.ContainsKey(key))
                {
                    overrideCount++;
                }
                else
                {
                    newCount++;
                }
            }
            return new CharacterLayer(info, pools, overrideCount, newCount);
        }

        internal static bool TryParseCharacter(string fileName, string json, CharacterInfo target, List<string> errors)
        {
            int errorsBefore = errors.Count;
            try
            {
                using (var reader = new JsonTextReader(new StringReader(json)) { DateParseHandling = DateParseHandling.None })
                {
                    if (!reader.Read() || reader.TokenType != JsonToken.StartObject)
                    {
                        errors.Add($"{fileName}: root must be an object");
                        return false;
                    }
                    bool sawVersion = false;
                    bool sawId = false;
                    while (reader.Read() && reader.TokenType == JsonToken.PropertyName)
                    {
                        string property = (string)reader.Value;
                        if (property == "version")
                        {
                            sawVersion = true;
                            if (!reader.Read() || reader.TokenType != JsonToken.Integer || !(reader.Value is long version) || version != 1L)
                            {
                                errors.Add($"{fileName}: version must be integer 1");
                            }
                            reader.Skip();
                        }
                        else if (property == "id" || property == "displayName" || property == "voiceKey")
                        {
                            if (!reader.Read() || reader.TokenType != JsonToken.String || string.IsNullOrWhiteSpace(reader.Value as string))
                            {
                                errors.Add($"{fileName}: {property} must be a non-empty string");
                                reader.Skip();
                                continue;
                            }
                            string value = (string)reader.Value;
                            if (property == "id")
                            {
                                target.Id = value;
                                sawId = true;
                            }
                            else if (property == "displayName")
                            {
                                target.DisplayName = value;
                            }
                            else
                            {
                                target.VoiceKey = value;
                            }
                        }
                        else
                        {
                            errors.Add($"{fileName}: unknown property '{property}'");
                            reader.Skip();
                        }
                    }
                    if (!sawVersion)
                    {
                        errors.Add($"{fileName}: missing version");
                    }
                    if (!sawId)
                    {
                        errors.Add($"{fileName}: missing id");
                    }
                    if (reader.Depth != 0)
                    {
                        errors.Add($"{fileName}: invalid JSON (unexpected end of input)");
                    }
                }
            }
            catch (JsonException ex)
            {
                errors.Add($"{fileName}: invalid JSON ({ex.Message})");
            }
            return errors.Count == errorsBefore;
        }

        internal static bool TryGet(string poolName, out IReadOnlyList<string> texts)
        {
            Snapshot snapshot = cache;
            if (snapshot != null && !string.IsNullOrWhiteSpace(poolName))
            {
                return snapshot.Pools.TryGetValue(poolName, out texts);
            }
            texts = null;
            return false;
        }

        internal static bool TryParse(string fileName, string json, Dictionary<string, IReadOnlyList<string>> target, List<string> errors)
        {
            int errorsBefore = errors.Count;
            try
            {
                using (var reader = new JsonTextReader(new StringReader(json)) { DateParseHandling = DateParseHandling.None })
                {
                    if (!reader.Read() || reader.TokenType != JsonToken.StartObject)
                    {
                        errors.Add($"{fileName}: root must be an object");
                        return false;
                    }
                    bool sawVersion = false;
                    bool sawPools = false;
                    while (reader.Read() && reader.TokenType == JsonToken.PropertyName)
                    {
                        string property = (string)reader.Value;
                        if (property == "version")
                        {
                            sawVersion = true;
                            if (!reader.Read() || reader.TokenType != JsonToken.Integer || !(reader.Value is long version) || version != 1L)
                            {
                                errors.Add($"{fileName}: version must be integer 1");
                            }
                            reader.Skip();
                        }
                        else if (property == "pools")
                        {
                            sawPools = true;
                            ParsePools(fileName, reader, target, errors);
                        }
                        else
                        {
                            errors.Add($"{fileName}: unknown property '{property}'");
                            reader.Skip();
                        }
                    }
                    if (!sawVersion)
                    {
                        errors.Add($"{fileName}: missing version");
                    }
                    if (!sawPools)
                    {
                        errors.Add($"{fileName}: missing pools");
                    }
                    if (reader.Depth != 0)
                    {
                        errors.Add($"{fileName}: invalid JSON (unexpected end of input)");
                    }
                }
            }
            catch (JsonException ex)
            {
                errors.Add($"{fileName}: invalid JSON ({ex.Message})");
            }
            return errors.Count == errorsBefore;
        }

        private static void ParsePools(string fileName, JsonTextReader reader, Dictionary<string, IReadOnlyList<string>> target, List<string> errors)
        {
            if (!reader.Read() || reader.TokenType != JsonToken.StartObject)
            {
                errors.Add($"{fileName}: pools must be an object");
                reader.Skip();
                return;
            }
            while (reader.Read() && reader.TokenType == JsonToken.PropertyName)
            {
                string name = (string)reader.Value;
                if (string.IsNullOrWhiteSpace(name))
                {
                    errors.Add($"{fileName}: empty pool name");
                    reader.Skip();
                    continue;
                }
                if (target.ContainsKey(name))
                {
                    errors.Add($"{fileName}: duplicate pool '{name}'");
                    reader.Skip();
                    continue;
                }
                List<string> texts = ParsePool(fileName, name, reader, errors);
                if (texts != null)
                {
                    target[name] = texts.AsReadOnly();
                }
            }
        }

        private static List<string> ParsePool(string fileName, string name, JsonTextReader reader, List<string> errors)
        {
            if (!reader.Read() || reader.TokenType != JsonToken.StartArray)
            {
                errors.Add($"{fileName}: pool '{name}' must be an array of strings");
                reader.Skip();
                return null;
            }
            var texts = new List<string>();
            bool valid = true;
            int index = 0;
            while (reader.Read() && reader.TokenType != JsonToken.EndArray)
            {
                index++;
                if (reader.TokenType != JsonToken.String)
                {
                    errors.Add($"{fileName}: pool '{name}' entry {index} must be a string");
                    reader.Skip();
                    valid = false;
                    continue;
                }
                string text = (string)reader.Value;
                if (string.IsNullOrWhiteSpace(text))
                {
                    errors.Add($"{fileName}: pool '{name}' entry {index} is empty");
                    valid = false;
                    continue;
                }
                texts.Add(text);
            }
            if (!valid)
            {
                return null;
            }
            if (texts.Count == 0)
            {
                errors.Add($"{fileName}: pool '{name}' is empty");
                return null;
            }
            return texts;
        }

        internal sealed class CharacterInfo
        {
            internal string Id;
            internal string DisplayName;
            internal string VoiceKey;
        }

        private sealed class CharacterLayer
        {
            internal readonly CharacterInfo Info;
            internal readonly Dictionary<string, IReadOnlyList<string>> Pools;
            internal readonly int OverrideCount;
            internal readonly int NewCount;

            internal CharacterLayer(CharacterInfo info, Dictionary<string, IReadOnlyList<string>> pools, int overrideCount, int newCount)
            {
                Info = info;
                Pools = pools;
                OverrideCount = overrideCount;
                NewCount = newCount;
            }
        }

        private sealed class Snapshot
        {
            internal readonly Dictionary<string, IReadOnlyList<string>> Pools;
            internal readonly int TextCount;
            internal readonly CharacterInfo Character;
            internal readonly int CharacterPoolCount;

            internal Snapshot(Dictionary<string, IReadOnlyList<string>> pools, int textCount, CharacterInfo character, int characterPoolCount)
            {
                Pools = pools;
                TextCount = textCount;
                Character = character;
                CharacterPoolCount = characterPoolCount;
            }
        }
    }
}
