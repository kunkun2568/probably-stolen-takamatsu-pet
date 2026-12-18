using UnityEngine;

namespace TakamatsuPet
{
    // 2.5D drop-and-return: the desk is the only walkable shelf. A pet dropped into the air
    // falls under gravity, lands on the desk (if its x is over the desk) or the floor line at
    // the bottom of the screen, then walks to the nearest desk edge, climbs it, and steps in.
    // Sprites: falling reuses the flailing drag pose; climbing uses the up-facing walk cycle.
    public sealed partial class PetController
    {
        private enum TravelMode { None, Falling, ToEdge, Climbing, ToDeskInterior }

        private const float FloorY = 80f;            // same as the bottom screen clamp
        private const float FallGravity = 1800f;
        private const float ClimbSpeed = 80f;
        private const float FloorSpeed = 100f;

        private TravelMode travel;
        private float fallSpeed;
        private float travelEdgeX;
        private float travelTopY;
        private float travelInteriorX;

        private float landSquashUntil;

        private bool Traveling => travel != TravelMode.None;
        private bool IsFalling => travel == TravelMode.Falling;

        private void CancelTravel()
        {
            travel = TravelMode.None;
            fallSpeed = 0f;
        }

        private void BeginDropFall()
        {
            CancelTravel();
            travel = TravelMode.Falling;
            wandering = false;
            returningToDesk = false;
            currentWaypoint = -1;
            target = null;
            groupEnd = -1;
            highlight.Hide();
            ModEntry.LogInfo("Pet dropped: falling from " + rect.anchoredPosition);
            PlaySpaceLine("space.fall");
        }

        private void PlaySpaceLine(string poolName)
        {
            string line = DialogueComposer.PickLine(poolName);
            if (!string.IsNullOrWhiteSpace(line))
            {
                Say(line);
            }
        }

        private void UpdateTravel(float deltaTime)
        {
            Vector2 p = rect.anchoredPosition;
            switch (travel)
            {
                case TravelMode.Falling:
                    fallSpeed += FallGravity * deltaTime;
                    float nextY = p.y - fallSpeed * deltaTime;
                    // Land on the desk top when still horizontally over it.
                    if (TryFindLandingY(p.x, p.y, nextY, out float landingY))
                    {
                        rect.anchoredPosition = new Vector2(p.x, landingY);
                        FinishTravel("landed on the desk");
                        PlaySpaceLine("space.landDesk");
                        return;
                    }
                    if (nextY <= FloorY)
                    {
                        rect.anchoredPosition = new Vector2(p.x, FloorY);
                        fallSpeed = 0f;
                        PlaySpaceLine("space.landFloor");
                        if (!StartFloorReturn())
                        {
                            FinishTravel("landed on the floor");
                        }
                        return;
                    }
                    rect.anchoredPosition = new Vector2(p.x, nextY);
                    break;
                case TravelMode.ToEdge:
                    rect.anchoredPosition = new Vector2(Mathf.MoveTowards(p.x, travelEdgeX, FloorSpeed * deltaTime), FloorY);
                    if (Mathf.Abs(rect.anchoredPosition.x - travelEdgeX) < 0.01f)
                    {
                        travel = TravelMode.Climbing;
                        PlaySpaceLine("space.climb");
                    }
                    break;
                case TravelMode.Climbing:
                    rect.anchoredPosition = new Vector2(p.x, Mathf.MoveTowards(p.y, travelTopY, ClimbSpeed * deltaTime));
                    if (Mathf.Abs(rect.anchoredPosition.y - travelTopY) < 0.01f)
                    {
                        travel = TravelMode.ToDeskInterior;
                    }
                    break;
                case TravelMode.ToDeskInterior:
                    rect.anchoredPosition = new Vector2(Mathf.MoveTowards(p.x, travelInteriorX, FloorSpeed * deltaTime), travelTopY);
                    if (Mathf.Abs(rect.anchoredPosition.x - travelInteriorX) < 0.01f)
                    {
                        FinishTravel("climbed onto the desk");
                        PlaySpaceLine("space.climbed");
                    }
                    break;
            }
        }

        private bool StartFloorReturn()
        {
            if (!TryGetDesktopBounds(out Vector2 min, out Vector2 max))
            {
                return false;
            }
            bool left = rect.anchoredPosition.x < (min.x + max.x) * 0.5f;
            travelEdgeX = left ? min.x : max.x;
            travelTopY = max.y;
            travelInteriorX = left ? min.x + 30f : max.x - 30f;
            travel = TravelMode.ToEdge;
            ModEntry.LogInfo("Pet on floor; walking to " + (left ? "left" : "right") + " desk edge " + travelEdgeX);
            return true;
        }

        private void FinishTravel(string note)
        {
            travel = TravelMode.None;
            fallSpeed = 0f;
            desktopPosition = rect.anchoredPosition;
            currentWaypoint = -1;
            nextWanderTime = Time.unscaledTime + 1.5f;
            landSquashUntil = Time.unscaledTime + 0.16f;
            SaveDesktopPosition();
            ModEntry.LogInfo("Pet " + note + ": " + desktopPosition);
        }
    }
}
