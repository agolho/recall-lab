using System.Collections.Generic;
using RecallLab.Engine;
using UnityEngine;

namespace RecallLab.Presentation
{
    /// <summary>
    /// Symbol sprites. Uses imported art from Resources/Symbols/&lt;Sym&gt; when present; otherwise draws a
    /// clean procedural placeholder (gem cuts and simple silhouettes) so the game runs with no art at all.
    /// </summary>
    public static class SymbolArt
    {
        const int Size = 192;
        static readonly Dictionary<Sym, Sprite> _cache = new();

        public static Color Tint(Sym s) => s switch
        {
            Sym.Wild => new Color(1f, 0.83f, 0.3f),
            Sym.Scatter => new Color(0.78f, 0.45f, 1f),
            Sym.Coin => new Color(1f, 0.74f, 0.18f),
            Sym.Microscope => new Color(0.55f, 0.75f, 1f),
            Sym.Flask => new Color(0.45f, 1f, 0.5f),
            Sym.Potion => new Color(0.35f, 0.95f, 0.75f),
            Sym.Tome => new Color(1f, 0.55f, 0.25f),
            Sym.Ruby => new Color(0.95f, 0.2f, 0.32f),
            Sym.Emerald => new Color(0.2f, 0.85f, 0.4f),
            Sym.Sapphire => new Color(0.25f, 0.5f, 1f),
            _ => new Color(1f, 0.6f, 0.15f),
        };

        public static string Name(Sym s) => s switch
        {
            Sym.Scatter => "Bonus",
            _ => s.ToString(),
        };

        public static Sprite Get(Sym s)
        {
            if (_cache.TryGetValue(s, out var sp) && sp) return sp;
            sp = Resources.Load<Sprite>("Symbols/" + s) ?? Draw(s);
            _cache[s] = sp;
            return sp;
        }

        static Sprite Draw(Sym s)
        {
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            var px = new Color[Size * Size];
            var shape = Shape(s);
            Color baseCol = Tint(s);
            Color dark = Color.Lerp(baseCol, Color.black, 0.55f);
            Color light = Color.Lerp(baseCol, Color.white, 0.55f);

            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    // 3×3 supersampling for smooth edges.
                    int hit = 0;
                    for (int sy = 0; sy < 3; sy++)
                        for (int sx = 0; sx < 3; sx++)
                        {
                            var p = new Vector2((x + (sx + 0.5f) / 3f) / Size * 2f - 1f, (y + (sy + 0.5f) / 3f) / Size * 2f - 1f);
                            if (Inside(shape, p)) hit++;
                        }
                    if (hit == 0) continue;
                    var uv = new Vector2((float)x / Size, (float)y / Size);
                    // Facet shading: light from the top left, plus a soft specular band.
                    float shade = Mathf.Clamp01(0.35f + uv.y * 0.55f - uv.x * 0.15f);
                    Color c = Color.Lerp(dark, light, shade);
                    float band = Mathf.Exp(-Mathf.Pow((uv.x + uv.y - 1.15f) * 7f, 2));
                    c = Color.Lerp(c, Color.white, band * 0.35f);
                    c.a = hit / 9f;
                    px[y * Size + x] = c;
                }

            // Thin dark outline: any transparent pixel next to an opaque one.
            var outlined = (Color[])px.Clone();
            for (int y = 1; y < Size - 1; y++)
                for (int x = 1; x < Size - 1; x++)
                {
                    if (px[y * Size + x].a > 0.5f) continue;
                    float m = Mathf.Max(Mathf.Max(px[y * Size + x - 1].a, px[y * Size + x + 1].a), Mathf.Max(px[(y - 1) * Size + x].a, px[(y + 1) * Size + x].a));
                    if (m > 0.5f) outlined[y * Size + x] = new Color(0.05f, 0.03f, 0.08f, 0.9f);
                }

