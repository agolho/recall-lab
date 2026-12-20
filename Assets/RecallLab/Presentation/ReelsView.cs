using System.Collections;
using System.Collections.Generic;
using RecallLab.Engine;
using UnityEngine;
using UnityEngine.UI;

namespace RecallLab.Presentation
{
    /// <summary>
    /// The 5×3 reel window. It only draws: every method takes data from a round's events,
    /// so live play and recall drive it the same way.
    /// </summary>
    public sealed class ReelsView
    {
        public const float Cell = 172f, Gap = 10f, Pitch = Cell + Gap;
        const int R = GameDef.Reels, Rows = GameDef.Rows;

        sealed class Slot
        {
            public RectTransform Root;
            public Image Glow, Plate, Symbol, Flash;
            public Text Label;
        }

        public readonly RectTransform Root;
        readonly RectTransform[] _reel = new RectTransform[R];
        readonly Slot[,] _slots = new Slot[R, Rows + 1];          // slot index 0 = the hidden one above the window
        readonly Sym[,] _shown = new Sym[R, Rows];
        readonly long[] _coinValue = new long[R * Rows];
        readonly RectTransform _lines;
        readonly List<GameObject> _lineObjs = new();

        public float Speed = 1f;                                  // playback speed; recall can slow it down
        public bool Instant;                                      // apply state with no animation (scrubbing)

        static readonly Color[] LineColors =
        {
            new(1f,.85f,.3f), new(.4f,.9f,1f), new(1f,.45f,.6f), new(.6f,1f,.45f), new(.85f,.55f,1f),
        };

        public ReelsView(Transform parent, Vector2 pos)
        {
            float w = R * Pitch - Gap + 40, h = Rows * Pitch - Gap + 40;
            Root = Ui.Rect("Reels", parent).Box(pos, new Vector2(w, h));

            // Frame: gold rim, then a deep inner panel.
            var rim = Ui.Image("Rim", Root, Ui.GoldDeep, Ui.Rounded); rim.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(-8, -8), new Vector2(8, 8));
            var inner = Ui.Image("Inner", Root, new Color(0.06f, 0.04f, 0.1f), Ui.Rounded); inner.rectTransform.Fill();

