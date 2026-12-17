using System.Collections.Generic;
using UnityEngine;

namespace ArShooter.Detection
{
    /// <summary>
    /// Gives detections stable ids across frames (greedy IoU match) and smooths the boxes so the
    /// overlay and hit test stay steady at 60 fps while the model only runs ~15-20 times a second.
    /// </summary>
    public class PersonTracker
    {
        class Track
        {
            public int id;
            public Rect target;
            public Rect current;
            public float score;
            public float lastSeen;
        }

        public float matchIou = 0.25f;
        public float lostAfterSeconds = 0.4f;
        public float smoothing = 18f; // higher = snappier

        readonly List<Track> tracks = new List<Track>();
        readonly List<PersonDetection> smoothed = new List<PersonDetection>();
        int nextId = 1;
        float clock;

        public IReadOnlyList<PersonDetection> Smoothed => smoothed;

        public void Update(List<(Rect rect, float score)> detections)
        {
            var used = new bool[tracks.Count];
            foreach (var (rect, score) in detections)
            {
                int best = -1;
                float bestIou = matchIou;
                for (int i = 0; i < tracks.Count; i++)
                {
                    if (used[i]) continue;
                    float iou = Iou(rect, tracks[i].target);
                    if (iou > bestIou) { bestIou = iou; best = i; }
                }

                if (best >= 0)
                {
                    used[best] = true;
                    tracks[best].target = rect;
                    tracks[best].score = score;
                    tracks[best].lastSeen = clock;
                }
                else
                {
                    tracks.Add(new Track { id = nextId++, target = rect, current = rect, score = score, lastSeen = clock });
                }
            }
        }

        public void Tick(float dt)
        {
            clock += dt;
            tracks.RemoveAll(t => clock - t.lastSeen > lostAfterSeconds);

            float k = 1f - Mathf.Exp(-smoothing * dt);
            smoothed.Clear();
            foreach (var t in tracks)
            {
                t.current = new Rect(
                    Vector2.Lerp(t.current.position, t.target.position, k),
                    Vector2.Lerp(t.current.size, t.target.size, k));
                smoothed.Add(new PersonDetection { trackId = t.id, screenRect = t.current, score = t.score });
            }
        }

        static float Iou(Rect a, Rect b)
        {
            float ix = Mathf.Max(0, Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin));
            float iy = Mathf.Max(0, Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin));
            float inter = ix * iy;
            float union = a.width * a.height + b.width * b.height - inter;
            return union <= 0 ? 0 : inter / union;
        }
    }
}
