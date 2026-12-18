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
        private void AdvanceReport()
        {
            if (!reportActive || report == null)
            {
                return;
            }
            reportIndex++;
            if (reportIndex >= report.Entries.Count)
            {
                EndReport();
                return;
            }
            AppraisalEntry entry = report.Entries[reportIndex];
            // A run of genuine goods gets one bubble; the pet still walks to and marks each of them.
            if (entry.Verdict == Verdict.Genuine)
            {
                int end = reportIndex;
                while (end + 1 < report.Entries.Count && report.Entries[end + 1].Verdict == Verdict.Genuine)
                {
                    end++;
                }
                if (end > reportIndex)
                {
                    groupEnd = end;
                    groupCursor = reportIndex;
                    groupStep = GroupDwell;
                    var names = new List<string>();
                    for (int i = reportIndex; i <= end; i++)
                    {
                        names.Add(report.Entries[i].Name);
                    }
                    target = FindTarget(entry.Item);
                    highlight.Show(entry.Item);
                    PrepareStandingSpot();
                    SetBubbleText(dialogue.ComposeGenuineGroup(names, ReportLocation(), CurrentMood()));
                    bubble.SetActive(true);
                    reportWait = SpokenFor(GroupDwell * (end - reportIndex + 1));
                    log.Log("Appraisal genuine group: " + bubbleText.text);
                    return;
                }
            }
            groupEnd = -1;
            target = FindTarget(entry.Item);
            highlight.Show(entry.Item);
            PrepareStandingSpot();
            SetBubbleText(EntryBubble(entry));
            if (entry.Verdict == Verdict.Fake)
            {
                PlayShakeAction();                 // a small "no" while it points at the fake
            }
            bubble.SetActive(true);
            reportWait = SpokenFor(3.2f);
            log.Log("Appraisal detail: " + bubbleText.text);
        }

        private void BeginReport(AppraisalSummary summary, string location, ReportKind kind)
        {
            if (closing || summary == null)
            {
                return;
            }
            CancelTravel();
            int skipped = summary.Entries.Count(e => e.Verdict == Verdict.NotApplicable);
            List<AppraisalEntry> skippedEntries = summary.Entries.Where(e => e.Verdict == Verdict.NotApplicable).ToList();
            summary.Entries = summary.Entries.Where(e => e.Verdict != Verdict.NotApplicable).ToList();
            if (summary.Entries.Count == 0)
            {
                reportActive = false;
                report = null;
                dialogue = null;
                target = null;
                highlight.Hide();
                if (kind == ReportKind.Manual && skippedEntries.Count == 1)
                {
                    // A single inspected item that does not need authentication still gets its
                    // own named line, instead of the generic "这批不用看".
                    string text = new DialogueComposer().ComposeEntry(skippedEntries[0], DialogueLocation.Manual, CurrentMood());
                    SetBubbleText(text);
                    passiveBubbleUntil = Time.unscaledTime + SpokenFor(2.5f);
                    bubble.SetActive(true);
                    log.Log("Appraisal manual not applicable: " + text);
                }
                else if (skipped > 0)
                {
                    SetBubbleText("这批不用看。");
                    passiveBubbleUntil = Time.unscaledTime + SpokenFor(2.5f);
                    bubble.SetActive(true);
                    log.Log("Appraisal skipped: no items require authentication.");
                }
                return;
            }
            passiveBubbleUntil = 0f;
            report = summary;
            report.Entries = report.Entries.OrderBy(e => ItemPosition(e.Item).x).ThenByDescending(e => ItemPosition(e.Item).y).ToList();
            reportKind = kind;
            dialogue = new DialogueComposer();
            reportIndex = -1;
            groupEnd = -1;
            reportActive = true;
            target = null;
            highlight.Hide();
            inPlace = false;
            SetBubbleText(dialogue.ComposeSummary(report, ReportLocation(), CurrentMood()));
            bubble.SetActive(true);
            reportWait = SpokenFor(2.5f);
            log.Log("Appraisal report: " + bubbleText.text);
        }

        private PetMood CurrentMood()
        {
            return boundNest != null ? HungerService.GetMood(boundNest) : PetMood.Starving;
        }

        internal void EndManualReport()
        {
            manualHold = false;
            if (reportActive && reportKind == ReportKind.Manual)
            {
                EndReport();
            }
        }

        private void EndReport()
        {
            if (report != null && report.Entries != null && report.Entries.Count > 0
                && report.Entries.All(entry => entry.Verdict == Verdict.Genuine))
            {
                Cheer();
            }
            reportActive = false;
            manualHold = false;
            groupEnd = -1;
            passiveBubbleUntil = 0f;
            reportKind = ReportKind.None;
            report = null;
            dialogue = null;
            target = null;
            highlight.Hide();
            VoiceRuntime.Stop();
            wandering = false;
            nextWanderTime = Time.unscaledTime + 2f;
            bubble.SetActive(false);
            TryAnnounceAug();
        }

        private string EntryBubble(AppraisalEntry entry)
        {
            string text = dialogue.ComposeEntry(entry, ReportLocation(), CurrentMood());
            int correct = AppraisalEngine.CorrectValue(entry.Item);
            long current = entry.Item != null ? entry.Item.GetValue() : 0L;
            if (correct > 0)
            {
                // A price-bearing good always gets a price line: "no adjustment needed" when the
                // current offer is already right, instead of mentioning nothing at all.
                string price = current > 0
                    ? dialogue.ComposePrice(Math.Abs(current - correct) >= 5
                        ? new PriceQuote
                        {
                            Current = current.ToString(),
                            Correct = correct.ToString(),
                            Delta = Math.Abs(current - correct).ToString()
                        }
                        : new PriceQuote { Current = current.ToString() }, CurrentMood())
                    : dialogue.ComposePrice(new PriceQuote(), CurrentMood());
                if (!string.IsNullOrWhiteSpace(price))
                {
                    text += " " + price;
                }
            }
            return text;
        }

        private RectTransform FindTarget(GameItem item)
        {
            return (item as GameItemElement)?.rectTransform;
        }

        private static bool HasRect(RectTransform rect)
        {
            return rect != null && rect.gameObject.activeInHierarchy;
        }

        private bool HasTarget()
        {
            return target != null && target.gameObject.activeInHierarchy;
        }

        private Vector2 ItemPosition(GameItem item)
        {
            RectTransform itemRect = (item as GameItemElement)?.rectTransform;
            return itemRect != null ? (Vector2)itemRect.position : new Vector2(float.MaxValue, float.MinValue);
        }

        private Vector2 PetLocal()
        {
            return rect.anchoredPosition + new Vector2(CanvasWidth * 0.5f, -CanvasHeight * 0.5f);
        }

        private void PlaceHighlight()
        {
            Rect item = TargetRect(target);
            if (item.width > 0f && item.height > 0f)
            {
                highlight.Place(item, PetLocal());
            }
        }

        private void PrepareStandingSpot()
        {
            inPlace = false;
            travelTime = 0f;
            neighbours = null;
            RectTransform own = target;
            if (!HasTarget())
            {
                return;
            }
            var others = new List<Rect>();
            foreach (GameItem other in CurrentCounterItems())
            {
                GameItemElement element = other as GameItemElement;
                RectTransform rect = element != null ? element.rectTransform : null;
                if (rect == own || !HasRect(rect))
                {
                    continue;
                }
                Rect area = TargetRect(rect);
                if (area.width > 0f)
                {
                    others.Add(area);
                }
            }
            neighbours = others;
            sideChosen = false;
        }

        private DialogueLocation ReportLocation()
        {
            switch (reportKind)
            {
                case ReportKind.Customer:
                    return DialogueLocation.Customer;
                case ReportKind.Desk:
                    return DialogueLocation.Desk;
                default:
                    return DialogueLocation.Manual;
            }
        }

        // The augmented-human warning is the highest-priority speech: it waits for an open report or a
        // drag to finish, then fires before any item appraisal for that same customer.
        private void TryAnnounceAug()
        {
            if (!augAlertPending || closing || dragging || reportActive || boundNest == null)
            {
                return;
            }
            if (augCustomer == null || !ReferenceEquals(PlayerStore.Instance.currentClientInstance, augCustomer))
            {
                augAlertPending = false;
                pendingCustomerReport = false;
                return;
            }
            string text = new DialogueComposer().ComposeAugIdentify();
            if (string.IsNullOrWhiteSpace(text))
            {
                ModEntry.LogError("DialogueComposer missing pool 'aug.identify'; augmented warning skipped");
                augAlertPending = false;
                return;
            }
            augAlertPending = false;
            Say(text);
            PlayShakeAction();
            augReportDelayUntil = passiveBubbleUntil;
            ModEntry.LogInfo("Aug identified: " + text);
        }

        private void StartCustomerReport()
        {
            IEnumerable<GameItem> items = CurrentCounterItems().Where(i => !GeneralHelper.IsItemOwned(i));
            BeginReport(AppraisalEngine.Analyze(items), "客人提供的商品", ReportKind.Customer);
        }

        internal void StartDeskReport()
        {
            var items = CurrentCounterItems().Where(i => GeneralHelper.IsItemOwned(i)).ToList();
            if (items.Count == 0)
            {
                return;                         // empty desk: no "这批不用看" on opening
            }
            BeginReport(AppraisalEngine.Analyze(items), "你的桌面", ReportKind.Desk);
        }

        internal void StartManualReport(GameItem item)
        {
            if (item == null)
            {
                return;
            }
            if (reportActive && reportKind == ReportKind.Manual && report != null
                && report.Entries.Count == 1 && report.Entries[0].Item == item)
            {
                // Same item still under the magnifier: keep the line/point, do not replay.
                manualHold = true;
                return;
            }
            manualHold = true;
            BeginReport(AppraisalEngine.Analyze(new[] { item }), "你手上拿的这个", ReportKind.Manual);
            if (reportActive)
            {
                // The manual summary is just "你手上这个，我来看"; go straight to the item detail,
                // then the hold keeps that detail and the point while the magnifier stays open.
                AdvanceReport();
            }
        }

        private Rect TargetRect(RectTransform targetRect)
        {
            if (targetRect == null || !targetRect.gameObject.activeInHierarchy)
            {
                return new Rect();
            }
            targetRect.GetWorldCorners(corners);
            Canvas canvas = targetRect.GetComponentInParent<Canvas>();
            Camera camera = null;
            if (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay)
            {
                camera = canvas.worldCamera != null ? canvas.worldCamera : Camera.main;
            }
            Vector2 min = Vector2.positiveInfinity;
            Vector2 max = Vector2.negativeInfinity;
            foreach (Vector3 corner in corners)
            {
                Vector2 screen = RectTransformUtility.WorldToScreenPoint(camera, corner);
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screen, null, out Vector2 local)
                    || float.IsNaN(local.x) || float.IsNaN(local.y))
                {
                    return new Rect();
                }
                min = Vector2.Min(min, local);
                max = Vector2.Max(max, local);
            }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

    }
}
