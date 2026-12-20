using System;
using System.Collections;
using RecallLab.Engine;
using UnityEngine;

namespace RecallLab.Presentation
{
    public interface IHud
    {
        void Banner(string text, float seconds);
        void Win(long win);
        void Balance(long balance);
        void FreeSpins(int number, int left, int multiplier);   // number 0 = base game
        void Hold(int respinsLeft);                              // -1 = not in hold-and-spin
    }

    /// <summary>
    /// Plays a round's events through the reels and HUD. Live play runs it straight through; recall runs the
    /// very same code with pause, step, speed and seek, which is why a replay can't differ from what was shown.
    /// </summary>
    public sealed class RoundPlayer
    {
        readonly ReelsView _reels;
        readonly IHud _hud;

        public Round Round { get; private set; }
        public int Cursor { get; private set; }                 // index of the next event to show
        public bool Paused;
        public bool Busy { get; private set; }
        public event Action<int> EventShown;                    // index of the event just shown
        public event Action Finished;

        int _steps;
        long _win;
        Sym[][] _strips = GameDef.BaseStrips;
        int _freeNo, _freeLeft;
        bool _afterCascade;

        public RoundPlayer(ReelsView reels, IHud hud) { _reels = reels; _hud = hud; }

        public float Speed { get => _reels.Speed; set => _reels.Speed = value; }

        public void Load(Round round)
        {
            Round = round;
            Cursor = 0;
            _steps = 0;
            _afterCascade = false;
        }

        public void Step() { _steps++; }

        /// <summary>
        /// Call after stopping the coroutine running <see cref="Play"/>. Unity does not run the rest of a
        /// stopped coroutine, so without this Busy would stay true and live play would refuse to spin.
        /// </summary>
        public void Cancel()
        {
            Busy = false;
            Paused = false;
            _steps = 0;
        }

        /// <summary>Show events from the cursor to the end, honouring pause and single steps.</summary>
        public IEnumerator Play()
        {
            Busy = true;
            while (Round != null && Cursor < Round.Events.Count)
            {
                while (Paused && _steps == 0) yield return null;
                if (_steps > 0) _steps--;
                int i = Cursor;
                yield return Show(i);
                Cursor = i + 1;
                EventShown?.Invoke(i);
            }
            Busy = false;
            Finished?.Invoke();
        }

        /// <summary>Jump to just before event <paramref name="target"/>: replay everything before it with no animation.</summary>
        public void Seek(int target)
        {
            target = Mathf.Clamp(target, 0, Round.Events.Count);
            _reels.Instant = true;
            try
            {
                for (int i = 0; i < target; i++) RunNow(Show(i));
            }
            finally { _reels.Instant = false; }
            Cursor = target;
            EventShown?.Invoke(target - 1);
        }

        static void RunNow(IEnumerator e)
        {
            int guard = 0;
            while (e.MoveNext() && guard++ < 10000)
                if (e.Current is IEnumerator inner) RunNow(inner);
        }

        IEnumerator Wait(float seconds)
        {
            if (_reels.Instant) yield break;
            float t = 0;
            while (t < seconds) { t += Time.deltaTime * Speed; yield return null; }
        }

        Ev Next(int i) => i + 1 < Round.Events.Count ? Round.Events[i + 1] : null;