            tex.SetPixels(outlined);
            tex.Apply(true);
            return Sprite.Create(tex, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f), 100);
        }

        // Shapes are lists of polygons in [-1, 1] space; a point is inside if it is inside any polygon.
        static List<Vector2[]> Shape(Sym s)
        {
            var list = new List<Vector2[]>();
            switch (s)
            {
                case Sym.Ruby: list.Add(Poly(6, 0.8f, 30)); break;
                case Sym.Emerald: list.Add(Octagon(0.72f, 0.82f)); break;
                case Sym.Sapphire: list.Add(new[] { V(0, 0.85f), V(0.65f, 0), V(0, -0.85f), V(-0.65f, 0) }); break;
                case Sym.Amber: list.Add(Poly(24, 0.72f, 0)); break;
                case Sym.Microscope:
                    list.Add(new[] { V(-0.8f, -0.55f), V(0.8f, -0.55f), V(0.8f, 0.45f), V(0.45f, 0.05f), V(0.2f, 0.65f), V(0, 0.15f), V(-0.2f, 0.65f), V(-0.45f, 0.05f), V(-0.8f, 0.45f) });
                    list.Add(Shift(Poly(16, 0.12f, 0), 0, 0.72f)); list.Add(Shift(Poly(16, 0.1f, 0), -0.8f, 0.55f)); list.Add(Shift(Poly(16, 0.1f, 0), 0.8f, 0.55f));
                    break;
                case Sym.Flask:
                    list.Add(new[] { V(0, 0.9f), V(0.25f, 0.35f), V(0.75f, 0.55f), V(0.45f, 0.05f), V(0.7f, -0.35f), V(0.2f, -0.2f), V(0, -0.85f), V(-0.2f, -0.2f), V(-0.7f, -0.35f), V(-0.45f, 0.05f), V(-0.75f, 0.55f), V(-0.25f, 0.35f) });
                    break;
                case Sym.Potion:
                    list.Add(Shift(Poly(28, 0.6f, 0), 0, -0.22f));
                    list.Add(new[] { V(-0.17f, 0.2f), V(0.17f, 0.2f), V(0.17f, 0.7f), V(-0.17f, 0.7f) });
                    list.Add(new[] { V(-0.27f, 0.68f), V(0.27f, 0.68f), V(0.27f, 0.85f), V(-0.27f, 0.85f) });
                    break;
                case Sym.Tome:
                    list.Add(new[] { V(-0.62f, -0.78f), V(0.62f, -0.7f), V(0.62f, 0.78f), V(-0.62f, 0.7f) });
                    break;
                case Sym.Wild: list.Add(Star(5, 0.92f, 0.42f)); break;
                case Sym.Scatter: list.Add(Star(8, 0.9f, 0.55f)); break;
                case Sym.Coin: list.Add(Poly(40, 0.82f, 0)); break;
            }
            return list;
        }

        static Vector2 V(float x, float y) => new(x, y);
        static Vector2[] Poly(int n, float r, float rotDeg)
        {
            var a = new Vector2[n];
            for (int i = 0; i < n; i++)
            {
                float t = (rotDeg + 360f * i / n) * Mathf.Deg2Rad;
                a[i] = new Vector2(Mathf.Cos(t), Mathf.Sin(t)) * r;
            }
            return a;
        }
        static Vector2[] Star(int points, float outer, float inner)
        {
            var a = new Vector2[points * 2];
            for (int i = 0; i < a.Length; i++)
            {
                float t = (90f + 180f * i / points) * Mathf.Deg2Rad;
                a[i] = new Vector2(Mathf.Cos(t), Mathf.Sin(t)) * (i % 2 == 0 ? outer : inner);
            }
            return a;
        }
        static Vector2[] Octagon(float w, float h)
        {
            float c = 0.3f;
            return new[] { V(-w + c, -h), V(w - c, -h), V(w, -h + c), V(w, h - c), V(w - c, h), V(-w + c, h), V(-w, h - c), V(-w, -h + c) };
        }
        static Vector2[] Shift(Vector2[] p, float dx, float dy)
        {
            for (int i = 0; i < p.Length; i++) p[i] += new Vector2(dx, dy);
            return p;
        }

        static bool Inside(List<Vector2[]> shapes, Vector2 p)
        {
            foreach (var poly in shapes)
            {
                bool inside = false;
                for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
                    if ((poly[i].y > p.y) != (poly[j].y > p.y) &&
                        p.x < (poly[j].x - poly[i].x) * (p.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x)
                        inside = !inside;
                if (inside) return true;
            }
            return false;
        }
    }
}
