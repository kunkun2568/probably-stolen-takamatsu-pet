using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TakamatsuPet
{
    public sealed partial class PetController : MonoBehaviour
    {
        private enum ReportKind
        {
            None,
            Customer,
            Desk,
            Manual
        }

        // Eight compass sectors, ordered by atan2 angle / 45 degrees so the index is the sector.
        private enum Facing { Right = 0, UpRight = 1, Up = 2, UpLeft = 3, Left = 4, DownLeft = 5, Down = 6, DownRight = 7 }
        private static readonly string[] FacingNames =
            { "right", "upright", "up", "upleft", "left", "downleft", "down", "downright" };

        // Two speeds: a slow waddle around the desk, a hurry when there is something to appraise.
        private const float WanderSpeed = 60f;
        private const float WorkSpeed = 480f;
        private const float StepLength = 30f;           // travel per waddle step
        // The walk is a frame cycle cut from a model-generated video, not a rotated still:
        // one cycle = one left+right step pair, played faster when the pet hurries.
        private const int WalkCycleFrames = 12;
        private const float MinCycleRate = 0.6f;        // cycles per second while roaming
        private const float MaxCycleRate = 1.6f;        // ... and while hurrying
        // Presenting an item: the pet leaves the desk panel and stands beside the item on the counter,
        // flipper to outline, feet on the item's base line. Sizes are of the figure inside the 160 box.
        private const float SideGap = 30f;              // item edge to the pet's flipper
        private const float FrontGap = 10f;             // item base to the top of the pet's head
        private const float BodyHalfWidth = 50f;
        private const float BodyHeight = 126f;
        private const float PetHalf = 80f;              // the 160 box; its bottom is where the feet are
        private const float MaxTravelTime = 6f;         // a line is never held longer than this for the walk
        private const float GroupDwell = 1.6f;          // per genuine item while one merged bubble is up
        internal static PetController Active { get; private set; }
        private ModLog log;
        private Sprite spriteDrag, spriteTalk, spriteCheer, spritePointFront, spritePointSide;
        private Sprite spriteIdleLeft, spriteIdleRight, spriteSit, spriteFall, spriteFall2, spriteLand, spriteClimb, spriteMantle;
        private float idleSeconds;
        private Sprite spriteIdleLeftBlink, spriteIdleRightBlink, spriteSitBlink, spriteClimb2;
        private Sprite spriteSitB, spriteSitBBlink;
        private int sitVariant;
        private Component anchorPhone;
        private StoreDismissButton anchorDismiss;
        private bool anchorBoundsLogged;
        private bool tooltipProbeLogged;
        private float nextPhoneProbeTime;
        private bool wasWalking;
        private int lastWalkFrame;
        private float stopTailUntil;
        private int tailSector;
        private int tailFrame;
        private Sprite[] wakeFrames, nodFrames, shakeFrames;
        private Sprite[] actionFrames;
        private float actionStarted, actionFrameTime, actionDuration;
        private float cheerUntil;
        private readonly Sprite[] stands = new Sprite[8];
        private readonly Sprite[][] walks = new Sprite[8][];
        private Image image;              // on a child pinned to the feet, so the picture never moves the position
        private RectTransform body;
        private RectTransform rect;
        private RectTransform canvasRect;
        private Canvas ownerCanvas;
        private GameObject bubble;
        private RectTransform bubbleRect;
        private TMP_Text bubbleText;
        private RectTransform target;
        private ItemHighlight highlight;
        private List<Rect> neighbours;                   // other goods on the counter, for the standing spot
        private readonly Vector3[] corners = new Vector3[4];
        private bool approachFromLeft;
        private bool sideChosen;
        private bool inPlace;
        private float travelTime;
        private AppraisalSummary report;
        private DialogueComposer dialogue;
        private ReportKind reportKind;
        private int reportIndex = -1;
        private float reportWait;
        private bool reportActive;
        private bool manualHold;
        private int groupEnd = -1;                      // last index of a merged run of genuine goods
        private int groupCursor;
        private float groupStep;
        private StoreClientInstance observedCustomer;
        private bool customerChecked;
        private bool augAlerted;                        // the silent isAug check already ran for this customer
        private bool augAlertPending;                   // warning waiting for the current report/drag to end
        private bool pendingCustomerReport;             // items to appraise after the warning
        private StoreClientInstance augCustomer;        // the customer the pending warning belongs to
        private float augReportDelayUntil;              // do not start the report over the warning
        private GameItem boundNest;
        private bool closing;
        private float closeWait;
        private Vector2 desktopPosition = new Vector2(-260f, 150f);
        private bool hasDesktopBounds;
        private bool desktopFailureLogged;
        private Vector2 desktopMin;
        private Vector2[] desktopZonesMin = new Vector2[0];
        private Vector2[] desktopZonesMax = new Vector2[0];
        private int desktopZoneIndex = -1;
        private Vector2 desktopMax;
        private bool dragging;
        private Vector2 dragMouseStart;
        private Vector2 dragStartPosition;
        private float dragDistance;
        private float interactionUntil;
        private float passiveBubbleUntil;
        private bool wandering;
        private bool returningToDesk;
        private Vector2 wanderDestination;
        private Vector2[] desktopWaypoints;
        private int currentWaypoint = -1;
        private float nextWanderTime;
        private float nextCustomerCheck;
        private readonly System.Random wanderRandom = new System.Random();
        private Facing facing;
        private float walkCyclePos;
        private string animationName = "idle";
        internal string CurrentAnimation => animationName;
        internal static bool InputCaptured
        {
            get
            {
                PetController pet = Active;
                return pet != null
                    && pet.gameObject.activeSelf
                    && (pet.dragging || pet.ContainsPetScreenPoint(Input.mousePosition));
            }
        }

        internal void BindNest(GameItem nest)
        {
            boundNest = nest;
            if (nest == null)
            {
                dragging = false;
                EndReport();
                highlight.Hide();
                gameObject.SetActive(false);
            }
            else
            {
                desktopPosition = ClampDesktopPosition(desktopPosition);
                gameObject.SetActive(true);
            }
        }

        internal static PetController Create(ModLog log)
        {
            LoadedMod mod = ModLoader.Mods.Find(m => m.Manifest.ID == ModEntry.ModId);
            if (mod == null)
            {
                throw new InvalidOperationException("The mod is not present in ModLoader.Mods");
            }

            Sprite drag = LoadSprite(mod, "pet_drag"), talk = LoadSprite(mod, "pet_talk"), cheer = LoadSprite(mod, "pet_cheer");
            Sprite pointFront = LoadSprite(mod, "pet_point_front"), pointSide = LoadSprite(mod, "pet_point_side");
            Sprite idleLeft = LoadSprite(mod, "idle_left"), idleRight = LoadSprite(mod, "idle_right");
            Sprite sit = LoadSprite(mod, "pet_sit"), fall = LoadSprite(mod, "pet_fall"), fall2 = LoadSprite(mod, "pet_fall_01"), land = LoadSprite(mod, "pet_land");
            Sprite climb = LoadSprite(mod, "pet_climb"), mantle = LoadSprite(mod, "pet_mantle");
            Sprite idleLeftBlink = LoadSprite(mod, "idle_left_blink"), idleRightBlink = LoadSprite(mod, "idle_right_blink");
            Sprite sitBlink = LoadSprite(mod, "pet_sit_blink"), climb2 = LoadSprite(mod, "pet_climb_02");
            Sprite sitB = LoadSprite(mod, "pet_sit_b"), sitBBlink = LoadSprite(mod, "pet_sit_b_blink");
            Sprite[] wake = { LoadSprite(mod, "pet_wake_00"), LoadSprite(mod, "pet_wake_01"), LoadSprite(mod, "pet_wake_02") };
            Sprite[] shake = { LoadSprite(mod, "pet_shake_left"), LoadSprite(mod, "pet_shake_right") };
            Sprite[] stands = new Sprite[8];
            Sprite[][] walks = new Sprite[8][];
            for (int i = 0; i < 8; i++)
            {
                stands[i] = LoadSprite(mod, "stand_" + FacingNames[i]);
                walks[i] = LoadCycle(mod, FacingNames[i]);
            }

            GameObject root = new GameObject("TakamatsuPetCanvas", typeof(RectTransform));
            UnityEngine.Object.DontDestroyOnLoad(root);
            Canvas canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1100;
            CanvasScaler scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            root.AddComponent<GraphicRaycaster>();

            GameObject petObject = new GameObject("TakamatsuPenguin", typeof(RectTransform));
            petObject.transform.SetParent(root.transform, false);
            RectTransform petRect = petObject.GetComponent<RectTransform>();
            petRect.anchorMin = new Vector2(1f, 0f);
            petRect.anchorMax = new Vector2(1f, 0f);
            petRect.pivot = new Vector2(0.5f, 0.5f);
            petRect.sizeDelta = new Vector2(160f, 160f);
            petRect.anchoredPosition = new Vector2(-260f, 150f);

            // The picture sits on a child whose pivot is the feet: the body rocks about them,
            // while petRect keeps holding the true position that walking and saving rely on.
            GameObject bodyObject = new GameObject("TakamatsuPetBody", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            bodyObject.transform.SetParent(petObject.transform, false);
            RectTransform bodyRect = bodyObject.GetComponent<RectTransform>();
            bodyRect.anchorMin = new Vector2(0.5f, 0f);
            bodyRect.anchorMax = new Vector2(0.5f, 0f);
            bodyRect.pivot = new Vector2(0.5f, 0f);
            bodyRect.sizeDelta = new Vector2(160f, 160f);
            bodyRect.anchoredPosition = Vector2.zero;
            Image bodyImage = bodyObject.GetComponent<Image>();
            bodyImage.sprite = stands[(int)Facing.Down];
            bodyImage.preserveAspect = true;

            PetController controller = root.AddComponent<PetController>();
            controller.log = log;
            controller.spriteDrag = drag;
            controller.spriteTalk = talk;
            controller.spriteCheer = cheer;
            controller.spritePointFront = pointFront;
            controller.spritePointSide = pointSide;
            controller.spriteIdleLeft = idleLeft;
            controller.spriteIdleRight = idleRight;
            controller.spriteSit = sit;
            controller.spriteFall = fall;
            controller.spriteFall2 = fall2;
            controller.spriteLand = land;
            controller.spriteClimb = climb;
            controller.spriteMantle = mantle;
            controller.spriteIdleLeftBlink = idleLeftBlink;
            controller.spriteIdleRightBlink = idleRightBlink;
            controller.spriteSitBlink = sitBlink;
            controller.spriteSitB = sitB;
            controller.spriteSitBBlink = sitBBlink;
            controller.spriteClimb2 = climb2;
            controller.wakeFrames = wake;
            controller.shakeFrames = shake;
            controller.nodFrames = new[] { LoadSprite(mod, "pet_nod_down"), stands[(int)Facing.Down] };
            for (int i = 0; i < 8; i++)
            {
                controller.stands[i] = stands[i];
                controller.walks[i] = walks[i];
            }
            controller.image = bodyImage;
            controller.body = bodyRect;
            controller.rect = petRect;
            controller.canvasRect = root.transform as RectTransform;
            controller.ownerCanvas = canvas;
            controller.highlight = ItemHighlight.Create(root);
            AudioSource speaker = root.AddComponent<AudioSource>();
            speaker.playOnAwake = false;
            speaker.loop = false;
            speaker.spatialBlend = 0f;
            speaker.volume = 1f;
            VoiceRuntime.BindPet(speaker);
            controller.desktopPosition = controller.LoadDesktopPosition();
            petRect.anchoredPosition = controller.desktopPosition;
            CreateBubble(root, out controller.bubble, out controller.bubbleRect, out controller.bubbleText);
            controller.bubbleRect.anchorMin = petRect.anchorMin;
            controller.bubbleRect.anchorMax = petRect.anchorMax;
            controller.nextWanderTime = Time.unscaledTime + 3f;
            log.Log("Pet movement mode: bounded wander with normalized fallback");
            Active = controller;
            return controller;
        }

        private static Sprite LoadSprite(LoadedMod mod, string key)
        {
            if (!mod.Sprites.TryGetValue(key, out Sprite sprite) || sprite == null)
            {
                throw new InvalidOperationException($"Missing sprite: {key}");
            }
            return sprite;
        }

        private static Sprite[] LoadCycle(LoadedMod mod, string view)
        {
            Sprite[] cycle = new Sprite[WalkCycleFrames];
            for (int i = 0; i < cycle.Length; i++)
            {
                cycle[i] = LoadSprite(mod, $"walk_{view}_{i:00}");
            }
            return cycle;
        }




        // A one-off line outside the appraisal loop: wake sounds, manual-wake swears.







        // A spoken line is shown for as long as it takes to hear it; an unspoken one for a fixed beat.
        private float SpokenFor(float minimum)
        {
            float duration = VoiceRuntime.CurrentDuration;
            return duration > 0f ? Mathf.Max(minimum, duration + 0.8f) : minimum;
        }

        internal void ShowLossAndDestroy(string message)
        {
            if (closing)
            {
                return;
            }
            closing = true;
            closeWait = 4f;
            dragging = false;
            image.sprite = spriteTalk;
            body.localRotation = Quaternion.identity;
            body.localScale = Vector3.one;
            body.anchoredPosition = Vector2.zero;
            boundNest = null;
            reportActive = false;
            report = null;
            target = null;
            highlight.Hide();
            SetBubbleText(message);
            bubble.SetActive(true);
            gameObject.SetActive(true);
        }

        private void UpdateClosing()
        {
            closeWait -= Time.unscaledDeltaTime;
            VoiceRuntime.Update(Time.unscaledDeltaTime, false);
            if (closeWait <= 0f)
            {
                UnityEngine.Object.Destroy(gameObject);
            }
        }







        // The entry line, plus a price suggestion when the game has a correct value for the goods.





        private void Update()
        {
            if (closing)
            {
                UpdateClosing();
                return;
            }
            if (PlayerStore.Instance == null || EmporiumEntry.Instance == null)
            {
                gameObject.SetActive(false);
                return;
            }
            if (!NestService.IsOwnedAndAlive(boundNest)
                || !boundNest.IsTag(NestItemContent.EnabledTag)
                || !NestService.IsNestAvailableInStore(boundNest))
            {
                ModEntry.RefreshPet();
                return;
            }

            if (passiveBubbleUntil > 0f && Time.unscaledTime >= passiveBubbleUntil)
            {
                passiveBubbleUntil = 0f;
                bubble.SetActive(false);
            }
            float deltaTime = Time.unscaledDeltaTime;
            HandleDesktopInput();
            if (!dragging && Time.unscaledTime >= nextCustomerCheck)
            {
                nextCustomerCheck = Time.unscaledTime + 0.35f;
                CheckCustomerArrival();
            }
            if (reportActive && !dragging)
            {
                if (groupEnd >= 0)
                {
                    // One bubble for the whole genuine run: walk to and mark each item in turn.
                    groupStep -= deltaTime;
                    if (groupStep <= 0f)
                    {
                        groupCursor++;
                        if (groupCursor > groupEnd)
                        {
                            reportIndex = groupEnd;
                            groupEnd = -1;
                            AdvanceReport();
                        }
                        else
                        {
                            AppraisalEntry next = report.Entries[groupCursor];
                            target = FindTarget(next.Item);
                            highlight.Show(next.Item);
                            PrepareStandingSpot();
                            groupStep = GroupDwell;
                        }
                    }
                }
                else if (HasTarget() && !inPlace && travelTime < MaxTravelTime)
                {
                    // A line is held from the moment the pet has taken its place, not while it walks;
                    // the walk itself never holds it for longer than MaxTravelTime.
                    travelTime += deltaTime;
                }
                else if (!(manualHold && reportKind == ReportKind.Manual))
                {
                    reportWait -= deltaTime;
                    if (reportWait <= 0f)
                    {
                        AdvanceReport();
                    }
                }
            }
            VoiceRuntime.Update(deltaTime, dragging);

            bool pointing = HasTarget() && !dragging;
            Vector2 before = rect.anchoredPosition;
            Vector2 destination = before;
            float speed = 0f;
            if (!dragging)
            {
                if (reportActive)
                {
                    wandering = false;
                    speed = WorkSpeed;
                    if (pointing && TryGetStandingSpot(out Vector2 spot))
                    {
                        destination = spot;
                    }
                    rect.anchoredPosition = Vector2.MoveTowards(before, destination, speed * deltaTime);
                }
                else if (Traveling)
                {
                    UpdateTravel(deltaTime);
                    speed = travel == TravelMode.Falling ? 0f
                        : travel == TravelMode.Climbing ? ClimbSpeed : FloorSpeed;
                }
                else
                {
                    UpdateWander();
                    destination = wandering ? wanderDestination : desktopPosition;
                    speed = WanderSpeed;
                    rect.anchoredPosition = Vector2.MoveTowards(before, destination, speed * deltaTime);
                }
            }
            Vector2 movement = rect.anchoredPosition - before;
            bool walking = !dragging && movement.sqrMagnitude > 0.01f;
            inPlace = pointing && Vector2.Distance(rect.anchoredPosition, destination) < 1f;
            if (walking)
            {
                facing = Sector(movement);
                lastWalkFrame = (int)walkCyclePos % walks[(int)facing].Length;
                wasWalking = true;
            }
            else
            {
                if (wasWalking)
                {
                    wasWalking = false;
                    stopTailUntil = Time.unscaledTime + 0.12f;
                    tailSector = (int)facing;
                    tailFrame = lastWalkFrame;
                }
                if (pointing)
                {
                    FaceItem();                            // look at whatever is being talked about
                }
            }
            if (pointing)
            {
                PlaceHighlight();
            }
            bool busy = pointing || interactionUntil > Time.unscaledTime || reportActive
                || passiveBubbleUntil > Time.unscaledTime;
            if (walking || dragging || busy || Traveling) idleSeconds = 0f;
            else idleSeconds += deltaTime;
            if (idleSeconds >= 3f && idleSeconds < 3f + deltaTime) sitVariant = wanderRandom.Next(2);
            string nextAnimation = dragging
                ? "drag"
                : pointing
                    ? "point"
                    : busy
                        ? "interact"
                        : walking ? "move" : "idle";
            if (animationName != nextAnimation)
            {
                animationName = nextAnimation;
            }
            UpdateSprite(walking, !dragging && !walking && busy && !pointing, pointing);
            UpdateWalk(walking, speed, deltaTime);

            Vector2 bubblePosition = rect.anchoredPosition + new Vector2(0f, 92f);
            float width = Mathf.Max(1f, canvasRect.rect.width);
            float height = Mathf.Max(1f, canvasRect.rect.height);
            float bubbleHalfWidth = bubbleRect.rect.width * 0.5f;
            bubblePosition.x = Mathf.Clamp(bubblePosition.x, -width + bubbleHalfWidth + 20f, -bubbleHalfWidth - 20f);
            bubblePosition.y = Mathf.Clamp(bubblePosition.y, 100f, height - bubbleRect.rect.height - 20f);
            bubbleRect.anchoredPosition = bubblePosition;
        }



        // Eight directions, each with its own standing picture and its own walk cycle cut from
        // the holopix video; the down-right cycle is pre-mirrored at build time, so no runtime flip.

        // The waddle: steps follow the distance travelled, so a slow roam rocks slowly and a hurry rocks fast.
        // Seen from the front the weight shifts from foot to foot, so the body both leans and slides a little;
        // seen from the side that shift points at the viewer and only shows as a small bob.
        // The cycle carries all of the motion (weight shift, step, bob), so the body itself is
        // never rotated or shifted here; only the mirror and a resting breath are applied.












        private float CanvasWidth => canvasRect != null && canvasRect.rect.width > 100f ? canvasRect.rect.width : 1920f;
        private float CanvasHeight => canvasRect != null && canvasRect.rect.height > 100f ? canvasRect.rect.height : 1080f;











        // The pet canvas's own space has its origin at the centre; rect.anchoredPosition is measured
        // from the bottom-right corner instead, so the two half sizes bridge them.

        // A rect of the game's UI, expressed in the pet canvas's space. Empty if it cannot be read.

        // Called when a new item becomes the target: note which side the pet is on and what else is
        // lying on the counter, so the standing spot can be chosen without covering other goods.


        // Where to stand to present the item: beside it on the side the pet came from, then the other
        // side, then in front of it, then behind it. A spot that would run off the screen or cover
        // another piece of goods loses to a later one.

        // How much of the counter's other goods the pet's body would lie on if it stood at candidate.

        // Once standing, turn to the item: the picture shown is the one of the eight that looks its way.



        private void OnDestroy()
        {
            if (Active != this)
            {
                return;      // a newer pet already owns the static voice source
            }
            Active = null;
            VoiceRuntime.Stop();
            VoiceRuntime.BindPet(null);
        }
    }
}