        IEnumerator Show(int i)
        {
            var e = Round.Events[i];
            bool instant = _reels.Instant;
            switch (e.Kind)
            {
                case EvKind.RoundStart:
                    _win = 0; _freeNo = 0; _freeLeft = 0;
                    _strips = GameDef.BaseStrips;
                    _hud.Win(0);
                    _hud.Balance(e.B - e.A);
                    _hud.FreeSpins(0, 0, 1);
                    _hud.Hold(-1);
                    _reels.DimExceptCoins(false);
                    break;

                case EvKind.SpinStart:
                    _strips = e.A == 1 ? GameDef.FreeStrips : GameDef.BaseStrips;
                    _freeNo = (int)e.B; _freeLeft = (int)e.C;
                    _hud.FreeSpins(_freeNo, _freeLeft, 1);
                    if (e.A == 1) yield return Wait(0.25f);
                    break;

                case EvKind.Stops:
                    yield return _reels.Spin(e.Data, _strips);
                    break;

                case EvKind.Grid:
                    if (!_afterCascade) _reels.SetGrid(e.Data);   // after a cascade the reels already show it
                    _afterCascade = false;
                    break;

                case EvKind.WildExpand:
                    yield return _reels.ExpandWild((int)e.A);
                    break;

                case EvKind.LineWin:
                    _reels.ShowLine((int)e.A, (int)e.C);
                    _win += e.D;
                    _hud.Win(_win);
                    if (Next(i)?.Kind != EvKind.LineWin) yield return _reels.PulseWins(0.9f);
                    break;

                case EvKind.ScatterWin:
                    _win += e.D;
                    _hud.Win(_win);
                    if (!instant) _hud.Banner($"{e.A} BONUS SYMBOLS  +{e.D}", 1.2f);
                    yield return Wait(0.8f);
                    break;

                case EvKind.Multiplier:
                    _hud.FreeSpins(_freeNo, _freeLeft, (int)e.A);
                    if (!instant) _hud.Banner($"MULTIPLIER x{e.A}", 0.9f);
                    break;

                case EvKind.Cascade:
                    var next = Next(i);
                    yield return _reels.Cascade(e.Data, next != null && next.Kind == EvKind.Grid ? next.Data : null);
                    _afterCascade = true;
                    break;

                case EvKind.SpinEnd:
                    yield return Wait(e.D > 0 ? 0.35f : 0.15f);
                    break;

                case EvKind.FreeSpinsAwarded:
                    if (!instant) _hud.Banner(e.B == 1 ? $"+{e.A} FREE SPINS" : $"{e.A} FREE SPINS", 1.6f);
                    yield return Wait(1.3f);
                    break;

                case EvKind.HoldStart:
                    _reels.DimExceptCoins(true);
                    for (int k = 0; k + 1 < e.Data.Length; k += 2) _reels.SetCoinValue(e.Data[k], e.Data[k + 1]);
                    _hud.Hold(GameDef.HoldSpinRespins);
                    if (!instant) _hud.Banner("HOLD & SPIN", 1.6f);
                    yield return Wait(1.3f);
                    break;

                case EvKind.HoldRespin:
                    yield return Wait(0.45f);
                    for (int k = 0; k + 1 < e.Data.Length; k += 2)
                    {
                        _reels.PutCoin(e.Data[k], e.Data[k + 1]);
                        yield return _reels.PopCell(e.Data[k]);
                    }
                    _hud.Hold((int)e.A);
                    break;

                case EvKind.HoldEnd:
                    _win += e.D;
                    _hud.Win(_win);
                    if (!instant) _hud.Banner(e.A == 1 ? $"GRAND! +{e.D}" : $"HOLD & SPIN  +{e.D}", 1.6f);
                    yield return Wait(1.4f);
                    _reels.DimExceptCoins(false);
                    _hud.Hold(-1);
                    break;

                case EvKind.RoundEnd:
                    _hud.Balance(e.B);
                    _hud.Win(e.D);
                    _hud.FreeSpins(0, 0, 1);
                    break;
            }
        }

        /// <summary>One line of plain English for an event, for recall's event list.</summary>
        public static string Describe(Ev e)
        {
            string Cells(int[] d) => d == null ? "" : string.Join(" ", Array.ConvertAll(d, c => $"R{c / 3 + 1}{"TMB"[c % 3]}"));
            string Pairs(int[] d)
            {
                if (d == null || d.Length == 0) return "none";
                var parts = new string[d.Length / 2];
                for (int k = 0; k < parts.Length; k++) parts[k] = $"R{d[2 * k] / 3 + 1}{"TMB"[d[2 * k] % 3]}={d[2 * k + 1]}x";
                return string.Join(" ", parts);
            }
            return e.Kind switch
            {
                EvKind.RoundStart => $"Round start: bet {e.A}, balance {e.B}",
                EvKind.SpinStart => e.A == 1 ? $"Free spin {e.B} ({e.C} left)" : "Base spin",
                EvKind.Stops => "Reel stops " + string.Join(", ", e.Data),
                EvKind.Grid => "Window shown",
                EvKind.WildExpand => $"Wild expands on reel {e.A + 1}",
                EvKind.LineWin => $"Line {e.A + 1}: {e.C} x {SymbolArt.Name((Sym)e.B)} pays {e.D}",
                EvKind.ScatterWin => $"{e.A} bonus symbols pay {e.D}",
                EvKind.Multiplier => $"Cascade multiplier x{e.A}",
                EvKind.Cascade => $"Cascade {e.A}: {Cells(e.Data)} removed",
                EvKind.SpinEnd => $"Spin ends, won {e.D}",
                EvKind.FreeSpinsAwarded => e.B == 1 ? $"Retrigger: +{e.A} free spins" : $"{e.A} free spins awarded",
                EvKind.HoldStart => "Hold & spin: " + Pairs(e.Data),
                EvKind.HoldRespin => $"Respin ({e.A} left): " + Pairs(e.Data),
                EvKind.HoldEnd => e.A == 1 ? $"Grand! Hold & spin pays {e.D}" : $"Hold & spin pays {e.D}",
                EvKind.RoundEnd => $"Round end: won {e.D}, balance {e.B}",
                _ => e.Kind.ToString(),
            };
        }
    }
}
