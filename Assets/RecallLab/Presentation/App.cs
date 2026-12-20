using System.Collections;
using System.Collections.Generic;
using RecallLab.Engine;
using UnityEngine;
using UnityEngine.UI;

namespace RecallLab.Presentation
{
    /// <summary>
    /// Builds the whole game from code: live play, and recall mode over the same reels.
    /// Live play and recall share one RoundPlayer; Verify re-runs the engine against the stored record.
    /// </summary>
    public sealed class App : MonoBehaviour, IHud
    {
        const long StartBalance = 5000;
        static readonly long[] Bets = { 20, 40, 100, 200 };

        readonly Ledger _ledger = new();
        readonly HashSet<int> _demo = new();
        ReelsView _reels;
        RoundPlayer _player;
        Coroutine _playing;

        long _balance = StartBalance;
        int _betIndex;
        bool _recall;
        int _selected = -1;
        bool _tampered;
        ulong _forcedSeed;   // scripted captures only
        int _speedIndex = 1;
        static readonly float[] Speeds = { 0.5f, 1f, 2f, 4f };

        // UI
        RectTransform _canvas, _game, _recallPanel;
        Text _balanceText, _winText, _betText, _stateText, _bannerText, _title;
        Image _banner;
        Button _spin, _recallButton;
        Text _info, _verifyText;
        readonly List<Button> _historyButtons = new();
        readonly List<Text> _eventLines = new();
        Button _playPause, _speedButton, _tamperButton;
        float _bannerUntil;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (FindAnyObjectByType<App>()) return;
            new GameObject("RecallLab").AddComponent<App>();
        }

        void Start()
        {
            Application.targetFrameRate = 60;
            var cam = Camera.main;
            if (cam) { cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.05f, 0.03f, 0.09f); }

