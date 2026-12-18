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
        private void BeginDrag(Vector2 screenPoint)
        {
            if (closing || boundNest == null)
            {
                return;
            }
            dragging = true;
            groupEnd = -1;
            wandering = false;
            returningToDesk = false;
            currentWaypoint = -1;
            dragMouseStart = screenPoint;
            dragStartPosition = rect.anchoredPosition;   // mid-travel the saved desk position is stale
            dragDistance = 0f;
            target = null;
            highlight.Hide();
            VoiceRuntime.Stop();
            ModEntry.LogInfo("Pet desktop drag started");
        }

        private void CheckCustomerArrival()
        {
            if (Traveling)
            {
                return;          // finish the drop / climb before any new report starts
            }
            StoreClientInstance current = PlayerStore.Instance.currentClientInstance;
            if (!ReferenceEquals(current, observedCustomer))
            {
                observedCustomer = current;
                customerChecked = false;
                augAlerted = false;
                augAlertPending = false;
                pendingCustomerReport = false;
                augCustomer = null;
                augReportDelayUntil = 0f;
            }
            if (current == null)
            {
                return;
            }

            // A silent check on every arrival. A normal customer goes through the old path with no
            // extra bubble, line or delay; only an augmented one gets the warning first.
            if (!augAlerted)
            {
                augAlerted = true;
                StoreClient blueprint = current.GetClientBlueprint();
                if (blueprint != null && blueprint.isAug)
                {
                    augCustomer = current;
                    augAlertPending = true;
                    pendingCustomerReport = true;
                    TryAnnounceAug();
                    return;
                }
            }
            if (augAlertPending)
            {
                TryAnnounceAug();
                return;
            }
            if (pendingCustomerReport)
            {
                if (Time.unscaledTime < augReportDelayUntil)
                {
                    return;
                }
                pendingCustomerReport = false;
                // Fall through: the warning is over, and the normal item check may start now or
                // later when the customer actually places something on the counter.
            }
            if (customerChecked || reportKind == ReportKind.Manual)
            {
                return;
            }
            if (CurrentCounterItems().Any(i => !GeneralHelper.IsItemOwned(i)))
            {
                customerChecked = true;
                StartCustomerReport();
            }
        }

        private static bool ContainsScreenPoint(RectTransform targetRect, Vector2 screenPoint)
        {
            if (targetRect == null || !targetRect.gameObject.activeInHierarchy)
            {
                return false;
            }
            Canvas canvas = targetRect.GetComponentInParent<Canvas>();
            Camera camera = null;
            if (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay)
            {
                camera = canvas.worldCamera != null ? canvas.worldCamera : Camera.main;
            }
            return RectTransformUtility.RectangleContainsScreenPoint(targetRect, screenPoint, camera);
        }

        private bool ContainsPetScreenPoint(Vector2 screenPoint)
        {
            return rect != null && rect.gameObject.activeInHierarchy
                && RectTransformUtility.RectangleContainsScreenPoint(rect, screenPoint, null);
        }

        private IEnumerable<GameItem> CurrentCounterItems()
        {
            return EmporiumEntry.Instance.GetCountersItems().Where(i => i != null);
        }

        private void DragTo(Vector2 screenPoint)
        {
            if (!dragging)
            {
                return;
            }
            Canvas canvas = ownerCanvas;
            float scale = canvas != null && canvas.scaleFactor > 0f ? canvas.scaleFactor : 1f;
            Vector2 delta = (screenPoint - dragMouseStart) / scale;
            dragDistance = Mathf.Max(dragDistance, delta.magnitude);
            if (Traveling)
            {
                if (dragDistance <= 6f)
                {
                    return;              // it is just a click: let the fall/climb continue
                }
                CancelTravel();          // real drag takes over from the current point
            }
            desktopPosition = ClampScreenPosition(dragStartPosition + delta);
            rect.anchoredPosition = desktopPosition;
        }

        private void EndDrag(Vector2 screenPoint)
        {
            if (!dragging)
            {
                return;
            }
            dragging = false;
            if (dragDistance <= 6f)
            {
                OnClick();
                return;
            }
            if (IsOverOwnNest(screenPoint))
            {
                RestInNest("dropped into nest");
                return;
            }
            if (TryGetDesktopBounds(out Vector2 min, out Vector2 max)
                && (desktopPosition.x < min.x || desktopPosition.x > max.x
                    || desktopPosition.y < min.y || desktopPosition.y > max.y))
            {
                BeginDropFall();
                return;
            }
            desktopPosition = ClampDesktopPosition(desktopPosition);
            rect.anchoredPosition = desktopPosition;
            nextWanderTime = Time.unscaledTime + 4f;
            SaveDesktopPosition();
            ModEntry.LogInfo($"Pet desktop position saved: {desktopPosition}");
        }

        private void HandleDesktopInput()
        {
            Vector2 mouse = Input.mousePosition;
            if (!dragging && Input.GetMouseButtonDown(0) && ContainsPetScreenPoint(mouse))
            {
                BeginDrag(mouse);
            }
            if (!dragging)
            {
                return;
            }
            if (Input.GetMouseButton(0))
            {
                DragTo(mouse);
            }
            if (Input.GetMouseButtonUp(0))
            {
                EndDrag(mouse);
            }
        }

        private bool IsOverOwnNest(Vector2 screenPoint)
        {
            if (boundNest == null)
            {
                return false;
            }
            if (ContainsScreenPoint((boundNest as GameItemElement)?.rectTransform, screenPoint))
            {
                return true;
            }
            if (ContainsScreenPoint(NestItemContent.GetResidentSlot(boundNest)?.rectTransform, screenPoint))
            {
                return true;
            }
            PixelWindow window = boundNest.contentWindow;
            return window != null && ContainsScreenPoint(window.rectTransform, screenPoint);
        }

        private void OnClick()
        {
            if (closing)
            {
                return;
            }
            if (reportActive && manualHold && reportKind == ReportKind.Manual)
            {
                return;
            }
            interactionUntil = Time.unscaledTime + 0.8f;
            if (reportActive)
            {
                AdvanceReport();
            }
            else
            {
                PlayNodAction();
                ModEntry.PlayClickLine();
            }
        }

        private void RestInNest(string reason)
        {
            if (boundNest == null || !boundNest.IsTag(NestItemContent.EnabledTag))
            {
                return;
            }
            EndReport();
            if (boundNest.MayToggleSlotItem() && boundNest.CanToggleSlotItem())
            {
                ModEntry.LogInfo("Pet state changed to rest: " + reason);
                boundNest.ToggleSlotItem();
            }
        }

    }
}
