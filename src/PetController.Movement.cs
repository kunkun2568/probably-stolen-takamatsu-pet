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

        // Smart desk bounds: the store phone marks the desktop's top-left corner and the green
        // summon/dismiss button marks its bottom-right corner. These are game UI objects, so
        // their RectTransforms are resolution independent (no screenshot pixel constants).
        private bool TryGetAnchorDeskArea(out float minX, out float minY, out float maxX, out float maxY)
        {
            minX = minY = maxX = maxY = 0f;
            if (anchorPhone == null && Time.unscaledTime >= nextPhoneProbeTime)
            {
                nextPhoneProbeTime = Time.unscaledTime + 1f;
                TooltipInterface[] tips = UnityEngine.Object.FindObjectsOfType<TooltipInterface>();
                int n = 0;
                string sample = "";
                foreach (TooltipInterface t in tips)
                {
                    if (t == null || !t.gameObject.activeInHierarchy) continue;
                    string tip = null;
                    try { tip = t.GetTooltip(); } catch { }
                    if (string.IsNullOrEmpty(tip)) continue;
                    n++;
                    if (n <= 12) sample += "[" + t.gameObject.name + "]" + tip + " ";
                    if (tip.Contains("电话") || tip.ToLowerInvariant().Contains("phone"))
                    {
                        anchorPhone = t;
                        break;
                    }
                }
                if (!tooltipProbeLogged)
                {
                    tooltipProbeLogged = true;
                    ModEntry.LogInfo($"Desktop anchor probe: {tips.Length} TooltipInterface; texts={n}; sample={sample}; phone={(anchorPhone == null ? "none" : anchorPhone.gameObject.name)}");
                }
                if (anchorPhone == null)
                {
                    // The phone is not a TooltipInterface. Look at the StorePhoneObject's own
                    // active raycast Graphics and choose the largest small graphic (the desk phone).
                    StorePhoneObject root = UnityEngine.Object.FindObjectOfType<StorePhoneObject>();
                    if (root != null)
                    {
                        float fullArea = canvasRect.rect.width * canvasRect.rect.height;
                        Graphic best = null; float bestArea = 0f; string cand = "";
                        foreach (Graphic g in root.GetComponentsInChildren<Graphic>(false))
                        {
                            if (g == null || !g.raycastTarget || !g.isActiveAndEnabled) continue;
                            if (!TryGetTransformCanvasBounds(g.rectTransform, out Vector2 gl, out Vector2 gh)) continue;
                            float gw = gh.x - gl.x, gh2 = gh.y - gl.y; if (gw < 8f || gh2 < 8f) continue;
                            float ga = gw * gh2;
                            cand += " " + g.gameObject.name + "(" + Mathf.RoundToInt(ga) + ")";
                            if (ga > fullArea * 0.25f) continue;
                            if (ga > bestArea) { bestArea = ga; best = g; }
                        }
                        if (best != null)
                        {
                            anchorPhone = best;
                            ModEntry.LogInfo("Desktop phone graphic fallback: " + best.gameObject.name + " area=" + Mathf.RoundToInt(bestArea) + "; candidates:" + cand);
                        }
                        else ModEntry.LogInfo("Desktop phone graphic fallback: none; candidates:" + cand);
                    }
                }
            }
            if (anchorDismiss == null) anchorDismiss = UnityEngine.Object.FindObjectOfType<StoreDismissButton>();
            if (anchorPhone == null || anchorDismiss == null) return false;
            if (anchorPhone == null) return false;
            if (!TryGetTransformCanvasBounds(anchorPhone.transform, out Vector2 pMin, out Vector2 pMax)) return false;
            if (!TryGetTransformCanvasBounds(anchorDismiss.transform, out Vector2 bMin, out Vector2 bMax)) return false;
            minX = pMin.x;
            maxY = pMax.y;
            maxX = bMax.x;
            minY = bMin.y;
            if (!anchorBoundsLogged)
            {
                anchorBoundsLogged = true;
                ModEntry.LogInfo($"Desktop anchors: phone [{anchorPhone.gameObject.name}] {pMin}->{pMax}; dismiss button [{anchorDismiss.gameObject.name}] {bMin}->{bMax}; desk {minX},{minY}->{maxX},{maxY}");
            }
            return minX < maxX - 20f && minY < maxY - 20f;
        }

        private bool TryGetTransformCanvasBounds(Transform t, out Vector2 lo, out Vector2 hi)
        {
            lo = hi = Vector2.zero;
            RectTransform rt = t as RectTransform;
            if (rt != null && TryGetCanvasBounds(rt, out lo, out hi)) return true;
            Renderer renderer = t.GetComponentInChildren<Renderer>();
            if (renderer == null) return false;
            Bounds b = renderer.bounds;
            Camera cam = Camera.main;
            Vector3[] cs = { new Vector3(b.min.x,b.min.y,b.center.z), new Vector3(b.max.x,b.max.y,b.center.z), new Vector3(b.min.x,b.max.y,b.center.z), new Vector3(b.max.x,b.min.y,b.center.z) };
            float sx0=float.MaxValue, sy0=float.MaxValue, sx1=float.MinValue, sy1=float.MinValue;
            foreach (Vector3 c in cs)
            {
                Vector3 sp = cam != null ? cam.WorldToScreenPoint(c) : c;
                sx0=Mathf.Min(sx0,sp.x); sx1=Mathf.Max(sx1,sp.x); sy0=Mathf.Min(sy0,sp.y); sy1=Mathf.Max(sy1,sp.y);
            }
            Vector2 anchorOrigin = new Vector2(canvasRect.rect.width * 0.5f, -canvasRect.rect.height * 0.5f);
            float ax0=float.MaxValue, ay0=float.MaxValue, ax1=float.MinValue, ay1=float.MinValue;
            for (int i=0;i<4;i++)
            {
                Vector2 sp = new Vector2(i==0||i==2?sx0:sx1, i<2?sy0:sy1);
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, sp, null, out Vector2 local)) return false;
                Vector2 q = local - anchorOrigin;
                ax0=Mathf.Min(ax0,q.x); ax1=Mathf.Max(ax1,q.x); ay0=Mathf.Min(ay0,q.y); ay1=Mathf.Max(ay1,q.y);
            }
            lo = new Vector2(ax0,ay0); hi = new Vector2(ax1,ay1);
            return true;
        }
        private static readonly Vector2[] EmptyZones = new Vector2[0];

        private bool RebuildDesktopZones()
        {
            EmporiumEntry entry = EmporiumEntry.Instance;
            if (entry == null) return false;
            List<Vector2> zmins = new List<Vector2>();
            List<Vector2> zmaxs = new List<Vector2>();

            // Prefer the phone top-left / green dismiss-button bottom-right anchor box for the
            // big desk. Only if the phone tooltip cannot be found do we use the old verified
            // front/back counter union. The window showcase is always a separate rectangle.
            bool anchored = false;   // 最终决定：不再用锚点，范围回到 0.22/0.23.1 的旧 front/back 值
            bool any = false;
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            if (entry.backInvWindow != null) AccumulateCounterArea(entry.backInvWindow.rectTransform, ref any, ref minX, ref minY, ref maxX, ref maxY);
            if (entry.backInvinvElement != null && entry.backInvinvElement.inner != null) AccumulateCounterArea(entry.backInvinvElement.inner.rectTransform, ref any, ref minX, ref minY, ref maxX, ref maxY);
            if (entry.frontInvWindow != null) AccumulateCounterArea(entry.frontInvWindow.rectTransform, ref any, ref minX, ref minY, ref maxX, ref maxY);
            if (entry.frontInvinvElement != null && entry.frontInvinvElement.inner != null) AccumulateCounterArea(entry.frontInvinvElement.inner.rectTransform, ref any, ref minX, ref minY, ref maxX, ref maxY);
            if (any) AddZone(zmins, zmaxs, minX, minY, maxX, maxY);

            // The inner tabletop seen through the shop window is a separate rectangle. It sits
            // above/behind the outer counter; do NOT union it with the front/back counter box
            // (that turned both desks into one huge rectangle that covered the background).
            if (anchored && entry.showcaseElement != null && entry.showcaseElement.inner != null
                && TryGetCanvasBounds(entry.showcaseElement.inner.rectTransform, out Vector2 sMin, out Vector2 sMax))
            {
                AddZone(zmins, zmaxs, sMin.x, sMin.y, sMax.x, sMax.y);
            }

            if (zmins.Count == 0) return false;
            bool changed = zmins.Count != desktopZonesMin.Length;
            if (!changed)
            {
                for (int i = 0; i < zmins.Count; i++)
                    if ((desktopZonesMin[i] - zmins[i]).sqrMagnitude > 1f || (desktopZonesMax[i] - zmaxs[i]).sqrMagnitude > 1f) { changed = true; break; }
            }
            if (changed)
            {
                desktopZonesMin = zmins.ToArray();
                desktopZonesMax = zmaxs.ToArray();
                desktopZoneIndex = -1;
                desktopWaypoints = null;
                currentWaypoint = -1;
                string desc = "";
                for (int i = 0; i < zmins.Count; i++) desc += $"[{i}] {zmins[i]}..{zmaxs[i]} ";
                ModEntry.LogInfo("Desktop zones: " + desc);
            }
            return true;
        }

        private static void AddZone(List<Vector2> zmins, List<Vector2> zmaxs, float minX, float minY, float maxX, float maxY)
        {
            const float margin = 20f;
            Vector2 lo = new Vector2(minX + margin, minY + margin);
            Vector2 hi = new Vector2(maxX - margin, maxY - margin);
            if (lo.x > hi.x || lo.y > hi.y) return;
            for (int i = 0; i < zmins.Count; i++)
            {
                if ((zmins[i] - lo).sqrMagnitude < 1f && (zmaxs[i] - hi).sqrMagnitude < 1f) return;
            }
            zmins.Add(lo); zmaxs.Add(hi);
        }

        private int ChooseDesktopZone(Vector2 pos)
        {
            int n = desktopZonesMin.Length;
            if (n <= 1) return 0;
            for (int i = 0; i < n; i++)
            {
                if (pos.x >= desktopZonesMin[i].x && pos.x <= desktopZonesMax[i].x
                    && pos.y >= desktopZonesMin[i].y && pos.y <= desktopZonesMax[i].y) return i;
            }
            int best = 0; float bestD = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                float cx = Mathf.Clamp(pos.x, desktopZonesMin[i].x, desktopZonesMax[i].x);
                float cy = Mathf.Clamp(pos.y, desktopZonesMin[i].y, desktopZonesMax[i].y);
                float d = (new Vector2(cx, cy) - pos).sqrMagnitude;
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        private bool TryGetDesktopBounds(out Vector2 min, out Vector2 max)
        {
            min = Vector2.zero;
            max = Vector2.zero;
            if (EmporiumEntry.Instance != null && RebuildDesktopZones())
            {
                int chosen = ChooseDesktopZone(rect.anchoredPosition);
                if (desktopZoneIndex != chosen || !hasDesktopBounds)
                {
                    desktopZoneIndex = chosen;
                    desktopMin = desktopZonesMin[chosen];
                    desktopMax = desktopZonesMax[chosen];
                    desktopWaypoints = null;
                    currentWaypoint = -1;
                    hasDesktopBounds = true;
                    ModEntry.LogInfo($"Desktop current zone {chosen}/{desktopZonesMin.Length}: {desktopMin} -> {desktopMax}");
                }
                min = desktopMin; max = desktopMax;
                return true;
            }
            if (hasDesktopBounds)
            {
                min = desktopMin; max = desktopMax;
                return true;
            }
            if (!desktopFailureLogged)
            {
                desktopFailureLogged = true;
                ModEntry.LogInfo("Desktop counter bounds unavailable; using normalized fallback.");
            }
            return UseFallbackDesktopBounds(out min, out max);
        }

        private bool TryFindLandingY(float x, float prevY, float nextY, out float landingY)
        {
            landingY = float.MinValue;
            if (!RebuildDesktopZones()) return false;
            for (int i = 0; i < desktopZonesMin.Length; i++)
            {
                Vector2 lo = desktopZonesMin[i], hi = desktopZonesMax[i];
                if (x >= lo.x && x <= hi.x && prevY >= hi.y && nextY <= hi.y && hi.y > landingY)
                    landingY = hi.y;
            }
            return landingY > float.MinValue;
        }

        private void AccumulateCounterArea(RectTransform area, ref bool any, ref float minX, ref float minY, ref float maxX, ref float maxY)
        {
            if (!TryGetCanvasBounds(area, out Vector2 areaMin, out Vector2 areaMax))
            {
                return;
            }
            minX = Mathf.Min(minX, areaMin.x);
            minY = Mathf.Min(minY, areaMin.y);
            maxX = Mathf.Max(maxX, areaMax.x);
            maxY = Mathf.Max(maxY, areaMax.y);
            any = true;
        }

        // RectTransform corners in the coordinate space of the pet's own canvas, measured from
        // the bottom-right corner (the pet's anchor). Getting this from screen points is the
        // same idea as before; the direct inverse transform is a second way in when the
        // utility call says the point is outside a rect (it can still be a perfectly good point).
        private bool TryGetCanvasBounds(RectTransform area, out Vector2 areaMin, out Vector2 areaMax)
        {
            areaMin = Vector2.zero;
            areaMax = Vector2.zero;
            if (area == null || !area.gameObject.activeInHierarchy)
            {
                return false;
            }
            area.GetWorldCorners(corners);
            Canvas areaCanvas = area.GetComponentInParent<Canvas>();
            Camera camera = null;
            if (areaCanvas != null && areaCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
            {
                camera = areaCanvas.worldCamera != null ? areaCanvas.worldCamera : Camera.main;
            }
            Vector2 anchorOrigin = new Vector2(canvasRect.rect.width * 0.5f, -canvasRect.rect.height * 0.5f);
            float minX = float.MaxValue, minY = float.MaxValue;
            float maxX = float.MinValue, maxY = float.MinValue;
            foreach (Vector3 corner in corners)
            {
                Vector2 screen = RectTransformUtility.WorldToScreenPoint(camera, corner);
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screen, null, out Vector2 local))
                {
                    local = canvasRect.InverseTransformPoint(corner);
                }
                Vector2 point = local - anchorOrigin;
                if (float.IsNaN(point.x) || float.IsNaN(point.y) || float.IsInfinity(point.x) || float.IsInfinity(point.y))
                {
                    return false;
                }
                minX = Mathf.Min(minX, point.x);
                minY = Mathf.Min(minY, point.y);
                maxX = Mathf.Max(maxX, point.x);
                maxY = Mathf.Max(maxY, point.y);
            }
            if (maxX - minX < 2f || maxY - minY < 2f)
            {
                return false;
            }
            areaMin = new Vector2(minX, minY);
            areaMax = new Vector2(maxX, maxY);
            return true;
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
            float breath = walking ? 1f : 1f + Mathf.Sin(Time.unscaledTime * 2.4f) * 0.012f;
            body.localRotation = Quaternion.identity;   // no fake rocking/squashing: real frames only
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
                // Every so often rest a little longer so the seated idle pose can show.
                nextWanderTime = Time.unscaledTime + (wanderRandom.NextDouble() < 0.25
                    ? 6f + (float)wanderRandom.NextDouble() * 2f
                    : 1.5f + (float)wanderRandom.NextDouble() * 1.5f);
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
