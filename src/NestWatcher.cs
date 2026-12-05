using UnityEngine;

namespace TakamatsuPet
{
    internal sealed class NestWatcher : MonoBehaviour
    {
        private float nextTick;
        private float nextSearch;

        internal static NestWatcher Create()
        {
            GameObject root = new GameObject("TakamatsuNestWatcher");
            DontDestroyOnLoad(root);
            return root.AddComponent<NestWatcher>();
        }

        private void Update()
        {
            float now = Time.unscaledTime;
            if (now < nextTick || PlayerStore.Instance == null || EmporiumEntry.Instance == null)
            {
                return;
            }
            nextTick = now + 1f;
            bool allowSearch = now >= nextSearch;
            if (allowSearch)
            {
                nextSearch = now + 10f;
            }
            NestService.Tick(allowSearch);
            if (NestService.HasTrackedNest || allowSearch)
            {
                ModEntry.RefreshPet();
            }
        }
    }
}
