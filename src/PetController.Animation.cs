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

        private void UpdateSprite(bool walking, bool talking, bool pointing)
        {
            Sprite next;
            if (cheerUntil > Time.unscaledTime && !dragging)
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
                next = walking ? cycle[(int)walkCyclePos % cycle.Length] : stands[sector];
            }
            if (image.sprite != next)
            {
                image.sprite = next;
            }
        }

    }
}
