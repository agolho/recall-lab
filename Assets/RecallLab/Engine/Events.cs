using System.Text;

namespace RecallLab.Engine
{
    public enum EvKind : byte
    {
        RoundStart,        // A = total bet, B = balance before
        SpinStart,         // A = 0 base / 1 free spin, B = free spin number (1-based), C = free spins left after this one
        Stops,             // Data = reel stop per reel
        Grid,              // Data = 15 symbols, index = reel * 3 + row
        WildExpand,        // A = reel
        LineWin,           // A = line, B = symbol, C = count, D = pay (credits, multiplier applied)
        ScatterWin,        // A = scatter count, D = pay
        Multiplier,        // A = cascade multiplier now in force
        Cascade,           // A = step, Data = removed cells; a Grid event follows with the refilled window
        SpinEnd,           // D = this spin's win
        FreeSpinsAwarded,  // A = spins awarded, B = 1 if a retrigger
        HoldStart,         // Data = pairs (cell, coin value × bet) for the coins that triggered it
        HoldRespin,        // A = respins left after this one, Data = pairs (cell, value) for coins that landed
        HoldEnd,           // A = 1 if all 15 filled (grand), D = feature win
        RoundEnd,          // D = total win, B = balance after
    }

    /// <summary>
    /// One step of a round. The engine writes the whole round as a list of these before anything is shown;
    /// live play and recall are both just readers of the list.
    /// </summary>
    public sealed class Ev
    {
        public EvKind Kind;
        public long A, B, C, D;
        public int[] Data;

        public Ev(EvKind kind, long a = 0, long b = 0, long c = 0, long d = 0, int[] data = null)
        {
            Kind = kind; A = a; B = b; C = c; D = d; Data = data;
        }

        /// <summary>Canonical text form. Hashing and verification work on this exact string.</summary>
        public void AppendCanonical(StringBuilder sb)
        {
            sb.Append((int)Kind).Append('|').Append(A).Append('|').Append(B).Append('|').Append(C).Append('|').Append(D).Append('|');
            if (Data != null)
                for (int i = 0; i < Data.Length; i++) { if (i > 0) sb.Append(','); sb.Append(Data[i]); }
            sb.Append('\n');
        }

        public override string ToString()
        {
            var sb = new StringBuilder();
            AppendCanonical(sb);
            return sb.ToString().TrimEnd();
        }
    }
}
