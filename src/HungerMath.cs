namespace TakamatsuPet
{
    internal enum PetMood
    {
        Fed,
        Hungry,
        Furious,
        Starving,
        ForcedAwake
    }

    internal struct DailyTick
    {
        internal float Calories;
        internal int LastFedDay;
        internal bool Ate;
        internal bool Sleeping;
    }

    internal static class HungerMath
    {
        internal const float MaxCalories = 1000f;
        internal const float DailyCost = 350f;
        internal const float FeedThreshold = MaxCalories * 0.75f;

        internal static DailyTick Advance(float calories, int lastFedDay, int day, int foodCalories)
        {
            float next = UnityEngine.Mathf.Max(0f, calories - DailyCost);
            bool ate = false;
            if (next < FeedThreshold && foodCalories > 0)
            {
                next = UnityEngine.Mathf.Min(MaxCalories, next + foodCalories);
                ate = true;
            }
            return new DailyTick
            {
                Calories = next,
                LastFedDay = ate ? day : lastFedDay,
                Ate = ate,
                Sleeping = next <= 0f && !ate
            };
        }

        internal const float MoodFedAbove = 750f;
        internal const float MoodHungryAbove = 200f;

        internal static PetMood GetMood(float calories, int forcedAwakeDay, int day, bool enabled)
        {
            if (calories > MoodFedAbove)
            {
                return PetMood.Fed;
            }
            if (calories > MoodHungryAbove)
            {
                return PetMood.Hungry;
            }
            if (calories > 0f)
            {
                return PetMood.Furious;
            }
            return enabled && forcedAwakeDay == day ? PetMood.ForcedAwake : PetMood.Starving;
        }

        internal static int ProfanityWeight(PetMood mood)
        {
            switch (mood)
            {
                case PetMood.Hungry:
                    return 1;
                case PetMood.Starving:
                    return 2;
                case PetMood.Furious:
                case PetMood.ForcedAwake:
                    return 3;
                default:
                    return 0;
            }
        }
    }
}
