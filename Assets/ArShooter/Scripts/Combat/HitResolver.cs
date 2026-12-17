using ArShooter.Detection;
using UnityEngine;

namespace ArShooter.Combat
{
    /// <summary>
    /// Decides whether a shot at a screen point lands on a detected person.
    /// The top part of the box counts as the head. A small aim-assist margin makes
    /// shooting on a phone feel fair, since the box lags the real body by a frame or two.
    /// </summary>
    public class HitResolver : MonoBehaviour
    {
        public PersonDetector detector;
        [Tooltip("Extra margin around each box, as a fraction of its width.")]
        [Range(0f, 0.3f)] public float aimAssist = 0.08f;
        [Tooltip("Top fraction of the box treated as the head.")]
        [Range(0.05f, 0.35f)] public float headFraction = 0.18f;
        [Tooltip("Only the middle of the box counts horizontally for the head (shoulders are not head).")]
        [Range(0.2f, 1f)] public float headWidthFraction = 0.45f;

        public bool TryHit(Vector2 screenPoint, out int trackId, out bool headshot)
        {
            trackId = -1;
            headshot = false;
            if (detector == null) return false;

            // Prefer the biggest box under the crosshair: that is usually the closest person.
            float bestArea = -1f;
            foreach (var d in detector.Detections)
            {
                Rect r = d.screenRect;
                float m = r.width * aimAssist;
                Rect padded = new Rect(r.x - m, r.y - m, r.width + 2 * m, r.height + 2 * m);
                if (!padded.Contains(screenPoint)) continue;

                float area = r.width * r.height;
                if (area <= bestArea) continue;
                bestArea = area;
                trackId = d.trackId;

                float headBottom = r.yMax - r.height * headFraction;
                float headHalfW = r.width * headWidthFraction * 0.5f;
                headshot = screenPoint.y >= headBottom && Mathf.Abs(screenPoint.x - r.center.x) <= headHalfW;
            }
            return trackId >= 0;
        }

        /// <summary>True if the crosshair currently sits on anyone (used to turn the crosshair red).</summary>
        public bool IsOnTarget(Vector2 screenPoint) => TryHit(screenPoint, out _, out _);
    }
}
