using System;
using System.Collections;
using ArShooter.Combat;
using ArShooter.Core;
using UnityEngine;

namespace ArShooter.Game
{
    public enum MatchState { Lobby, Countdown, Live, RoundOver, MatchOver }

    /// <summary>
    /// Runs a 5-round match. In practice mode it is you against "the field" (people in view):
    /// you win a round by eliminating enough of them before the timer runs out.
    /// Online, the server will own this state machine and clients will mirror it.
    /// </summary>
    public class MatchManager : MonoBehaviour
    {
        public const string LocalId = "you";
        public const string FieldId = "field";

        public int rounds = Scoreboard.DefaultRounds;
        public float roundSeconds = 60f;
        public float countdownSeconds = 3f;
        public float intermissionSeconds = 4f;
        public int eliminationsToWinRound = 1;

        public WeaponController weapon;
        public LocalPracticeTargets targets;

        public MatchState State { get; private set; } = MatchState.Lobby;
        public int CurrentRound { get; private set; }
        public float TimeLeft { get; private set; }
        public Scoreboard Board { get; private set; }
        public bool IsLive => State == MatchState.Live;
        public string LastResult { get; private set; } = "";

        public event Action<MatchState> StateChanged;

        Coroutine loop;

        public void StartPracticeMatch()
        {
            if (loop != null) StopCoroutine(loop);
            Board = new Scoreboard();
            Board.AddPlayer(LocalId, "You");
            Board.AddPlayer(FieldId, "Opponents");
            CurrentRound = 0;
            GameEvents.RaiseLocalHealthChanged(100, 100);
            loop = StartCoroutine(MatchLoop());
        }

        public void OnLocalDamage(int amount)
        {
            if (IsLive) Board.RecordDamage(LocalId, amount);
        }

        public void OnLocalElimination(string victim)
        {
            if (!IsLive) return;
            Board.RecordElimination(LocalId);
            if (Board.Get(LocalId).roundEliminations >= eliminationsToWinRound) TimeLeft = 0f; // ends the round now
        }

        IEnumerator MatchLoop()
        {
            for (CurrentRound = 1; CurrentRound <= rounds; CurrentRound++)
            {
                targets?.ResetAll();
                weapon?.RefillAll();
                Board.StartRound();

                SetState(MatchState.Countdown);
                for (int i = Mathf.CeilToInt(countdownSeconds); i > 0; i--)
                {
                    GameEvents.RaiseBanner(i == Mathf.CeilToInt(countdownSeconds) ? $"ROUND {CurrentRound}\n{i}" : i.ToString());
                    yield return new WaitForSeconds(1f);
                }
                GameEvents.RaiseBanner("FIGHT!");

                SetState(MatchState.Live);
                TimeLeft = roundSeconds;
                while (TimeLeft > 0f)
                {
                    TimeLeft -= Time.deltaTime;
                    yield return null;
                }
                TimeLeft = 0f;
                weapon?.SetTrigger(false);

                bool youWon = Board.Get(LocalId).roundEliminations >= eliminationsToWinRound;
                Board.EndRound(youWon ? LocalId : FieldId);
                SetState(MatchState.RoundOver);
                GameEvents.RaiseBanner(youWon ? "ROUND WON" : "ROUND LOST");
                yield return new WaitForSeconds(intermissionSeconds);
            }

            var winner = Board.MatchWinner();
            LastResult = winner == null ? "DRAW" : winner.id == LocalId ? "VICTORY" : "DEFEAT";
            SetState(MatchState.MatchOver);
            GameEvents.RaiseBanner(LastResult);
            loop = null;
        }

        void SetState(MatchState s)
        {
            State = s;
            StateChanged?.Invoke(s);
        }
    }
}
