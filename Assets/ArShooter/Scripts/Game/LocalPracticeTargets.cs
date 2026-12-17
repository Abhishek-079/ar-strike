using System.Collections.Generic;
using ArShooter.Combat;
using ArShooter.Core;
using UnityEngine;

namespace ArShooter.Game
{
    /// <summary>
    /// Practice mode: every person the camera sees becomes an opponent with health.
    /// They can't shoot back, but it exercises detection, hit tests, damage, FX and rounds.
    /// The online version replaces this with a sink that sends hits to the server.
    /// </summary>
    public class LocalPracticeTargets : MonoBehaviour, IHitSink
    {
        public MatchManager match;
        public int maxHealth = 100;

        readonly Dictionary<int, int> health = new Dictionary<int, int>();
        readonly HashSet<int> eliminated = new HashSet<int>();

        public bool CanShoot => match == null || match.IsLive;

        public int GetHealth(int trackId) => health.TryGetValue(trackId, out var hp) ? hp : maxHealth;
        public bool IsEliminated(int trackId) => eliminated.Contains(trackId);

        public void ResetAll()
        {
            health.Clear();
            eliminated.Clear();
        }

        public void ApplyHit(ShotResult shot)
        {
            if (eliminated.Contains(shot.trackId)) return;
            int hp = GetHealth(shot.trackId) - shot.damage;
            health[shot.trackId] = Mathf.Max(0, hp);
            match?.OnLocalDamage(shot.damage);

            if (hp <= 0)
            {
                eliminated.Add(shot.trackId);
                string name = "Opponent #" + shot.trackId;
                GameEvents.RaiseTargetEliminated(name);
                match?.OnLocalElimination(name);
            }
        }
    }
}
