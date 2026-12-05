using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TakamatsuPet
{
    public sealed partial class PetController
    {
        private Vector2 ClampDesktopPosition(Vector2 position)
        {
            if (TryGetDesktopBounds(out Vector2 min, out Vector2 max))
            {
                position.x = Mathf.Clamp(position.x, min.x, max.x);
                position.y = Mathf.Clamp(position.y, min.y, max.y);
                return position;
            }
            position.x = Mathf.Clamp(position.x, -CanvasWidth + 100f, -100f);
            position.y = Mathf.Clamp(position.y, 100f, CanvasHeight - 100f);
            return position;
        }

        private Vector2 ClampScreenPosition(Vector2 position)
        {
            position.x = Mathf.Clamp(position.x, -CanvasWidth + 80f, -80f);
            position.y = Mathf.Clamp(position.y, 80f, CanvasHeight - 80f);
            return position;
        }

        private float CoveredArea(Vector2 candidate)
        {
            if (neighbours == null)
            {
                return 0f;
            }
            float x = candidate.x - BodyHalfWidth;
            float y = candidate.y - PetHalf;
            float area = 0f;
            for (int i = 0; i < neighbours.Count; i++)
            {
                Rect other = neighbours[i];
                float width = Mathf.Min(x + BodyHalfWidth * 2f, other.xMax) - Mathf.Max(x, other.xMin);
                float height = Mathf.Min(y + BodyHeight, other.yMax) - Mathf.Max(y, other.yMin);
                if (width > 0f && height > 0f)
                {
                    area += width * height;
                }
            }
            return area;
        }

        private Vector2 DefaultDesktopPosition()
        {
            return TryGetDesktopBounds(out Vector2 min, out Vector2 max)
                ? (min + max) * 0.5f
                : ClampDesktopPosition(desktopPosition);
        }

        private void EnsureDesktopWaypoints()
        {
            if (desktopWaypoints != null || !TryGetDesktopBounds(out Vector2 min, out Vector2 max))
            {
                return;
            }
            desktopWaypoints = new Vector2[9];
            for (int row = 0; row < 3; row++)
            {
                for (int column = 0; column < 3; column++)
                {
                    float x = min.x + (max.x - min.x) * (0.2f + column * 0.3f);
                    float y = min.y + (max.y - min.y) * (0.2f + row * 0.3f);
                    desktopWaypoints[row * 3 + column] = new Vector2(x, y);
                }
            }
        }

        private void FaceItem()
        {
            Rect item = TargetRect(target);
            if (item.width <= 0f)
            {
                return;
            }
            facing = Sector(item.center - (PetLocal() + new Vector2(0f, 24f)));
        }

        private Vector2 LoadDesktopPosition()
        {
            int x = ModHelper.GetModDataInt(ModEntry.ModId, ModEntry.DesktopXKey, -1);
            int y = ModHelper.GetModDataInt(ModEntry.ModId, ModEntry.DesktopYKey, -1);
            if (x < 0 || y < 0)
            {
                return DefaultDesktopPosition();
            }
            return ClampDesktopPosition(new Vector2(-CanvasWidth + CanvasWidth * x / 1000f, CanvasHeight * y / 1000f));
        }

        private int NearestWaypoint(Vector2 position)
        {
            int nearest = 0;
            float distance = float.MaxValue;
            for (int i = 0; i < desktopWaypoints.Length; i++)
            {
                float candidate = Vector2.Distance(position, desktopWaypoints[i]);
                if (candidate < distance)
                {
                    nearest = i;
                    distance = candidate;
                }
            }
            return nearest;
        }

        private void SaveDesktopPosition()
        {
            int x = Mathf.Clamp(Mathf.RoundToInt((CanvasWidth + desktopPosition.x) / CanvasWidth * 1000f), 0, 1000);
            int y = Mathf.Clamp(Mathf.RoundToInt(desktopPosition.y / CanvasHeight * 1000f), 0, 1000);
            ModHelper.SetModDataInt(ModEntry.ModId, ModEntry.DesktopXKey, x);
            ModHelper.SetModDataInt(ModEntry.ModId, ModEntry.DesktopYKey, y);
        }

        private static Facing Sector(Vector2 direction)
        {
            int sector = Mathf.RoundToInt(Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg / 45f);
            return (Facing)(((sector % 8) + 8) % 8);
        }

        private bool TryGetDesktopBounds(out Vector2 min, out Vector2 max)
        {
            min = Vector2.zero;
            max = Vector2.zero;
            RectTransform area = null;
            if (EmporiumEntry.Instance != null)
            {
                if (EmporiumEntry.Instance.invElement != null)
                {
                    area = EmporiumEntry.Instance.invElement.rectTransform;
                    if (area == null && EmporiumEntry.Instance.invElement.inner != null)
                    {
                        area = EmporiumEntry.Instance.invElement.inner.rectTransform;
                    }
                }
                if (area == null && EmporiumEntry.Instance.invWindow != null)
                {
                    area = EmporiumEntry.Instance.invWindow.rectTransform;
                }
            }
            if (area == null)
            {
                if (hasDesktopBounds)
                {
                    min = desktopMin;
                    max = desktopMax;
                    return true;
                }
                if (!desktopFailureLogged)
                {
                    desktopFailureLogged = true;
                    ModEntry.LogInfo("Desktop bounds unavailable: all inventory rects are null.");
                }
                return UseFallbackDesktopBounds(out min, out max);
            }
            Vector3[] corners = new Vector3[4];
            area.GetWorldCorners(corners);
            Canvas areaCanvas = area.GetComponentInParent<Canvas>();
            Camera camera = null;
            if (areaCanvas != null && areaCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
            {
                camera = areaCanvas.worldCamera != null ? areaCanvas.worldCamera : Camera.main;
            }
            Vector2 anchorOrigin = new Vector2(canvasRect.rect.width * 0.5f, -canvasRect.rect.height * 0.5f);
            float minX = float.MaxValue;
            float minY = float.MaxValue;
            float maxX = float.MinValue;
            float maxY = float.MinValue;
            foreach (Vector3 corner in corners)
            {
                Vector2 screen = RectTransformUtility.WorldToScreenPoint(camera, corner);
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screen, null, out Vector2 local))
                {
                    local = canvasRect.InverseTransformPoint(screen);
                }
                Vector2 point = local - anchorOrigin;
                if (float.IsNaN(point.x) || float.IsNaN(point.y) || float.IsInfinity(point.x) || float.IsInfinity(point.y))
                {
                    if (!desktopFailureLogged)
                    {
                        desktopFailureLogged = true;
                        ModEntry.LogInfo("Desktop bounds conversion produced an invalid coordinate.");
                    }
                    return UseFallbackDesktopBounds(out min, out max);
                }
                minX = Mathf.Min(minX, point.x);
                minY = Mathf.Min(minY, point.y);
                maxX = Mathf.Max(maxX, point.x);
                maxY = Mathf.Max(maxY, point.y);
            }
            min = new Vector2(minX + 80f, minY + 80f);
            max = new Vector2(maxX - 80f, maxY - 80f);
            if (min.x <= max.x && min.y <= max.y)
            {
                if (!hasDesktopBounds)
                {
                    ModEntry.LogInfo($"Desktop bounds acquired: {min} -> {max}");
                }
                desktopMin = min;
                desktopMax = max;
                hasDesktopBounds = true;
                return true;
            }
            if (hasDesktopBounds)
            {
                min = desktopMin;
                max = desktopMax;
                return true;
            }
            return UseFallbackDesktopBounds(out min, out max);
        }

        private bool TryGetStandingSpot(out Vector2 spot)
        {
            spot = rect.anchoredPosition;
            Rect item = TargetRect(target);
            if (item.width <= 0f || item.height <= 0f)
            {
                return false;
            }
            if (!sideChosen)
            {
                approachFromLeft = PetLocal().x < item.center.x;
                sideChosen = true;
            }
            Vector2 left = new Vector2(item.xMin - SideGap - BodyHalfWidth, item.yMin - 10f + PetHalf);
            Vector2 right = new Vector2(item.xMax + SideGap + BodyHalfWidth, item.yMin - 10f + PetHalf);
            Vector2 front = new Vector2(item.center.x, item.yMin - FrontGap - BodyHeight + PetHalf);
            Vector2 behind = new Vector2(item.center.x, item.yMax + SideGap + PetHalf);
            float half = CanvasWidth * 0.5f;
            float floor = TryGetDesktopBounds(out Vector2 min, out Vector2 max) ? min.y - CanvasHeight * 0.5f : float.NegativeInfinity;
            Vector2 best = approachFromLeft ? left : right;
            float bestCost = float.MaxValue;
            for (int i = 0; i < 4; i++)
            {
                Vector2 candidate = i == 0 ? (approachFromLeft ? left : right)
                    : i == 1 ? (approachFromLeft ? right : left)
                    : i == 2 ? front : behind;
                float cost = i;
                if (candidate.x - BodyHalfWidth < -half + 20f || candidate.x + BodyHalfWidth > half - 20f || candidate.y - PetHalf < floor)
                {
                    cost += 1000f;
                }
                cost += CoveredArea(candidate) * 0.02f;
                if (cost < bestCost)
                {
                    bestCost = cost;
                    best = candidate;
                }
            }
            spot = best - new Vector2(half, -CanvasHeight * 0.5f);
            return true;
        }

        private void UpdateWalk(bool walking, float speed, float deltaTime)
        {
            if (walking)
            {
                float rate = Mathf.Clamp(speed / (StepLength * 2f), MinCycleRate, MaxCycleRate);
                walkCyclePos = (walkCyclePos + rate * WalkCycleFrames * deltaTime) % WalkCycleFrames;
            }
            else
            {
                walkCyclePos = 0f;
            }
            body.localRotation = Quaternion.identity;
            float breath = walking ? 1f : 1f + Mathf.Sin(Time.unscaledTime * 2.4f) * 0.012f;
            body.localScale = new Vector3(1f, breath, 1f);
            body.anchoredPosition = Vector2.zero;
        }

        private void UpdateWander()
        {
            if (returningToDesk)
            {
                if (Vector2.Distance(rect.anchoredPosition, wanderDestination) > 4f)
                {
                    return;
                }
                returningToDesk = false;
                wandering = false;
                desktopPosition = wanderDestination;
                currentWaypoint = -1;
                nextWanderTime = Time.unscaledTime + 4f;
                SaveDesktopPosition();
                ModEntry.LogInfo("Pet returned to desktop: " + desktopPosition);
                return;
            }
            if (wandering)
            {
                if (Vector2.Distance(rect.anchoredPosition, wanderDestination) > 4f)
                {
                    return;
                }
                wandering = false;
                desktopPosition = wanderDestination;
                nextWanderTime = Time.unscaledTime + 1.5f + (float)wanderRandom.NextDouble() * 1.5f;
                return;
            }
            if (Time.unscaledTime < nextWanderTime || !TryGetDesktopBounds(out Vector2 min, out Vector2 max))
            {
                return;
            }
            EnsureDesktopWaypoints();
            if (currentWaypoint < 0)
            {
                currentWaypoint = NearestWaypoint(rect.anchoredPosition);
            }
            List<int> options = WaypointNeighbors(currentWaypoint);
            int next = options[wanderRandom.Next(options.Count)];
            wanderDestination = desktopWaypoints[next];
            currentWaypoint = next;
            wandering = true;
            ModEntry.LogInfo("Pet wander target: " + wanderDestination);
        }

        private bool UseFallbackDesktopBounds(out Vector2 min, out Vector2 max)
        {
            min = new Vector2(-CanvasWidth + CanvasWidth * 0.297f, CanvasHeight * 0.023f);
            max = new Vector2(-CanvasWidth + CanvasWidth * 0.702f, CanvasHeight * 0.319f);
            desktopMin = min;
            desktopMax = max;
            hasDesktopBounds = true;
            ModEntry.LogInfo("Desktop bounds using normalized fallback: " + min + " -> " + max);
            return true;
        }

        private static List<int> WaypointNeighbors(int index)
        {
            List<int> neighbors = new List<int>();
            int row = index / 3;
            int column = index % 3;
            if (column > 0) neighbors.Add(index - 1);
            if (column < 2) neighbors.Add(index + 1);
            if (row > 0) neighbors.Add(index - 3);
            if (row < 2) neighbors.Add(index + 3);
            return neighbors;
        }

    }
}
