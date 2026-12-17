using System.Collections.Generic;
using System.Linq;

namespace ArShooter.Game
{
    /// <summary>
    /// Pure scoring rules, no Unity dependencies, so the same file can run on the game server
    /// that will later decide who gets the pot.
    ///
    /// Match winner = most round wins. Ties break on total eliminations, then total damage.
    /// If players are still level after that, the match is a draw (stakes refunded later).
    /// </summary>
    public class Scoreboard
    {
        public class PlayerStats
        {
            public string id;
            public string displayName;
            public int roundWins;
            public int eliminations;
            public int damage;
            public int roundEliminations;
            public int roundDamage;
        }

        public const int DefaultRounds = 5;
        public const float HouseFee = 0.05f;

        readonly Dictionary<string, PlayerStats> players = new Dictionary<string, PlayerStats>();
        public IEnumerable<PlayerStats> Players => players.Values;

        public void AddPlayer(string id, string displayName)
        {
            if (!players.ContainsKey(id)) players[id] = new PlayerStats { id = id, displayName = displayName };
        }

        public PlayerStats Get(string id) => players.TryGetValue(id, out var p) ? p : null;

        public void RecordDamage(string attackerId, int amount)
        {
            if (players.TryGetValue(attackerId, out var p)) { p.damage += amount; p.roundDamage += amount; }
        }

        public void RecordElimination(string attackerId)
        {
            if (players.TryGetValue(attackerId, out var p)) { p.eliminations++; p.roundEliminations++; }
        }

        public void StartRound()
        {
            foreach (var p in players.Values) { p.roundEliminations = 0; p.roundDamage = 0; }
        }

        /// <summary>Round winner = most eliminations this round, then most damage this round.</summary>
        public PlayerStats EndRound(string forcedWinnerId = null)
        {
            PlayerStats winner = forcedWinnerId != null ? Get(forcedWinnerId) : players.Values
                .OrderByDescending(p => p.roundEliminations)
                .ThenByDescending(p => p.roundDamage)
                .FirstOrDefault();
            if (winner != null) winner.roundWins++;
            return winner;
        }

        /// <summary>Returns the winner, or null for a draw.</summary>
        public PlayerStats MatchWinner()
        {
            var ordered = players.Values
                .OrderByDescending(p => p.roundWins)
                .ThenByDescending(p => p.eliminations)
                .ThenByDescending(p => p.damage)
                .ToList();
            if (ordered.Count == 0) return null;
            if (ordered.Count > 1 &&
                ordered[0].roundWins == ordered[1].roundWins &&
                ordered[0].eliminations == ordered[1].eliminations &&
                ordered[0].damage == ordered[1].damage) return null;
            return ordered[0];
        }

        /// <summary>Payout preview: winner takes the pot minus the 5% house fee.</summary>
        public static (decimal pot, decimal winnerPayout, decimal houseCut) Payout(decimal stakePerPlayer, int playerCount)
        {
            decimal pot = stakePerPlayer * playerCount;
            decimal house = decimal.Round(pot * (decimal)HouseFee, 7); // Stellar assets use 7 decimals
            return (pot, pot - house, house);
        }
    }
}
