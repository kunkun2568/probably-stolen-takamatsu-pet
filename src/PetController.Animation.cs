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
        internal void Cheer()
        {
            cheerUntil = Time.unscaledTime + 1.6f;
        }

        private void PlayAction(Sprite[] frames, float frameTime)
        {
            if (frames == null || frames.Length == 0)
            {
                return;
            }
            actionFrames = frames;
            actionStarted = Time.unscaledTime;
            actionFrameTime = Mathf.Max(0.05f, frameTime);
            actionDuration = actionFrameTime * frames.Length;
        }

        internal void PlayNodAction()
        {
            PlayAction(nodFrames, 0.22f);
        }

        internal void PlayShakeAction()
        {
            PlayAction(shakeFrames, 0.22f);
        }

        internal void PlayWakeAction()
        {
            PlayAction(wakeFrames, 0.5f);
        }

        private static Sprite BlinkOr(Sprite open, Sprite blink)
        {
            return Mathf.Repeat(Time.unscaledTime, 3.6f) > 3.42f ? blink : open;
        }

        private void UpdateSprite(bool walking, bool talking, bool pointing)
        {
            Sprite next;
            if (IsFalling && !dragging)
            {
                next = ((int)(Time.unscaledTime * 7f) & 1) == 0 ? spriteFall : spriteFall2;
            }
            else if (travel == TravelMode.Climbing)
            {
                next = ((int)(Time.unscaledTime * 5f) & 1) == 0 ? spriteClimb : spriteClimb2;
            }
            else if (travel == TravelMode.ToDeskInterior)
            {
                next = spriteMantle;
            }
            else if (!dragging && Time.unscaledTime < landSquashUntil)
            {
                next = spriteLand;
            }
            else if (cheerUntil > Time.unscaledTime && !dragging)
            {
                next = spriteCheer;
            }
            else if (dragging)
            {
                next = spriteDrag;
            }
            else if (actionFrames != null && Time.unscaledTime < actionStarted + actionDuration)
            {
                int frame = Mathf.FloorToInt((Time.unscaledTime - actionStarted) / actionFrameTime);
                next = actionFrames[Mathf.Clamp(frame, 0, actionFrames.Length - 1)];
            }
            else if (talking)
            {
                next = spriteTalk;
            }
            else if (pointing && !walking)
            {
                next = facing == Facing.Left ? spritePointSide : spritePointFront;
            }
            else
            {
                int sector = (int)facing;
                Sprite[] cycle = walks[sector];
                if (walking)
                {
                    next = cycle[(int)walkCyclePos % cycle.Length];
                }
                else if (Time.unscaledTime < stopTailUntil)
                {
                    // The very frame that ended the walk is the first frame of the idle.
                    next = walks[tailSector][tailFrame];
                }
                else if (idleSeconds >= 3f)
                {
                    next = sitVariant == 0 ? BlinkOr(spriteSit, spriteSitBlink) : BlinkOr(spriteSitB, spriteSitBBlink);
                }
                else if (sector == (int)Facing.Left)
                {
                    next = BlinkOr(spriteIdleLeft, spriteIdleLeftBlink);
                }
                else if (sector == (int)Facing.Right)
                {
                    next = BlinkOr(spriteIdleRight, spriteIdleRightBlink);
                }
                else
                {
                    next = stands[(int)Facing.Down];
                }
            }
            if (image.sprite != next)
            {
                image.sprite = next;
            }
        }

    }
}
