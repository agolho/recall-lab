# Recall Lab

![Unity 6.3](https://img.shields.io/badge/Unity-6.3-black?logo=unity) ![C#](https://img.shields.io/badge/C%23-engine%20without%20UnityEngine-512BD4) [![CI](https://github.com/agolho/recall-lab/actions/workflows/ci.yml/badge.svg)](https://github.com/agolho/recall-lab/actions/workflows/ci.yml) ![Tests](https://img.shields.io/badge/tests-11%20passing-2ea44f) ![WebGL](https://img.shields.io/badge/plays%20in-the%20browser-orange)

![Play a round, replay it from the record, verify it, then tamper with it and watch the chain break](docs/recall-lab.gif)

**[▶ Play it in your browser](https://agolho.github.io/#recall-lab)** (about 15 MB). Spin a few times, press **Recall**, step through a round, press **Verify**, then try **Tamper**.

**[📝 Read the write-up](https://dev.to/agolho/game-recall-is-a-data-problem-not-a-video-problem-2oke)**: *Game recall is a data problem, not a video problem*, on why it is built this way and how it is proven.

An original 5×3 video slot built to show one thing well: **game recall**. Every round is recorded as data, so any past round can be replayed exactly as the player saw it, inspected step by step, and verified against a tamper-evident ledger.

Regulated real-money games need a recall (audit) mode. A test lab or regulator picks a past round and the game must show what happened, symbol by symbol and win by win, with the same visuals the player saw. This project is a small, public, from-scratch version of that pattern.

| Live play | Recall, mid-replay | Tampered record caught |
|---|---|---|
| ![Live play: a Hold & Spin win of 660](docs/live.jpg) | ![Recall replaying the round event by event](docs/replay.jpg) | ![Verify fails after the stored win is edited](docs/tamper.jpg) |

**How it was made:** I designed Recall Lab and built it with Claude Code as a pair programmer. The architecture, the determinism and ledger design, and every review decision are mine.

## How it works

```mermaid
flowchart LR
    S[seed + bet + balance] --> E[SlotEngine.Play<br/>pure C#, seeded RNG]
    E --> R[Round record<br/>list of events]
    R --> L[Ledger<br/>SHA-256 hash chain]
    R --> P[RoundPlayer]
    P --> V[Reels and HUD<br/>live and recall share this path]
    L --> X[Verify<br/>re-run engine, compare events, check links]
```

- **The engine is pure C#.** It has no Unity references, and its assembly is marked `noEngineReferences`. A round is a pure function of `(seed, bet, balance)`. The random number generator is xoshiro128\*\*, seeded through SplitMix64, with rejection sampling so it has no modulo bias. All of the maths is integer.
- **A round is a list of events**: reel stops, cascades, wins, wild expansions, scatter triggers, respins, coin values. Each event has a canonical text form, so two plays of the same seed are byte-for-byte comparable.
- **The ledger chains rounds** as `hash = SHA-256(prevHash + "\n" + canonical)`. Verify replays every round from its seed through the engine and checks every link. Editing any stored round breaks the chain from that point on.
- **Recall is a layer over the live game, not a separate viewer.** The same `RoundPlayer` drives the same reels for live spins and for recall. In recall it adds pause, step, back, speed and seek to any event; seek re-applies the events instantly up to the chosen one.

## Game features

- 20 paylines; wilds on reels 2–4 expand to fill their reel.
- Cascades: winning symbols are removed and the reel refills from the strip above.
- Free spins: 3, 4 or 5 scatters award 8, 12 or 15 spins. Retriggers add 5. Cascade multipliers step through x1, x2, x3 and x5.
- Hold & spin: 6 or more coins start it, with 3 respins that reset whenever a new coin lands. Filling all 15 cells adds a grand bonus.

## Proof

`Tools/EngineCheck` is a plain .NET console app that compiles the engine sources directly:

```
dotnet run -c Release --project Tools/EngineCheck -- rtp 100000000 det 100000
```

[CI](.github/workflows/ci.yml) runs this on every push, so the numbers below are re-checked each time the engine changes.

- **Determinism:** 100,000 rounds, each played twice, with 0 mismatches. The ledger verifies, and the 100k-round ledger head matches a pinned golden hash.
- **Tamper detection:** changing one stored round is caught at that round.
- **RTP:** 96.17% over 100M rounds. Base game 58.25%, free spins 25.19%, hold & spin 12.73%.
- **In Unity:** 7 EditMode tests cover the engine, ledger and tamper detection. 4 PlayMode tests drive the real game: spin, open recall, go back and spin again, including leaving mid-replay, leaving after a tamper, and opening recall repeatedly.

Run them from the Test Runner window, or headless:

```
Unity -batchmode -projectPath . -runTests -testPlatform EditMode -testResults editmode.xml
Unity -batchmode -projectPath . -runTests -testPlatform PlayMode -testResults playmode.xml
```

## Layout

```
Assets/RecallLab/Engine/        pure C# engine, events, ledger (no UnityEngine)
Assets/RecallLab/Presentation/  uGUI built in code: reels, HUD, recall panel, round player
Assets/RecallLab/Tests/         NUnit EditMode (engine) and PlayMode (game) tests
Assets/RecallLab/Editor/        scene setup and build scripts
Tools/EngineCheck/              determinism + RTP simulation outside Unity
Tools/art/key_atlas.py          keys and slices the generated symbol atlas
Assets/WebGLTemplates/          responsive page for the browser build
```

Built with Unity 6.3. Open the project and press Play on `Assets/RecallLab/Scenes/Main.unity`, or build with `Build.Windows` / `Build.WebGL`. Run a build with `-autodemowide <folder>` to record the loop at the top of this page.

## Credits

Symbol and background art was generated by the author with Google Gemini, then keyed and sliced with `Tools/art/key_atlas.py`; the sources are in `art/source`. All code, maths and game design in this repository are original.
