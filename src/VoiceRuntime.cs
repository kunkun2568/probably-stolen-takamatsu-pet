using System;
using System.Collections;
using UnityEngine;

namespace TakamatsuPet
{
    // One place for every audio route: the game's single dialogue channel, the pet's own 2D
    // source, and the independent adoption source. Stopping is always explicit, and long lines
    // wait for isPlaying instead of guessing a length.
    internal sealed class VoiceRuntime : MonoBehaviour
    {
        private static VoiceRuntime host;
        private static AudioSource petSource;
        private static VoiceLine line;
        private static int index;
        private static float gap;
        private static bool mixerTried;
        private AudioSource ambient;
        private Coroutine adoption;
        private Coroutine waiting;

        internal static float CurrentDuration => line != null ? line.Duration : 0f;

        internal static void BindPet(AudioSource source)
        {
            petSource = source;
            if (source != null)
            {
                ApplyMixer(source);
            }
        }

        internal static void PlayGame(string key)
        {
            bool requested = ModHelper.PlaySound2(ModEntry.ModId, key);
            ModEntry.LogInfo($"Sound key={key}, requested={requested}");
        }

        internal static void PlayPet(string key)
        {
            if (petSource == null)
            {
                return;
            }
            LoadedMod mod = ModLoader.Mods.Find(m => m.Manifest.ID == ModEntry.ModId);
            if (mod == null || !mod.Sounds.TryGetValue(key, out AudioClip clip) || clip == null)
            {
                ModEntry.LogInfo($"Sound clip missing: {key}");
                return;
            }
            Stop();
            petSource.Stop();
            petSource.clip = clip;
            petSource.Play();
            ApplyMixer(petSource);
            ModEntry.LogInfo($"Sound clip={key}, length={clip.length:0.00}s");
        }

        // The bubble text is looked up in the clip dictionary and played fragment by fragment.
        internal static void Speak(string message)
        {
            Stop();
            if (petSource == null)
            {
                return;
            }
            try
            {
                VoiceLine composed = VoiceLibrary.Compose(message);
                if (composed.Clips.Count == 0)
                {
                    return;
                }
                ApplyMixer(petSource);
                line = composed;
                index = 0;
                gap = composed.Gaps[0];
                ModEntry.LogInfo($"Voice: {composed.Clips.Count} clips, {composed.Duration:0.0}s");
            }
            catch (Exception ex)
            {
                line = null;
                ModEntry.LogError("Voice failed: " + ex);
            }
        }

        internal static void Stop()
        {
            if (petSource != null && petSource.isPlaying)
            {
                petSource.Stop();
            }
            line = null;
            index = 0;
            gap = 0f;
        }

        internal static void Update(float deltaTime, bool paused)
        {
            if (line == null || petSource == null || paused || petSource.isPlaying)
            {
                return;
            }
            if (gap > 0f)
            {
                gap -= deltaTime;
                if (gap > 0f)
                {
                    return;
                }
            }
            if (index >= line.Clips.Count)
            {
                line = null;
                return;
            }
            petSource.clip = line.Clips[index];
            petSource.Play();
            index++;
            gap = index < line.Gaps.Count ? line.Gaps[index] : 0f;
        }

        // The game's mod scanner only allows coroutines started on the calling component itself
        // (StartCoroutine with ldarg.0 as its receiver), so the static entry points delegate to
        // these instance methods instead of calling runtime.StartCoroutine from static code.
        internal static void RunAfterSound(Action action)
        {
            EnsureHost().RunAfterSoundOnHost(action);
        }

        private void RunAfterSoundOnHost(Action action)
        {
            if (waiting != null)
            {
                StopCoroutine(waiting);
            }
            waiting = StartCoroutine(WaitRoutine(action));
        }

        internal static void PlayAdoption(AudioClip clip)
        {
            if (clip == null)
            {
                return;
            }
            EnsureHost().PlayAdoptionOnHost(clip);
        }

        private void PlayAdoptionOnHost(AudioClip clip)
        {
            ApplyMixer(ambient);
            ambient.Stop();
            ambient.clip = clip;
            ambient.Play();
            if (adoption != null)
            {
                StopCoroutine(adoption);
            }
            adoption = StartCoroutine(AdoptionRoutine());
            ModEntry.LogInfo($"Adoption line played, length={clip.length:0.00}s");
        }

        internal static void DismissVisitorIn(float seconds, string expectedText)
        {
            EnsureHost().DismissVisitorInOnHost(seconds, expectedText);
        }

        private void DismissVisitorInOnHost(float seconds, string expectedText)
        {
            if (adoption != null)
            {
                StopCoroutine(adoption);
            }
            adoption = StartCoroutine(DismissRoutine(seconds, expectedText));
        }

        private static VoiceRuntime EnsureHost()
        {
            if (host != null)
            {
                return host;
            }
            GameObject root = new GameObject("TakamatsuVoiceRuntime");
            DontDestroyOnLoad(root);
            host = root.AddComponent<VoiceRuntime>();
            host.ambient = root.AddComponent<AudioSource>();
            host.ambient.playOnAwake = false;
            host.ambient.loop = false;
            host.ambient.spatialBlend = 0f;
            host.ambient.volume = 1f;
            return host;
        }

        private IEnumerator AdoptionRoutine()
        {
            yield return new WaitForSecondsRealtime(0.2f);
            while (ambient != null && ambient.isPlaying)
            {
                yield return null;
            }
            yield return new WaitForSecondsRealtime(0.2f);
            Finish(AdoptionService.AdoptedText);
        }

        private IEnumerator DismissRoutine(float seconds, string expectedText)
        {
            yield return new WaitForSecondsRealtime(seconds);
            Finish(expectedText);
        }

        private IEnumerator WaitRoutine(Action action)
        {
            yield return null;
            while (petSource != null && petSource.isPlaying)
            {
                yield return null;
            }
            yield return new WaitForSecondsRealtime(0.2f);
            action?.Invoke();
        }

        private void Finish(string expectedText)
        {
            Dialogue current = DialogUIManager.Instance != null ? DialogUIManager.Instance.GetCurrentDialog() : null;
            bool context = current == null || current.plainText == expectedText;
            if (current != null && current.plainText == expectedText)
            {
                DialogUIManager.Instance.ContinueConversation();
            }
            if (!context)
            {
                return;
            }
            DismissVisitor();
        }

        private static void DismissVisitor()
        {
            PlayerStore store = PlayerStore.Instance;
            if (store != null && store.currentClientInstance != null
                && store.currentClientInstance.GetClientBlueprint()?.identifier == AdoptionService.VisitorId
                && store.CanDismissCurrentClient())
            {
                store.TryPlayerDismissCurrentClient(true);
                ModEntry.LogInfo("Adoption visitor dismissed");
            }
        }

        private static void ApplyMixer(AudioSource source)
        {
            if (source == null || mixerTried)
            {
                return;
            }
            mixerTried = true;
            if (AudioManager.Exists && AudioManager.Instance != null && AudioManager.Instance.audioSource2 != null)
            {
                source.outputAudioMixerGroup = AudioManager.Instance.audioSource2.outputAudioMixerGroup;
            }
        }
    }
}