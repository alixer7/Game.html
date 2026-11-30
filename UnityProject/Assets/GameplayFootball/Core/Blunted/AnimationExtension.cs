// Port of blunted2/src/utils/animationextensions/{animationextension.hpp, footballanimationextension.{hpp,cpp}}
// Original: written by bastiaan konings schuiling 2008 - 2014, public domain.
//
// The "football" extension stores, per touch frame, where the ball is (relative to the player) when
// the animation touches it. This is THE data that keeps kicks/passes/traps in sync with the ball:
// Humanoid::Process fires the ball exactly when frameNum == touchFrame.

using System.Collections.Generic;
using GameplayFootball.Utils;

namespace GameplayFootball.Blunted
{
    public abstract class AnimationExtension
    {
        protected Animation parent;

        protected AnimationExtension(Animation parent) { this.parent = parent; }

        public abstract void Shift(int fromFrame, int offset);
        public abstract void Rotate2D(float angle);
        public abstract void Mirror();
        public abstract bool GetKeyFrame(int frame, out Quaternion orientation, out Vector3 position, out float power);
        public abstract void SetKeyFrame(int frame, Quaternion orientation, Vector3 position, float power = 1.0f);
        public abstract void DeleteKeyFrame(int frame);
        public abstract void Load(List<string> tokenizedLine);
    }

    public struct FootballKeyFrame
    {
        public Quaternion orientation;
        public Vector3 position;
        public float power;
    }

    public sealed class FootballAnimationExtension : AnimationExtension
    {
        SortedIntMap<FootballKeyFrame> animation = new SortedIntMap<FootballKeyFrame>();

        public FootballAnimationExtension(Animation parent) : base(parent) { }

        /// <summary>todo (original): offset does not yet work</summary>
        public override void Shift(int fromFrame, int offset)
        {
            var newAnimation = new SortedIntMap<FootballKeyFrame>();

            if (offset == 1)
            {
                for (int i = 0; i < animation.Count; i++)
                {
                    FootballKeyFrame keyFrame = animation.ValueAt(i);
                    int frameNum = animation.KeyAt(i);
                    if (animation.KeyAt(i) >= fromFrame) frameNum++; // shift
                    newAnimation.Insert(frameNum, keyFrame);
                }
            }

            if (offset == -1)
            {
                for (int i = 0; i < animation.Count; i++)
                {
                    FootballKeyFrame keyFrame = animation.ValueAt(i);
                    int frameNum = animation.KeyAt(i);
                    if (animation.KeyAt(i) != fromFrame)
                    {
                        if (animation.KeyAt(i) > fromFrame)
                        {
                            frameNum--; // shift
                        }
                        newAnimation.Insert(frameNum, keyFrame);
                    }
                }
            }

            animation = newAnimation;
        }

        public override void Rotate2D(float angle)
        {
            for (int i = 0; i < animation.Count; i++)
            {
                animation.ValueAt(i).position.Rotate2D(angle);
            }
            //ballDirection.Rotate2D(angle);
        }

        public override void Mirror()
        {
            for (int i = 0; i < animation.Count; i++)
            {
                ref FootballKeyFrame kf = ref animation.ValueAt(i);
                kf.position.x = -kf.position.x;
            }
        }

        public override bool GetKeyFrame(int frame, out Quaternion orientation, out Vector3 position, out float power)
        {
            orientation = Quaternion.Identity; // (C++ leaves the out parameters untouched when not found)
            position = new Vector3();
            power = 0;
            int i = animation.IndexOf(frame);
            if (i >= 0)
            {
                position = animation.ValueAt(i).position;
                power = animation.ValueAt(i).power;
                return true;
            }
            return false;
        }

        public override void SetKeyFrame(int frame, Quaternion orientation, Vector3 position, float power = 1.0f)
        {
            int i = animation.IndexOf(frame);
            if (i < 0)
            {
                // keyframe does not exist yet
                FootballKeyFrame keyFrame;
                keyFrame.orientation = orientation;
                keyFrame.position = position;
                keyFrame.power = power;
                animation.Insert(frame, keyFrame);
            }
            else
            {
                // already there
                ref FootballKeyFrame kf = ref animation.ValueAt(i);
                kf.orientation = orientation;
                kf.position = position;
                kf.power = power;
            }
        }

        public override void DeleteKeyFrame(int frame)
        {
            animation.Remove(frame);
        }

        public override void Load(List<string> tokenizedLine)
        {
            animation.Clear();
            int key = 2;
            while (key < tokenizedLine.Count)
            {
                int frame = StringUtils.atoi(tokenizedLine[key]);
                Vector3 position = new Vector3();
                position.x = (float)StringUtils.atof(tokenizedLine[key + 1]);
                position.y = (float)StringUtils.atof(tokenizedLine[key + 2]);
                position.z = (float)StringUtils.atof(tokenizedLine[key + 3]);
                Quaternion orientation = Quaternion.Identity;
                SetKeyFrame(frame, orientation, position, 0);
                key += 4;
            }
        }

        public bool GetFirstTouch(out Vector3 position, out int frame)
        {
            if (animation.Count > 0)
            {
                position = animation.ValueAt(0).position;
                frame = animation.KeyAt(0);
                return true;
            }
            position = new Vector3();
            frame = 0;
            return false;
        }

        public int GetTouchCount()
        {
            return animation.Count;
        }

        public bool GetTouch(int num, out Vector3 position, out int frame)
        {
            if (num >= 0 && animation.Count > num)
            {
                position = animation.ValueAt(num).position;
                frame = animation.KeyAt(num);
                return true;
            }
            position = new Vector3();
            frame = 0;
            return false;
        }

        public bool GetTouchPos(int frame, out Vector3 position)
        {
            int i = animation.IndexOf(frame);
            if (i >= 0)
            {
                position = animation.ValueAt(i).position;
                return true;
            }
            position = new Vector3();
            return false;
        }
    }
}