            for (int r = 0; r < R; r++)
            {
                var col = Ui.Rect("Reel" + r, Root).Box(new Vector2((r - (R - 1) / 2f) * Pitch, 0), new Vector2(Cell, Rows * Pitch - Gap));
                var bg = Ui.Image("Bg", col, new Color(1, 1, 1, 0.04f), Ui.Rounded); bg.rectTransform.Fill();
                col.gameObject.AddComponent<RectMask2D>();
                _reel[r] = col;
                for (int s = 0; s <= Rows; s++)
                {
                    var slot = new Slot { Root = Ui.Rect("Slot" + s, col) };
                    slot.Root.anchorMin = slot.Root.anchorMax = new Vector2(0.5f, 1f);
                    slot.Root.pivot = new Vector2(0.5f, 0.5f);
                    slot.Root.sizeDelta = new Vector2(Cell, Cell);
                    slot.Glow = Ui.Image("Glow", slot.Root, new Color(1, 0.85f, 0.3f, 0), Ui.Rounded); slot.Glow.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(-4, -4), new Vector2(4, 4));
                    slot.Plate = Ui.Image("Plate", slot.Root, Color.clear, Ui.Rounded); slot.Plate.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(6, 6), new Vector2(-6, -6));
                    slot.Symbol = Ui.Image("Symbol", slot.Root, Color.white); slot.Symbol.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(14, 14), new Vector2(-14, -14));
                    slot.Symbol.preserveAspect = true;
                    slot.Flash = Ui.Image("Flash", slot.Root, new Color(1, 1, 1, 0), Ui.Rounded); slot.Flash.rectTransform.Fill();
                    slot.Label = Ui.Text("Label", slot.Root, "", 30, Color.white, TextAnchor.LowerCenter, FontStyle.Bold);
                    slot.Label.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(0, 8), Vector2.zero);
                    slot.Label.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.9f);
                    _slots[r, s] = slot;
                }
            }
            _lines = Ui.Rect("Lines", Root).Fill();

            var start = SlotEngine.Play(1, GameDef.Lines, 0).Events[3].Data;   // a pleasant opening window
            SetGrid(start);
        }

        // ---------- state ----------

        public void SetGrid(int[] grid)
        {
            for (int r = 0; r < R; r++)
            {
                for (int row = 0; row < Rows; row++)
                {
                    _shown[r, row] = (Sym)grid[r * Rows + row];
                    var sl = _slots[r, row + 1];
                    Show(sl, _shown[r, row], r * Rows + row);
                    sl.Root.anchoredPosition = RowPos(row);
                    sl.Root.localScale = Vector3.one;
                    sl.Symbol.color = Color.white;
                }
                _slots[r, 0].Root.anchoredPosition = RowPos(-1);
            }
            ClearWins();
        }

        public void SetCoinValue(int cell, long value)
        {
            _coinValue[cell] = value;
            int r = cell / Rows, row = cell % Rows;
            Show(_slots[r, row + 1], _shown[r, row], cell);
        }

        public void ClearCoinValues()
        {
            for (int i = 0; i < _coinValue.Length; i++) _coinValue[i] = 0;
            for (int r = 0; r < R; r++) for (int row = 0; row < Rows; row++) Show(_slots[r, row + 1], _shown[r, row], r * Rows + row);
        }

        /// <summary>Dim every cell except coins (hold-and-spin look), or undo it.</summary>
        public void DimExceptCoins(bool on)
        {
            for (int r = 0; r < R; r++)
                for (int row = 0; row < Rows; row++)
                    _slots[r, row + 1].Symbol.color = on && _shown[r, row] != Sym.Coin ? new Color(1, 1, 1, 0.18f) : Color.white;
        }

        /// <summary>Turn a cell into a coin (hold-and-spin landings).</summary>
        public void PutCoin(int cell, long value)
        {
            int r = cell / Rows, row = cell % Rows;
            _shown[r, row] = Sym.Coin;
            _coinValue[cell] = value;
            var sl = _slots[r, row + 1];
            Show(sl, Sym.Coin, cell);
            sl.Symbol.color = Color.white;
        }

        void Show(Slot sl, Sym s, int cell)
        {
            sl.Symbol.sprite = SymbolArt.Get(s);
            var tint = SymbolArt.Tint(s);
            sl.Plate.color = new Color(tint.r, tint.g, tint.b, 0.16f);
            sl.Label.text = s switch
            {
                Sym.Wild => "WILD",
                Sym.Scatter => "BONUS",
                Sym.Coin => cell >= 0 && _coinValue[cell] > 0 ? _coinValue[cell] + "x" : "",
                _ => "",
            };
            sl.Label.color = s == Sym.Coin ? new Color(1f, 0.95f, 0.75f) : Color.white;
        }

        static Vector2 RowPos(float row) => new(0, -(row + 0.5f) * Pitch + Gap / 2f);

        float Dt => Time.deltaTime * Speed;

        // ---------- spin ----------

        public IEnumerator Spin(int[] stops, Sym[][] strips)
        {
            ClearWins();
            ClearCoinValues();
            if (Instant) { SetGridFromStops(stops, strips); yield break; }

            var start = new Sym[R, Rows];
            System.Array.Copy(_shown, start, _shown.Length);
            var dist = new int[R];
            var dur = new float[R];
            for (int r = 0; r < R; r++)
            {
                dist[r] = 14 + r * 4;
                dur[r] = 0.75f + r * 0.16f;
            }

            float t = 0, end = dur[R - 1] + 0.3f;
            while (t < end)
            {
                t += Dt;
                for (int r = 0; r < R; r++)
                {
                    float p = Mathf.Clamp01(t / dur[r]);
                    float pos = dist[r] * (1 - Mathf.Pow(1 - p, 3));
                    if (p >= 1) // settle: a small damped bounce past the stop and back
                    {
                        float b = t - dur[r];
                        pos = dist[r] + 0.16f * Mathf.Sin(b * 22f) * Mathf.Exp(-b * 12f);
                    }
                    Place(r, pos, dist[r], stops[r], strips[r], start, p < 0.92f);
                }
                yield return null;
            }
            SetGridFromStops(stops, strips);
        }

        // Slot s (-1..2) after n whole steps shows the starting window row s - n, or strip[stop + D - n + s].
        void Place(int r, float pos, int D, int stop, Sym[] strip, Sym[,] start, bool blur)
        {
            int n = Mathf.FloorToInt(pos);
            float f = pos - n;
            int len = strip.Length;
            for (int s = -1; s < Rows; s++)
            {
                var sl = _slots[r, s + 1];
                Sym sym = s - n >= 0 ? start[r, s - n] : strip[(((stop + D - n + s) % len) + len) % len];
                Show(sl, sym, -1);
                sl.Root.anchoredPosition = RowPos(s + f);
                sl.Root.localScale = blur ? new Vector3(0.94f, 1.12f, 1) : Vector3.one;
                sl.Symbol.color = blur ? new Color(1, 1, 1, 0.85f) : Color.white;
            }
        }

        void SetGridFromStops(int[] stops, Sym[][] strips)
        {
            var g = new int[R * Rows];
            for (int r = 0; r < R; r++)
                for (int row = 0; row < Rows; row++)
                    g[r * Rows + row] = (int)strips[r][(stops[r] + row) % strips[r].Length];
            SetGrid(g);
        }

        // ---------- features ----------

        public IEnumerator ExpandWild(int reel)
        {
            for (int row = 0; row < Rows; row++)
            {
                _shown[reel, row] = Sym.Wild;
                Show(_slots[reel, row + 1], Sym.Wild, reel * Rows + row);
            }
            if (Instant) yield break;
            float t = 0;
            while (t < 0.45f)
            {
                t += Dt;
                float k = t / 0.45f;
                for (int row = 0; row < Rows; row++)
                {
                    var sl = _slots[reel, row + 1];
                    sl.Flash.color = new Color(1f, 0.9f, 0.5f, (1 - k) * 0.8f);
                    sl.Root.localScale = Vector3.one * (1 + 0.12f * Mathf.Sin(k * Mathf.PI));
                }
                yield return null;
            }
            for (int row = 0; row < Rows; row++) { _slots[reel, row + 1].Flash.color = Color.clear; _slots[reel, row + 1].Root.localScale = Vector3.one; }
        }

        /// <summary>Draw a payline and light its winning cells.</summary>
        public void ShowLine(int line, int count)
        {
            var rows = GameDef.Paylines[line];
            var color = LineColors[line % LineColors.Length];
            Vector2 Centre(int r) => new((r - (R - 1) / 2f) * Pitch, ((Rows - 1) / 2f - rows[r]) * Pitch);
            for (int r = 0; r < R - 1; r++)
            {
                var a = Centre(r); var b = Centre(r + 1);
                var seg = Ui.Image("Line", _lines, new Color(color.r, color.g, color.b, r < count - 1 ? 0.95f : 0.3f));
                var rt = seg.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(Vector2.Distance(a, b), 8);
                rt.anchoredPosition = (a + b) / 2;
                rt.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(b.y - a.y, b.x - a.x) * Mathf.Rad2Deg);
                _lineObjs.Add(seg.gameObject);
            }
            for (int r = 0; r < count; r++)
                _slots[r, rows[r] + 1].Glow.color = new Color(color.r, color.g, color.b, 0.75f);
        }

        public void ClearWins()
        {
            foreach (var o in _lineObjs) Object.Destroy(o);
            _lineObjs.Clear();
            for (int r = 0; r < R; r++) for (int s = 0; s <= Rows; s++) _slots[r, s].Glow.color = Color.clear;
        }

        public IEnumerator PulseWins(float seconds)
        {
            if (Instant) yield break;
            float t = 0;
            while (t < seconds)
            {
                t += Dt;
                float k = 1 + 0.06f * Mathf.Sin(t * 14f);
                for (int r = 0; r < R; r++)
                    for (int row = 0; row < Rows; row++)
                    {
                        var sl = _slots[r, row + 1];
                        sl.Root.localScale = sl.Glow.color.a > 0 ? Vector3.one * k : Vector3.one;
                    }
                yield return null;
            }
            for (int r = 0; r < R; r++) for (int row = 0; row < Rows; row++) _slots[r, row + 1].Root.localScale = Vector3.one;
        }

        /// <summary>Winning symbols burst, the rest fall, and the strip refills from above (the next Grid event).</summary>
        public IEnumerator Cascade(int[] removed, int[] next)
        {
            ClearWins();
            var gone = new bool[R * Rows];
            foreach (var c in removed) gone[c] = true;

            if (!Instant)
            {
                float t = 0;
                while (t < 0.28f)
                {
                    t += Dt;
                    float k = t / 0.28f;
                    foreach (var c in removed)
                    {
                        var sl = _slots[c / Rows, c % Rows + 1];
                        sl.Root.localScale = Vector3.one * (1 + 0.3f * k);
                        sl.Symbol.color = new Color(1, 1, 1, 1 - k);
                        sl.Flash.color = new Color(1, 0.95f, 0.7f, (1 - k) * 0.6f);
                    }
                    yield return null;
                }
            }

            // Where each final row comes from: new symbols from above, survivors from their old row.
            var from = new float[R, Rows];
            for (int r = 0; r < R; r++)
            {
                var survivors = new List<int>();
                for (int row = 0; row < Rows; row++) if (!gone[r * Rows + row]) survivors.Add(row);
                int k = Rows - survivors.Count;
                for (int row = 0; row < Rows; row++) from[r, row] = row < k ? row - k : survivors[row - k];
                for (int row = 0; row < Rows; row++)
                {
                    _shown[r, row] = (Sym)next[r * Rows + row];
                    var sl = _slots[r, row + 1];
                    Show(sl, _shown[r, row], r * Rows + row);
                    sl.Root.localScale = Vector3.one;
                    sl.Symbol.color = Color.white;
                    sl.Flash.color = Color.clear;
                    sl.Root.anchoredPosition = RowPos(Instant ? row : from[r, row]);
                }
            }
            if (Instant) yield break;

            float d = 0;
            while (d < 0.42f)
            {
                d += Dt;
                float p = Mathf.Clamp01(d / 0.42f);
                float e = p < 0.8f ? (p / 0.8f) * (p / 0.8f) : 1 + 0.05f * Mathf.Sin((p - 0.8f) / 0.2f * Mathf.PI);
                for (int r = 0; r < R; r++)
                    for (int row = 0; row < Rows; row++)
                        _slots[r, row + 1].Root.anchoredPosition = RowPos(Mathf.LerpUnclamped(from[r, row], row, e));
                yield return null;
            }
            for (int r = 0; r < R; r++) for (int row = 0; row < Rows; row++) _slots[r, row + 1].Root.anchoredPosition = RowPos(row);
        }

        public IEnumerator PopCell(int cell)
        {
            if (Instant) yield break;
            var sl = _slots[cell / Rows, cell % Rows + 1];
            float t = 0;
            while (t < 0.3f)
            {
                t += Dt;
                float k = t / 0.3f;
                sl.Root.localScale = Vector3.one * (1 + 0.25f * Mathf.Sin(k * Mathf.PI));
                sl.Flash.color = new Color(1, 0.85f, 0.4f, (1 - k) * 0.8f);
                yield return null;
            }
            sl.Root.localScale = Vector3.one; sl.Flash.color = Color.clear;
        }
    }
}
