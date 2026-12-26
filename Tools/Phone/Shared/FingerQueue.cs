using System.Collections.Generic;
using Overcrest.Core;

namespace Overcrest.Phone
{
    /// <summary>
    /// Turns the events of a touch screen into the state of every finger, once per frame. The game sees every finger come and
    /// go, even if both happen within one frame: what follows a press or a release of the same finger waits for the next frame.
    /// </summary>
    public sealed class FingerQueue
    {
        private struct Event { public int Id; public float X, Y; public TouchPhase Phase; }

        private readonly List<Event> _events = new List<Event>(), _taken = new List<Event>();

        /// <summary>Any thread: a finger has come, moved or gone. The origin is the upper left corner of the display.</summary>
        public void Add(int id, float x, float y, TouchPhase phase)
        {
            lock (_events) _events.Add(new Event { Id = id, X = x, Y = y, Phase = phase });
        }

        /// <summary>Brings the fingers up to date for the coming frame. The game counts from the lower left corner.</summary>
        public void Take(List<Finger> fingers, float height)
        {
            for (int i = fingers.Count - 1; i >= 0; i--)
            {
                Finger f = fingers[i];
                if (f.Phase == TouchPhase.Ended) { fingers.RemoveAt(i); continue; }
                f.Phase = TouchPhase.Held;
                fingers[i] = f;
            }

            _taken.Clear();
            lock (_events)
            {
                int kept = 0;
                for (int i = 0; i < _events.Count; i++)
                {
                    Event e = _events[i];
                    if (Waits(e, kept)) _events[kept++] = e;
                    else _taken.Add(e);
                }
                _events.RemoveRange(kept, _events.Count - kept);
            }

            for (int i = 0; i < _taken.Count; i++)
            {
                Event e = _taken[i];
                int at = -1;
                for (int k = 0; k < fingers.Count; k++) if (fingers[k].Id == e.Id) at = k;
                if (at < 0 && e.Phase != TouchPhase.Began) continue;
                var f = new Finger { Id = e.Id, X = e.X, Y = height - e.Y, Phase = e.Phase };
                if (at < 0) { fingers.Add(f); continue; }
                if (e.Phase == TouchPhase.Held) f.Phase = fingers[at].Phase;
                fingers[at] = f;
            }
        }

        private bool Waits(in Event e, int kept)
        {
            for (int i = 0; i < kept; i++) if (_events[i].Id == e.Id) return true;
            if (e.Phase == TouchPhase.Held) return false;
            TouchPhase before = e.Phase == TouchPhase.Ended ? TouchPhase.Began : TouchPhase.Ended;
            for (int i = 0; i < _taken.Count; i++) if (_taken[i].Id == e.Id && _taken[i].Phase == before) return true;
            return false;
        }
    }
}
