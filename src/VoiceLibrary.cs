using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using Newtonsoft.Json;

namespace TakamatsuPet
{
    internal sealed class VoiceLine
    {
        internal readonly List<AudioClip> Clips = new List<AudioClip>();
        internal readonly List<float> Gaps = new List<float>();     // silence before each clip, seconds
        internal float Duration
        {
            get
            {
                float total = 0f;
                for (int i = 0; i < Clips.Count; i++)
                {
                    total += Clips[i].length + Gaps[i];
                }
                return total;
            }
        }
    }

    // One clip per text fragment (a pool entry, an issue label, "3件"). A bubble is voiced by matching
    // its text against a dictionary of fragments (VoiceScript decides the matching) and playing the
    // clips in order, so the voice is assembled from the same pieces the text was. Clips live in
    // Sounds\voice, a subfolder the game's loader does not scan, and are decoded on first use.
    // With no dictionary installed nothing is ever spoken.
    internal static class VoiceLibrary
    {
        private sealed class VoiceFile
        {
            public Dictionary<string, string> Clips = new Dictionary<string, string>();
        }

        private const string FolderName = "voice";
        private const string DictionaryName = "voice.json";
        private const int CacheLimit = 96;             // about 17 MB of decoded speech
        private const int MissingLogLimit = 30;
        private static Dictionary<string, string> dictionary;
        private static string folder;
        private static readonly Dictionary<string, AudioClip> cache = new Dictionary<string, AudioClip>();
        private static readonly Queue<string> loadedOrder = new Queue<string>();
        private static readonly HashSet<string> pinned = new HashSet<string>();   // clips of the line being composed
        private static readonly HashSet<string> missingLogged = new HashSet<string>();

        internal static int FragmentCount => dictionary?.Count ?? 0;

        internal static bool Reload(string modFolder)
        {
            try
            {
                folder = Path.Combine(modFolder, "Sounds", FolderName);
                string path = Path.Combine(folder, DictionaryName);
                if (!File.Exists(path))
                {
                    dictionary = null;
                    ModEntry.LogInfo("Voice library: no clips installed; bubbles stay silent");
                    return false;
                }
                var loaded = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (KeyValuePair<string, string> pair in JsonConvert.DeserializeObject<VoiceFile>(File.ReadAllText(path)).Clips)
                {
                    if (!string.IsNullOrWhiteSpace(pair.Key) && !string.IsNullOrWhiteSpace(pair.Value))
                    {
                        loaded[pair.Key] = pair.Value;
                    }
                }
                dictionary = loaded;
                ModEntry.LogInfo($"Voice library loaded: {dictionary.Count} fragments");
                return dictionary.Count > 0;
            }
            catch (Exception ex)
            {
                dictionary = null;
                ModEntry.LogError("Voice library reload failed: " + ex.Message);
                return false;
            }
        }

        internal static VoiceLine Compose(string text)
        {
            VoiceLine line = new VoiceLine();
            pinned.Clear();
            if (dictionary == null)
            {
                return line;
            }
            try
            {
                foreach (VoiceScript.Cue cue in VoiceScript.Plan(text, dictionary, LogMissing))
                {
                    AudioClip clip = Load(dictionary[cue.Key]);
                    if (clip != null)
                    {
                        line.Clips.Add(clip);
                        line.Gaps.Add(cue.Gap);
                    }
                }
            }
            finally
            {
                // A clip the line uses must survive until it has been played; the next Compose may
                // evict it again.
                pinned.Clear();
            }
            return line;
        }

        private static void LogMissing(string token)
        {
            if (missingLogged.Count < MissingLogLimit && missingLogged.Add(token))
            {
                ModEntry.LogInfo("Voice library has no clip for '" + token + "'");
            }
        }

        private static AudioClip Load(string relativePath)
        {
            AudioClip clip;
            if (cache.TryGetValue(relativePath, out clip))
            {
                return clip;
            }
            try
            {
                clip = Decode(Path.Combine(folder, relativePath.Replace('/', Path.DirectorySeparatorChar)));
            }
            catch (Exception ex)
            {
                ModEntry.LogError("Voice clip failed: " + relativePath + " (" + ex.Message + ")");
                clip = null;
            }
            if (clip == null)
            {
                return null;
            }
            cache[relativePath] = clip;
            loadedOrder.Enqueue(relativePath);
            pinned.Add(relativePath);
            Trim();
            return clip;
        }

        // Evict the oldest clips down to the cap. Pinned clips (the ones the line being composed
        // already uses) are rotated to the back instead of being destroyed, and an entry is always
        // removed from the cache as well as the queue, or the loop would drain the queue.
        private static void Trim()
        {
            int guard = loadedOrder.Count;
            while (cache.Count > CacheLimit && loadedOrder.Count > 0 && guard-- > 0)
            {
                string oldest = loadedOrder.Dequeue();
                if (pinned.Contains(oldest))
                {
                    loadedOrder.Enqueue(oldest);
                    continue;
                }
                AudioClip evicted;
                if (cache.TryGetValue(oldest, out evicted))
                {
                    cache.Remove(oldest);
                    if (evicted != null)
                    {
                        UnityEngine.Object.Destroy(evicted);
                    }
                }
            }
        }

        // 16-bit PCM WAV, the format tools/voice_tts.py writes.
        private static AudioClip Decode(string path)
        {
            if (!File.Exists(path))
            {
                return null;
            }
            byte[] bytes = File.ReadAllBytes(path);
            if (bytes.Length < 44 || Encoding.ASCII.GetString(bytes, 0, 4) != "RIFF" || Encoding.ASCII.GetString(bytes, 8, 4) != "WAVE")
            {
                return null;
            }
            int channels = 0, frequency = 0, bits = 0;
            byte[] data = null;
            int position = 12;
            while (position + 8 <= bytes.Length)
            {
                string identifier = Encoding.ASCII.GetString(bytes, position, 4);
                int size = BitConverter.ToInt32(bytes, position + 4);
                if (identifier == "fmt ")
                {
                    channels = BitConverter.ToUInt16(bytes, position + 10);
                    frequency = BitConverter.ToInt32(bytes, position + 12);
                    bits = BitConverter.ToUInt16(bytes, position + 22);
                }
                else if (identifier == "data")
                {
                    data = new byte[Math.Min(size, bytes.Length - position - 8)];
                    Array.Copy(bytes, position + 8, data, 0, data.Length);
                }
                position += 8 + size + (size & 1);
            }
            if (data == null || channels < 1 || channels > 2 || bits != 16)
            {
                return null;
            }
            int frames = data.Length / (2 * channels);
            if (frames <= 0)
            {
                return null;
            }
            var samples = new float[frames * channels];
            for (int i = 0; i < samples.Length; i++)
            {
                samples[i] = BitConverter.ToInt16(data, i * 2) / 32768f;
            }
            AudioClip clip = AudioClip.Create(Path.GetFileNameWithoutExtension(path), frames, channels, frequency, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