            _canvas = (RectTransform)Ui.Canvas("Canvas").transform;
            BuildBackground();
            _game = Ui.Rect("Game", _canvas).Fill();
            _reels = new ReelsView(_game, new Vector2(0, 30));
            _player = new RoundPlayer(_reels, this);
            _player.EventShown += _ => RefreshRecall();
            BuildHud();
            BuildRecallPanel();
            SeedDemoRounds();
            SetRecall(false);
            RefreshHud();
            var args = System.Environment.GetCommandLineArgs();
            int d = System.Array.IndexOf(args, "-autodemo");
            if (d >= 0 && d + 1 < args.Length) StartCoroutine(AutoDemo(args[d + 1]));
            int w = System.Array.IndexOf(args, "-autodemowide");
            if (w >= 0 && w + 1 < args.Length) StartCoroutine(AutoDemoWide(args[w + 1]));
        }

        // ---------------- scripted capture (for the README video) ----------------

        IEnumerator AutoDemo(string dir)
        {
            System.IO.Directory.CreateDirectory(dir);
            Time.captureFramerate = 30;
            int frame = 0;
            bool capturing = true;
            IEnumerator Capture()
            {
                while (capturing)
                {
                    yield return new WaitForEndOfFrame();
                    ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(dir, $"f{frame++:D5}.png"));
                }
            }
            StartCoroutine(Capture());
            IEnumerator Secs(float s) { for (int i = 0; i < s * 30; i++) yield return null; }

            yield return Secs(1f);
            for (int k = 0; k < 3; k++) { OnSpin(); while (_player.Busy) yield return null; yield return Secs(0.6f); }

            SetRecall(true);
            int fs = -1, hold = -1;
            foreach (var idx in _demo)
                foreach (var e in _ledger.Entries[idx].Round.Events)
                {
                    if (e.Kind == EvKind.FreeSpinsAwarded && fs < 0) fs = idx;
                    if (e.Kind == EvKind.HoldStart && hold < 0) hold = idx;
                }
            if (hold >= 0) { Select(hold); while (_player.Busy) yield return null; yield return Secs(1f); }
            if (fs >= 0)
            {
                _speedIndex = 2; Select(fs);
                yield return Secs(5f);
                TogglePause(); yield return Secs(1f);
                for (int i = 0; i < 4; i++) { StepForward(); yield return Secs(0.9f); }
                StepBack(); yield return Secs(1f);
                TogglePause(); while (_player.Busy) yield return null;
                Verify(); yield return Secs(2f);
                ToggleTamper(); yield return Secs(1.2f);
                Verify(); yield return Secs(2.5f);
                ToggleTamper();
            }
            capturing = false;
            yield return null;
            Application.Quit();
        }

        /// <summary>
        /// The portfolio loop: one live round with a feature, then recall replays it, steps through it,
        /// verifies it and catches a tampered copy. Writes beats.txt with the first frame of each beat.
        /// </summary>
        IEnumerator AutoDemoWide(string dir)
        {
            System.IO.Directory.CreateDirectory(dir);
            Time.captureFramerate = 30;
            int frame = 0;
            bool capturing = true;
            var beats = new System.Text.StringBuilder();
            IEnumerator Capture()
            {
                while (capturing)
                {
                    yield return new WaitForEndOfFrame();
                    ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(dir, $"f{frame++:D5}.png"));
                }
            }
            IEnumerator Secs(float s) { for (int i = 0; i < s * 30; i++) yield return null; }
            void Beat(string name) => beats.AppendLine($"{name} {frame}");
            StartCoroutine(Capture());

            // A Hold & Spin round that pays well but stays short enough for a loop.
            long bet = Bets[_betIndex];
            ulong pick = 0;
            for (ulong s = 1000; s < 2000000 && pick == 0; s++)
            {
                var r = SlotEngine.Play(s, bet, _balance);
                bool hold = false;
                foreach (var e in r.Events) hold |= e.Kind == EvKind.HoldStart;
                if (hold && r.Win >= 25 * bet && r.Events.Count <= 16) pick = s;
            }

            yield return Secs(1.5f);           // layout settles; trimmed from the video
            Beat("play");
            _forcedSeed = pick;
            OnSpin();
            while (_player.Busy) yield return null;
            yield return Secs(1.6f);

            Beat("replay");
            SetRecall(true);                   // selects the round just played and replays it
            yield return Secs(2.2f);
            TogglePause(); yield return Secs(0.8f);
            for (int i = 0; i < 3; i++) { StepForward(); yield return Secs(1.1f); }
            CycleSpeed();                      // 2x for the rest of the replay
            TogglePause();
            while (_player.Busy) yield return null;
            yield return Secs(1f);

            Beat("verify");
            Verify(); yield return Secs(3.2f);

            Beat("tamper");
            ToggleTamper(); yield return Secs(1.8f);
            Verify(); yield return Secs(3.6f);
            Beat("end");
            capturing = false;
            yield return null;
            System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "beats.txt"), beats.ToString());
            Application.Quit();
        }

        // ---------------- live play ----------------

        /// <summary>Stop whatever round is animating, and leave the player idle.</summary>
        void StopPlaying()
        {
            if (_playing != null) StopCoroutine(_playing);
            _playing = null;
            _player.Cancel();
        }

        void OnSpin()
        {
            if (_recall || _player.Busy) return;
            long bet = Bets[_betIndex];
            if (_balance < bet) { _balance = StartBalance; Banner("BALANCE RESET", 1.2f); RefreshHud(); return; }
            ulong seed = _forcedSeed != 0 ? _forcedSeed : (ulong)System.DateTime.UtcNow.Ticks * 0x9E3779B97F4A7C15UL ^ (ulong)_ledger.Entries.Count;
            _forcedSeed = 0;
            var round = SlotEngine.Play(seed, bet, _balance);
            _ledger.Append(round);
            _balance = round.BalanceAfter;
            _player.Load(round);
            _player.Paused = false;
            _player.Speed = 1f;
            _playing = StartCoroutine(PlayThenIdle());
        }

        IEnumerator PlayThenIdle()
        {
            _spin.interactable = false;
            yield return _player.Play();
            _spin.interactable = true;
            RefreshHud();
        }

        void ChangeBet(int d)
        {
            if (_player.Busy) return;
            _betIndex = Mathf.Clamp(_betIndex + d, 0, Bets.Length - 1);
            RefreshHud();
        }

        /// <summary>Play a few rounds at start-up, chosen so recall has every feature to show straight away.</summary>
        void SeedDemoRounds()
        {
            bool fs = false, hold = false, cascade = false;
            for (ulong s = 1; s < 400000 && !(fs && hold && cascade); s++)
            {
                var r = SlotEngine.Play(s, 20, _balance);
                bool hasFs = false, hasHold = false, hasCascade = false;
                foreach (var e in r.Events)
                {
                    hasFs |= e.Kind == EvKind.FreeSpinsAwarded;
                    hasHold |= e.Kind == EvKind.HoldStart;
                    hasCascade |= e.Kind == EvKind.Cascade && e.A >= 2;
                }
                bool wanted = (hasFs && !fs && r.Win > 400) || (hasHold && !hold) || (hasCascade && !cascade && !hasFs && !hasHold);
                if (!wanted) continue;
                fs |= hasFs; hold |= hasHold; cascade |= hasCascade;
                var replay = SlotEngine.Play(s, 20, _balance);   // record against the running balance
                _ledger.Append(replay);
                _demo.Add(_ledger.Entries.Count - 1);
                _balance = replay.BalanceAfter;
            }
        }

        // ---------------- recall ----------------

        void SetRecall(bool on)
        {
            if (_player.Busy && !_recall) return;   // finish the live round first
            _recall = on;
            StopPlaying();
            _recallPanel.gameObject.SetActive(on);
            _spin.gameObject.SetActive(!on);
            _reels.Root.anchoredPosition = on ? new Vector2(330, 40) : new Vector2(0, 30);
            _reels.Root.localScale = Vector3.one * (on ? 0.86f : 1f);
            _title.text = on ? "RECALL MODE" : "RECALL LAB";
            _title.rectTransform.offsetMin = new Vector2(on ? 760 : 0, _title.rectTransform.offsetMin.y);
            // Banner and state line follow the reels when the recall panel takes the left side.
            _banner.rectTransform.anchoredPosition = on ? new Vector2(330, 40) : new Vector2(0, 40);
            _stateText.rectTransform.offsetMin = new Vector2(on ? 760 : 0, _stateText.rectTransform.offsetMin.y);
            _recallButton.SetLabel(on ? "BACK TO GAME" : "RECALL");
            if (on) Select(_ledger.Entries.Count - 1);
            else
            {
                if (_tampered) ToggleTamper();   // the tamper demo must never leak into live play
                _player.Paused = false; _player.Speed = 1f;
                if (_player.Round != null) _player.Seek(_player.Round.Events.Count);
                _spin.interactable = true;
                _balance = _ledger.Entries.Count > 0 ? _ledger.Entries[^1].Round.BalanceAfter : StartBalance;
                RefreshHud();
            }
        }

        void Select(int index)
        {
            if (index < 0 || index >= _ledger.Entries.Count) return;
            if (_tampered) ToggleTamper();
            _selected = index;
            StopPlaying();
            _player.Load(_ledger.Entries[index].Round);
            _player.Paused = false;
            _player.Speed = Speeds[_speedIndex];
            _verifyText.text = "";
            _playing = StartCoroutine(_player.Play());
            RefreshRecall();
        }

        void Restart() => Seek(0, play: true);

        void StepBack()
        {
            if (_player.Round == null) return;
            Seek(Mathf.Max(0, _player.Cursor - 2), play: false);
        }

        void Seek(int target, bool play)
        {
            if (_player.Round == null) return;
            StopPlaying();
            _player.Seek(target);
            _player.Paused = !play;
            _playing = StartCoroutine(_player.Play());
            RefreshRecall();
        }

        void TogglePause()
        {
            if (_player.Round == null) return;
            if (!_player.Busy) { Restart(); return; }
            _player.Paused = !_player.Paused;
            RefreshRecall();
        }

        void StepForward()
        {
            if (_player.Round == null) return;
            if (!_player.Busy) return;
            _player.Paused = true;
            _player.Step();
            RefreshRecall();
        }

        void CycleSpeed()
        {
            _speedIndex = (_speedIndex + 1) % Speeds.Length;
            _player.Speed = Speeds[_speedIndex];
            RefreshRecall();
        }

        void Verify()
        {
            if (_selected < 0) return;
            var v = _ledger.Verify(_selected);
            _verifyText.text = v.Ok
                ? "VERIFIED  -  replayed from its seed, every event matches.\nHash chain intact."
                : $"FAILED  -  replay {(v.ReplayMatches ? "matches" : "does NOT match the record")}.\nHash chain {(v.ChainIntact ? "intact" : "BROKEN")}.";
            _verifyText.color = v.Ok ? new Color(0.5f, 1f, 0.6f) : new Color(1f, 0.45f, 0.45f);
        }

        /// <summary>Demo of tamper evidence: pretend someone edited the stored win of this round.</summary>
        void ToggleTamper()
        {
            if (_selected < 0) return;
            var end = _ledger.Entries[_selected].Round.Events[^1];
            end.D += _tampered ? -1000 : 1000;
            _tampered = !_tampered;
            _tamperButton.SetLabel(_tampered ? "UNDO TAMPER" : "TAMPER (DEMO)");
            _verifyText.text = _tampered ? "Stored win edited by +1000.\nPress Verify." : "";
            _verifyText.color = Ui.Gold;
            RefreshRecall();
        }

        // ---------------- HUD ----------------

        public void Banner(string text, float seconds)
        {
            _bannerText.text = text;
            _bannerUntil = Time.time + seconds / Mathf.Max(0.25f, _player?.Speed ?? 1f);
        }

        public void Win(long win) => _winText.text = win > 0 ? win.ToString("N0") : "0";
        public void Balance(long balance) => _balanceText.text = balance.ToString("N0");

        public void FreeSpins(int number, int left, int multiplier)
        {
            if (number == 0) { _stateText.text = ""; return; }
            _stateText.text = $"FREE SPIN {number} of {number + left}" + (multiplier > 1 ? $"   ·   MULTIPLIER x{multiplier}" : "");
        }

        public void Hold(int respinsLeft)
        {
            if (respinsLeft >= 0) _stateText.text = $"HOLD & SPIN   ·   RESPINS LEFT {respinsLeft}";
            else if (_stateText.text.StartsWith("HOLD")) _stateText.text = "";
        }

        void Update()
        {
            if (_bgArt && (Screen.height > Screen.width) != _bgPortrait) ApplyBackground();
            bool show = Time.time < _bannerUntil;
            float a = Mathf.MoveTowards(_banner.color.a, show ? 0.92f : 0f, Time.deltaTime * 5f);
            _banner.color = new Color(_banner.color.r, _banner.color.g, _banner.color.b, a);
            _bannerText.color = new Color(1, 0.92f, 0.6f, a);
            _banner.rectTransform.localScale = Vector3.one * (0.9f + 0.1f * a);
            if (!_recall && Input.GetKeyDown(KeyCode.Space)) OnSpin();
        }

        void RefreshHud()
        {
            _balanceText.text = _balance.ToString("N0");
            _betText.text = Bets[_betIndex].ToString();
        }

        void RefreshRecall()
        {
            if (!_recall || _recallPanel == null) return;

            // History: newest first.
            int n = _ledger.Entries.Count;
            for (int k = 0; k < _historyButtons.Count; k++)
            {
                int idx = n - 1 - k;
                var b = _historyButtons[k];
                b.gameObject.SetActive(idx >= 0);
                if (idx < 0) continue;
                var r = _ledger.Entries[idx].Round;
                string tags = "";
                foreach (var e in r.Events)
                {
                    if (e.Kind == EvKind.FreeSpinsAwarded && e.B == 0) tags += " FS";
                    if (e.Kind == EvKind.HoldStart) tags += " H&S";
                }
                b.SetLabel($"#{idx + 1}{(_demo.Contains(idx) ? " demo" : "")}   bet {r.Bet}   win {r.Win:N0}{tags}");
                b.GetComponent<Image>().color = idx == _selected ? new Color(0.5f, 0.38f, 0.1f) : new Color(1, 1, 1, 0.07f);
            }

            if (_selected < 0) return;
            var entry = _ledger.Entries[_selected];
            var round = entry.Round;
            _info.text =
                $"Round #{entry.Number}{(_demo.Contains(_selected) ? "  (demo)" : "")}\n" +
                $"Seed        {round.Seed:X16}\n" +
                $"Bet         {round.Bet}      RNG draws  {round.RngDraws}\n" +
                $"Balance     {round.BalanceBefore:N0}  ->  {round.BalanceAfter:N0}\n" +
                $"Win         {round.Win:N0}\n" +
                $"Hash        {entry.Hash.Substring(0, 20)}...\n" +
                $"Prev hash   {entry.PrevHash.Substring(0, 20)}...";

            // Event list: a window around the cursor.
            int cur = _player.Cursor - 1;
            int first = Mathf.Clamp(cur - 2, 0, Mathf.Max(0, round.Events.Count - _eventLines.Count));
            for (int k = 0; k < _eventLines.Count; k++)
            {
                int i = first + k;
                var t = _eventLines[k];
                t.transform.parent.gameObject.SetActive(i < round.Events.Count);
                if (i >= round.Events.Count) continue;
                t.text = $"{i + 1,3}  {RoundPlayer.Describe(round.Events[i])}";
                t.color = i == cur ? Ui.Gold : i < cur ? new Color(0.85f, 0.85f, 0.9f) : Ui.Muted;
                t.fontStyle = i == cur ? FontStyle.Bold : FontStyle.Normal;
                t.transform.parent.GetComponent<EventLine>().Index = i;
            }

            _playPause.SetLabel(!_player.Busy ? "REPLAY" : _player.Paused ? "PLAY" : "PAUSE");
            _speedButton.SetLabel($"{Speeds[_speedIndex]}x");
        }

        sealed class EventLine : MonoBehaviour { public int Index; }

        // ---------------- building ----------------

        void BuildBackground()
        {
            var bg = Ui.Image("Background", _canvas, new Color(0.07f, 0.04f, 0.12f)); bg.rectTransform.Fill();
            // Alchemist-lab art (already blurred, darkened and vignetted), cover-fitted. Landscape and portrait
            // versions; Update swaps them if the window's shape flips.
            _bgArt = Ui.Image("Art", bg.transform, Color.white);
            _bgFit = _bgArt.gameObject.AddComponent<AspectRatioFitter>();
            _bgFit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            ApplyBackground();
            if (!_bgArt.sprite)
            {
                var glow = Ui.Image("Glow", _canvas, new Color(0.45f, 0.2f, 0.7f, 0.12f), Ui.Rounded);
                glow.rectTransform.Box(new Vector2(0, 40), new Vector2(1500, 900));
            }
            _title = Ui.Text("Title", _canvas, "RECALL LAB", 54, Ui.Gold, TextAnchor.MiddleCenter, FontStyle.Bold);
            _title.rectTransform.Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -110), new Vector2(0, -20));
            _title.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.8f);
        }

        Image _bgArt;
        AspectRatioFitter _bgFit;
        bool _bgPortrait;

        void ApplyBackground()
        {
            _bgPortrait = Screen.height > Screen.width;
            var sp = Resources.Load<Sprite>(_bgPortrait ? "Backgrounds/Lab9x16" : "Backgrounds/Lab16x9");
            _bgArt.sprite = sp;
            _bgArt.enabled = sp;
            if (sp) _bgFit.aspectRatio = sp.rect.width / sp.rect.height;
        }

        void BuildHud()
        {
            var bar = Ui.Image("Bar", _canvas, new Color(0, 0, 0, 0.55f), Ui.Rounded);
            bar.rectTransform.Place(new Vector2(0, 0), new Vector2(1, 0), new Vector2(40, 24), new Vector2(-40, 150));

            Stat(bar.transform, "BALANCE", out _balanceText, new Vector2(0.03f, 0), new Vector2(0.23f, 1));
            Stat(bar.transform, "WIN", out _winText, new Vector2(0.25f, 0), new Vector2(0.42f, 1));
            Stat(bar.transform, "BET", out _betText, new Vector2(0.46f, 0), new Vector2(0.58f, 1));
            var minus = Ui.Button("BetDown", bar.transform, "-", () => ChangeBet(-1), new Color(1, 1, 1, 0.12f), Color.white, 40);
            minus.GetComponent<RectTransform>().Place(new Vector2(0.43f, 0.3f), new Vector2(0.43f, 0.3f), new Vector2(-28, -28), new Vector2(28, 28));
            var plus = Ui.Button("BetUp", bar.transform, "+", () => ChangeBet(1), new Color(1, 1, 1, 0.12f), Color.white, 40);
            plus.GetComponent<RectTransform>().Place(new Vector2(0.61f, 0.3f), new Vector2(0.61f, 0.3f), new Vector2(-28, -28), new Vector2(28, 28));

            _spin = Ui.Button("Spin", bar.transform, "SPIN", OnSpin, Ui.Gold, Ui.Ink, 40);
            _spin.GetComponent<RectTransform>().Place(new Vector2(0.66f, 0.12f), new Vector2(0.82f, 0.88f), Vector2.zero, Vector2.zero);
            _recallButton = Ui.Button("Recall", bar.transform, "RECALL", () => SetRecall(!_recall), new Color(0.45f, 0.28f, 0.75f), Color.white, 28);
            _recallButton.GetComponent<RectTransform>().Place(new Vector2(0.84f, 0.18f), new Vector2(0.98f, 0.82f), Vector2.zero, Vector2.zero);

            _stateText = Ui.Text("State", _canvas, "", 30, new Color(0.85f, 0.75f, 1f), TextAnchor.MiddleCenter, FontStyle.Bold);
            _stateText.rectTransform.Place(new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 160), new Vector2(0, 205));

            _banner = Ui.Image("Banner", _canvas, new Color(0.18f, 0.08f, 0.3f, 0), Ui.Rounded);
            _banner.rectTransform.Box(new Vector2(0, 40), new Vector2(900, 150));
            _bannerText = Ui.Text("Text", _banner.transform, "", 64, Color.clear, TextAnchor.MiddleCenter, FontStyle.Bold);
            _bannerText.rectTransform.Fill();
            _bannerText.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.8f);
        }

        static void Stat(Transform parent, string label, out Text value, Vector2 min, Vector2 max)
        {
            var box = Ui.Rect(label, parent).Place(min, max, Vector2.zero, Vector2.zero);
            var l = Ui.Text("Label", box, label, 20, Ui.Muted, TextAnchor.UpperCenter, FontStyle.Bold);
            l.rectTransform.Place(new Vector2(0, 0.55f), Vector2.one, Vector2.zero, new Vector2(0, -16));
            value = Ui.Text("Value", box, "0", 44, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            value.rectTransform.Place(Vector2.zero, new Vector2(1, 0.62f), new Vector2(0, 8), Vector2.zero);
        }

        void BuildRecallPanel()
        {
            var panel = Ui.Image("RecallPanel", _canvas, Ui.Panel, Ui.Rounded);
            _recallPanel = panel.rectTransform.Place(new Vector2(0, 0), new Vector2(0, 1), new Vector2(24, 170), new Vector2(760, -24));
            var p = _recallPanel;

            Header(p, "ROUND HISTORY", -14);
            // Sized to stay readable when the game is shown small (the portfolio embeds it at ~1100 px wide).
            for (int k = 0; k < 4; k++)
            {
                int slot = k;
                var b = Ui.Button("Round" + k, p, "", () => Select(_ledger.Entries.Count - 1 - slot), new Color(1, 1, 1, 0.07f), Color.white, 25);
                b.GetComponent<RectTransform>().Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(20, -100 - k * 44), new Vector2(-20, -60 - k * 44));
                b.GetComponentInChildren<Text>().alignment = TextAnchor.MiddleLeft;
                b.GetComponentInChildren<Text>().rectTransform.offsetMin = new Vector2(14, 0);
                _historyButtons.Add(b);
            }

            Header(p, "ROUND DATA", -240);
            _info = Ui.Text("Info", p, "", 23, new Color(0.9f, 0.9f, 0.95f), TextAnchor.UpperLeft);
            _info.rectTransform.Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(24, -474), new Vector2(-20, -284));
            _info.lineSpacing = 1.0f;

            Header(p, "EVENTS  (click one to jump there)", -476);
            for (int k = 0; k < 5; k++)
            {
                var row = Ui.Image("Event" + k, p, new Color(1, 1, 1, 0.02f));
                row.raycastTarget = true;
                row.rectTransform.Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(20, -556 - k * 34), new Vector2(-20, -522 - k * 34));
                var line = row.gameObject.AddComponent<EventLine>();
                var btn = row.gameObject.AddComponent<Button>();
                btn.onClick.AddListener(() => Seek(line.Index + 1, play: false));
                var t = Ui.Text("Text", row.transform, "", 24, Ui.Muted, TextAnchor.MiddleLeft);
                t.rectTransform.Fill();
                t.horizontalOverflow = HorizontalWrapMode.Overflow;
                _eventLines.Add(t);
            }

            // Playback controls.
            string[] labels = { "RESTART", "BACK", "PAUSE", "STEP", "1x" };
            System.Action[] actions = { Restart, StepBack, TogglePause, StepForward, CycleSpeed };
            for (int k = 0; k < labels.Length; k++)
            {
                var b = Ui.Button(labels[k], p, labels[k], actions[k], new Color(1, 1, 1, 0.12f), Color.white, 23);
                float x0 = 20 + k * 140;
                b.GetComponent<RectTransform>().Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(x0, 124), new Vector2(x0 + 130, 172));
                if (k == 2) _playPause = b;
                if (k == 4) _speedButton = b;
            }
            var verify = Ui.Button("Verify", p, "VERIFY", Verify, new Color(0.2f, 0.6f, 0.35f), Color.white, 27);
            verify.GetComponent<RectTransform>().Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(20, 66), new Vector2(340, 116));
            _tamperButton = Ui.Button("Tamper", p, "TAMPER (DEMO)", ToggleTamper, new Color(0.6f, 0.2f, 0.25f), Color.white, 27);
            _tamperButton.GetComponent<RectTransform>().Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(360, 66), new Vector2(716, 116));
            _verifyText = Ui.Text("VerifyResult", p, "", 23, Ui.Gold, TextAnchor.MiddleLeft, FontStyle.Bold);
            _verifyText.rectTransform.Place(new Vector2(0, 0), new Vector2(1, 0), new Vector2(22, 4), new Vector2(-20, 62));
        }

        static void Header(RectTransform p, string text, float y)
        {
            var t = Ui.Text(text, p, text, 26, Ui.Gold, TextAnchor.MiddleLeft, FontStyle.Bold);
            t.rectTransform.Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(24, y - 40), new Vector2(-20, y));
        }
    }
}
