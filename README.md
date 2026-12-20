# Recall Lab

An original 5×3 video slot built to show one thing well: **game recall**. Every round is recorded as data, so any past round can be replayed exactly as the player saw it, inspected step by step, and verified against a tamper-evident ledger.

Regulated real-money games need a recall (audit) mode. A test lab or regulator picks a past round and the game must show what happened, symbol by symbol and win by win, with the same visuals the player saw. This project is a small, public, from-scratch version of that pattern.

![Recall mode replaying a free-spins round](docs/recall.gif)

| Live play | Recall mode |
|---|---|
| ![Live play](docs/live.jpg) | ![Recall mode](docs/recall.jpg) |

## How it works

```
seed ──► SlotEngine.Play ──► Round = [Ev, Ev, Ev, …] ──► Ledger (SHA-256 chain)
                                   │
                                   ▼
                    RoundPlayer ──► ReelsView / HUD   (live and recall share this path)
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

- **Determinism:** 100,000 rounds, each played twice, with 0 mismatches. The ledger verifies, and the 100k-round ledger head matches a pinned golden hash.
- **Tamper detection:** changing one stored round is caught at that round.
- **RTP:** 96.17% over 100M rounds. Base game 58.25%, free spins 25.19%, hold & spin 12.73%.
- The same checks run as Unity EditMode tests in `Assets/RecallLab/Tests`.

## Layout

```
Assets/RecallLab/Engine/        pure C# engine, events, ledger (no UnityEngine)
Assets/RecallLab/Presentation/  uGUI built in code: reels, HUD, recall panel, round player
Assets/RecallLab/Tests/         NUnit EditMode tests
Assets/RecallLab/Editor/        scene setup and build scripts
Tools/EngineCheck/              determinism + RTP simulation outside Unity
```

Built with Unity 6.3. Open the project and press Play on `Assets/RecallLab/Scenes/Main.unity`, or build with `Build.Windows` / `Build.WebGL`.

## Credits

Symbol and UI art by [Kenney](https://kenney.nl) (CC0); the licence files are in `Assets/RecallLab/Art/Licenses`. All code, maths and game design in this repository are original.
