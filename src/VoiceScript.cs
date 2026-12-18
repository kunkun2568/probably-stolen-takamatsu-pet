using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace TakamatsuPet
{
    // Which dictionary entries a piece of text is made of, and the silence before each.
    // Pure text work with no Unity types, so a check outside the game can run it against the very
    // dictionary tools/voice_tts.py writes; that tool's speak() mirrors this step for step.
    internal static class VoiceScript
    {
        internal readonly struct Cue
        {
            internal readonly string Key;
            internal readonly float Gap;

            internal Cue(string key, float gap)
            {
                Key = key;
                Gap = gap;
            }
        }

        private static readonly Regex Count = new Regex(@"\d+\s*件?", RegexOptions.Compiled);
        private static readonly Regex Token = new Regex(@"\d+\s*件?|[^，。、：；！？…\s]+", RegexOptions.Compiled);
        private static readonly Regex Space = new Regex(@"\s+", RegexOptions.Compiled);
        private static readonly char[] Stops = { '。', '！', '？', '，', '：', '；', '、', '…' };

        private static IDictionary<string, string> indexedDictionary;
        private static Dictionary<string, string> indexedKeys;
        private static List<KeyValuePair<string, string>> indexedFallback;
        private static int indexedLongest;

        // The only dictionary is the mod's own voice.json; indexing its 800+ keys (compacting them,
        // trimming punctuation, sorting fallbacks) used to happen for every single bubble. Keep the
        // last index while the dictionary instance is unchanged.
        private static void EnsureIndex(IDictionary<string, string> dictionary)
        {
            if (ReferenceEquals(indexedDictionary, dictionary))
            {
                return;
            }
            var keys = new Dictionary<string, string>(StringComparer.Ordinal);
            var fallback = new List<KeyValuePair<string, string>>();
            int longest = 0;
            foreach (string key in dictionary.Keys)
            {
                string compact = Compact(key);
                if (compact.Length == 0)
                {
                    continue;
                }
                keys[compact] = key;
                longest = Math.Max(longest, compact.Length);
                string trimmed = compact.Trim(Stops);
                if (trimmed.Length >= 2 && trimmed != compact)
                {
                    fallback.Add(new KeyValuePair<string, string>(trimmed, key));
                }
            }
            fallback.Sort((x, y) =>
            {
                int length = y.Key.Length.CompareTo(x.Key.Length);
                return length != 0 ? length : string.CompareOrdinal(x.Key, y.Key);
            });
            indexedKeys = keys;
            indexedFallback = fallback;
            indexedLongest = longest;
            indexedDictionary = dictionary;
        }

        internal static List<Cue> Plan(string text, IDictionary<string, string> dictionary, Action<string> onMissing = null)
        {
            var cues = new List<Cue>();
            if (string.IsNullOrEmpty(text) || dictionary == null || dictionary.Count == 0)
            {
                return cues;
            }

            EnsureIndex(dictionary);

            var keys = indexedKeys;
            var fallback = indexedFallback;
            int longest = indexedLongest;
            string source = Compact(text);
            float pending = 0f;
            int index = 0;
            while (index < source.Length)
            {
                char current = source[index];

                if (current == '-' && index + 1 < source.Length && char.IsDigit(source[index + 1]) && keys.ContainsKey("负"))
                {
                    cues.Add(new Cue(keys["负"], pending));
                    pending = 0.05f;
                    index++;
                    continue;
                }
                if (char.IsDigit(current))
                {
                    // A number is matched whole first ("12" is one clip); an unmatched number is
                    // read digit by digit so prices of any size still have a voice. This runs before
                    // the longest-entry search, or "150" would match the "15" clip and then "0".
                    Match count = Count.Match(source, index);
                    string token = count.Value;
                    index = count.Index + count.Length;
                    string original;
                    if (keys.TryGetValue(token, out original))
                    {
                        cues.Add(new Cue(original, pending));
                        pending = GapAfter(original);
                        continue;
                    }
                    if (TryPlanNumber(token, pending, cues, keys, out float next))
                    {
                        pending = next;
                        continue;
                    }
                    onMissing?.Invoke(token);
                    continue;
                }

                // A whole dictionary entry wins, including entries that begin with punctuation
                // ("……放下吧，这个不对。").
                string found = null;
                int foundLength = 0;
                for (int length = Math.Min(longest, source.Length - index); length > 0; length--)
                {
                    string candidate = source.Substring(index, length);
                    string original;
                    if (keys.TryGetValue(candidate, out original))
                    {
                        found = original;
                        foundLength = length;
                        break;
                    }
                }
                if (found != null)
                {
                    cues.Add(new Cue(found, pending));
                    pending = GapAfter(found);
                    index += foundLength;
                    continue;
                }

                int stop = Array.IndexOf(Stops, current);
                if (stop >= 0)
                {
                    pending = Math.Max(pending, PauseAfter(stop));
                    index++;
                    continue;
                }

                Match word = Token.Match(source, index);
                if (!word.Success)
                {
                    break;
                }
                index = word.Index + word.Length;
                string name = GenericName(word.Value, fallback);
                if (name != null)
                {
                    // Dynamic item names ("食品券（200信用点）", "袋装肋排三明治") have no clip of their
                    // own; a generic word inside them is spoken instead, so the line is not silent.
                    cues.Add(new Cue(name, pending));
                    pending = GapAfter(name);
                }
                else if (!(word.Value.StartsWith("（", StringComparison.Ordinal) && word.Value.EndsWith("）", StringComparison.Ordinal)))
                {
                    // A leftover "（200信用点）" is metadata, not speech; do not log it as missing.
                    onMissing?.Invoke(word.Value);
                }
            }
            return cues;
        }

        private static string GenericName(string token, List<KeyValuePair<string, string>> fallback)
        {
            foreach (KeyValuePair<string, string> pair in fallback)
            {
                if (pair.Key.Length <= token.Length && token.IndexOf(pair.Key, StringComparison.Ordinal) >= 0)
                {
                    return pair.Value;
                }
            }
            return null;
        }

        private static string Compact(string text)
        {
            return Space.Replace(text, "");
        }

        // Price numbers are unbounded; compose natural Chinese number words instead of one clip each.
        private static bool TryPlanNumber(string token, float pending, List<Cue> cues, IDictionary<string, string> keys, out float next)
        {
            next = pending;
            bool measure = token.EndsWith("件", StringComparison.Ordinal);
            string digits = measure ? token.Substring(0, token.Length - 1) : token;
            if (digits.Length == 0 || !int.TryParse(digits, out int value) || value < 0)
            {
                return false;
            }
            List<string> parts = NumberWords(value);
            if (measure)
            {
                parts.Add("件");
            }
            var originals = new List<string>();
            foreach (string part in parts)
            {
                string original;
                if (!keys.TryGetValue(part, out original))
                {
                    return false;
                }
                originals.Add(original);
            }
            for (int i = 0; i < originals.Count; i++)
            {
                cues.Add(new Cue(originals[i], i == 0 ? pending : 0.05f));
            }
            next = measure ? 0.1f : 0.05f;
            return true;
        }

        // 0-30 are whole clips; above that these words are spliced (e.g. 100 -> 1 + 百,
        // 50 -> 五十, 105 -> 1 + 百 + 零 + 5).
        private static List<string> NumberWords(int value)
        {
            var parts = new List<string>();
            if (value == 0)
            {
                parts.Add("0");
                return parts;
            }
            if (value >= 10000)
            {
                parts.AddRange(NumberWords(value / 10000));
                parts.Add("万");
                value %= 10000;
                if (value == 0) return parts;
                if (value < 1000) parts.Add("零");
            }
            if (value >= 1000)
            {
                parts.Add((value / 1000).ToString());
                parts.Add("千");
                value %= 1000;
                if (value == 0) return parts;
                if (value < 100) parts.Add("零");
            }
            if (value >= 100)
            {
                parts.Add((value / 100).ToString());
                parts.Add("百");
                value %= 100;
                if (value == 0) return parts;
                if (value < 10) parts.Add("零");
            }
            if (value >= 10)
            {
                if (value < 20)
                {
                    parts.Add("十");
                }
                else
                {
                    parts.Add(ChineseDigit(value / 10) + "十");
                }
                value %= 10;
                if (value == 0) return parts;
            }
            if (value > 0)
            {
                parts.Add(value.ToString());
            }
            return parts;
        }

        private static string ChineseDigit(int digit)
        {
            const string digits = "零一二三四五六七八九";
            return digit >= 0 && digit < digits.Length ? digits[digit].ToString() : digit.ToString();
        }

        // A full stop ends the sentence, a comma is a breath, an enumeration mark barely a pause.
        private static float PauseAfter(int stop)
        {
            return stop <= 2 ? 0.3f : stop <= 5 ? 0.18f : 0.1f;
        }

        private static float GapAfter(string text)
        {
            int stop = text.Length > 0 ? Array.IndexOf(Stops, text[text.Length - 1]) : -1;
            return stop >= 0 ? PauseAfter(stop) : 0.05f;
        }
    }
}