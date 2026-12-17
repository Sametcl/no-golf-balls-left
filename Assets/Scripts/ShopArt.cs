using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GolfPrototype
{
    /// <summary>
    /// Mağaza ekranının çizimleri: yuvarlak köşeler, gölge, manzara, bayrak ve kurdele.
    /// Hepsi kodla üretilir; ölçüler 1920x1080 tasarım birimi, dokular 2 kat çözünürlüktedir.
    /// </summary>
    internal static class ShopArt
    {
        private const int Scale = 2;

        private static readonly Dictionary<int, Sprite> cache = new Dictionary<int, Sprite>();

        /// <summary>Dört köşesi yuvarlak, beyaz, 9 parçalı sprite (rengi Image.color verir).</summary>
        public static Sprite Round(int radius) => Rounded(radius, false);

        /// <summary>Yalnızca üst köşeleri yuvarlak olan sürüm (sekmeler, kart başlıkları).</summary>
        public static Sprite RoundTop(int radius) => Rounded(radius, true);

        private static Sprite Rounded(int radius, bool topOnly)
        {
            int key = radius * 2 + (topOnly ? 1 : 0);
            if (cache.TryGetValue(key, out var sp) && sp != null) return sp;

            int r = radius * Scale;
            int n = r * 2 + 4;
            var px = new Color[n * n];
            float half = n * 0.5f;
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float a = 1f;
                    if (!topOnly || y >= half)
                    {
                        float dx = Mathf.Max(Mathf.Abs(x + 0.5f - half) - (half - r), 0f);
                        float dy = Mathf.Max(Mathf.Abs(y + 0.5f - half) - (half - r), 0f);
                        a = Mathf.Clamp01(r + 0.5f - Mathf.Sqrt(dx * dx + dy * dy));
                    }
                    px[y * n + x] = new Color(1f, 1f, 1f, a);
                }
            }
            sp = Make(px, n, n, Vector4.one * (r + 1), false);
            cache[key] = sp;
            return sp;
        }

        /// <summary>Yumuşak gölge; kenarları 60 birimde sıfıra iner.</summary>
        public static Sprite SoftShadow()
        {
            const int n = 128;
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f - n * 0.5f) / (n * 0.5f);
                    float dy = (y + 0.5f - n * 0.5f) / (n * 0.5f);
                    float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                    px[y * n + x] = new Color(1f, 1f, 1f, a * a * (3f - 2f * a));
                }
            }
            return Make(px, n, n, Vector4.one * (n / 2 - 1));
        }

        /// <summary>Detay kartının üstündeki gökyüzü, tepeler, nehir ve bayraklı delik.</summary>
        public static Sprite Diorama(int width, int height, int topRadius)
        {
            float s = Mathf.Max(width / 470f, height / 178f);
            var p = new Painter(width, height) { Zoom = s, Offset = new Vector2((width - 470f * s) * 0.5f, (height - 178f * s) * 0.5f) };
            p.Fill("M-5 -5 L475 -5 L475 183 L-5 183", "#bfe3ef");
            p.Ellipse(392, 54, 30, 30, Hex("#ffe28a"));
            p.Fill("M0 110 C80 80 160 96 240 88 C330 80 400 94 470 84 L475 183 L-5 183", "#8cc46a");
            p.Fill("M0 140 C110 118 220 132 330 124 C400 119 440 128 470 124 L475 183 L-5 183", "#6aa94c");
            p.Fill("M40 183 C120 150 220 160 300 146 C360 136 420 150 475 142 L475 183", "#5fb3d6");
            p.Fill("M20 112 L36 66 L52 112", "#2f7a45");
            p.Fill("M44 116 L62 62 L80 116", "#2f7a45");
            p.Fill("M420 104 L434 64 L448 104", "#2f7a45");
            p.Line(370, 118, 370, 70, 3, Hex("#3b3b3b"));
            p.Fill("M371 70 L392 77 L371 84", "#d4482a");
            return p.ToSprite(topRadius);
        }

        /// <summary>Başlıktaki bayrak amblemi.</summary>
        public static Sprite Flag()
        {
            var p = new Painter(34, 34);
            p.Ellipse(17, 30, 9, 2.5f, new Color(0.09f, 0.24f, 0.17f, 0.35f));
            p.Line(11, 30, 11, 5, 3, Hex("#173d2c"));
            p.Fill("M12 5 L27 10 L12 15", "#d4482a");
            return p.ToSprite(0);
        }

        /// <summary>Seçili ürün kartının köşesindeki tikli kurdele.</summary>
        public static Sprite Ribbon()
        {
            var p = new Painter(30, 38);
            p.Fill("M0 0 L30 0 L30 38 L15 29.6 L0 38", "#d4482a");
            p.Line(9, 14, 13, 18, 3, Color.white);
            p.Line(13, 18, 21, 9, 3, Color.white);
            return p.ToSprite(0);
        }

        public static Sprite Cross()
        {
            var p = new Painter(20, 20);
            p.Line(4, 4, 16, 16, 3.5f, Color.white);
            p.Line(16, 4, 4, 16, 3.5f, Color.white);
            return p.ToSprite(0);
        }

        /// <summary>"#rrggbb" → renk.</summary>
        public static Color Hex(string html)
        {
            int v = int.Parse(html.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return new Color32((byte)(v >> 16), (byte)(v >> 8), (byte)v, 255);
        }

        private static Sprite Make(Color[] px, int w, int h, Vector4 border, bool mips = true)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, mips)
            {
                filterMode = FilterMode.Trilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            tex.SetPixels(px);
            tex.Apply(mips, true);
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f * Scale, 0, SpriteMeshType.FullRect, border);
        }

        /// <summary>Kenarları yumuşatılmış küçük çokgen boyayıcı (sol üst köşe 0,0).</summary>
        private class Painter
        {
            private const int Sub = 4;

            public float Zoom = 1f;
            public Vector2 Offset;

            private readonly int w, h;
            private readonly Color[] px;

            public Painter(int width, int height)
            {
                w = width * Scale;
                h = height * Scale;
                px = new Color[w * h];
            }

            public void Fill(string path, string color) => Polygon(Parse(path), Hex(color));

            public void Ellipse(float cx, float cy, float rx, float ry, Color c)
            {
                var pts = new List<Vector2>();
                for (int i = 0; i < 48; i++)
                {
                    float a = i * Mathf.PI * 2f / 48f;
                    pts.Add(new Vector2(cx + Mathf.Cos(a) * rx, cy + Mathf.Sin(a) * ry));
                }
                Polygon(pts, c);
            }

            /// <summary>Uçları yuvarlak kalın çizgi.</summary>
            public void Line(float x1, float y1, float x2, float y2, float thickness, Color c)
            {
                float dir = Mathf.Atan2(y2 - y1, x2 - x1);
                var pts = new List<Vector2>();
                for (int i = 0; i <= 25; i++)
                {
                    bool first = i <= 12;
                    float a = dir + Mathf.PI * 0.5f + Mathf.PI * (first ? i : i - 1) / 12f;
                    Vector2 at = first ? new Vector2(x1, y1) : new Vector2(x2, y2);
                    pts.Add(at + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (thickness * 0.5f));
                }
                Polygon(pts, c);
            }

            private void Polygon(List<Vector2> pts, Color c)
            {
                for (int i = 0; i < pts.Count; i++) pts[i] = (pts[i] * Zoom + Offset) * Scale;

                var cover = new float[w];
                var hits = new List<float>();
                for (int row = 0; row < h; row++)
                {
                    System.Array.Clear(cover, 0, w);
                    bool any = false;
                    for (int s = 0; s < Sub; s++)
                    {
                        float y = row + (s + 0.5f) / Sub;
                        hits.Clear();
                        for (int i = 0; i < pts.Count; i++)
                        {
                            Vector2 a = pts[i], b = pts[(i + 1) % pts.Count];
                            if (a.y <= y == b.y <= y) continue;
                            hits.Add(a.x + (y - a.y) / (b.y - a.y) * (b.x - a.x));
                        }
                        hits.Sort();
                        for (int i = 0; i + 1 < hits.Count; i += 2)
                        {
                            float x0 = Mathf.Max(hits[i], 0f), x1 = Mathf.Min(hits[i + 1], w);
                            for (int x = (int)x0; x < x1; x++)
                            {
                                cover[x] += (Mathf.Min(x + 1f, x1) - Mathf.Max(x, x0)) / Sub;
                                any = true;
                            }
                        }
                    }
                    if (!any) continue;

                    int line = (h - 1 - row) * w;
                    for (int x = 0; x < w; x++)
                    {
                        float src = Mathf.Clamp01(cover[x]) * c.a;
                        if (src <= 0f) continue;
                        Color d = px[line + x];
                        float alpha = src + d.a * (1f - src);
                        float k = src / alpha;
                        px[line + x] = new Color(Mathf.Lerp(d.r, c.r, k), Mathf.Lerp(d.g, c.g, k), Mathf.Lerp(d.b, c.b, k), alpha);
                    }
                }
            }

            /// <summary>Büyük harfli M, L ve C komutlarını okur (SVG yolu).</summary>
            private static List<Vector2> Parse(string path)
            {
                string spaced = path.Replace("M", " M ").Replace("L", " L ").Replace("C", " C ");
                var tok = spaced.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
                var pts = new List<Vector2>();
                int i = 0;
                string cmd = "M";
                Vector2 Next() => new Vector2(
                    float.Parse(tok[i++], CultureInfo.InvariantCulture),
                    float.Parse(tok[i++], CultureInfo.InvariantCulture));
                while (i < tok.Length)
                {
                    if (tok[i] == "M" || tok[i] == "L" || tok[i] == "C") { cmd = tok[i++]; continue; }
                    if (cmd != "C") { pts.Add(Next()); continue; }
                    Vector2 a = pts[pts.Count - 1], b = Next(), c = Next(), d = Next();
                    for (int k = 1; k <= 16; k++)
                    {
                        float t = k / 16f, u = 1f - t;
                        pts.Add(a * (u * u * u) + b * (3f * u * u * t) + c * (3f * u * t * t) + d * (t * t * t));
                    }
                }
                return pts;
            }

            public Sprite ToSprite(int topRadius)
            {
                int r = topRadius * Scale;
                for (int y = 0; y < r; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        float dx = Mathf.Max(r - (x + 0.5f), x + 0.5f - (w - r), 0f);
                        float dy = r - (y + 0.5f);
                        px[(h - 1 - y) * w + x].a *= Mathf.Clamp01(r + 0.5f - Mathf.Sqrt(dx * dx + dy * dy));
                    }
                }
                return Make(px, w, h, Vector4.zero);
            }
        }
    }

    /// <summary>Yuvarlak köşeli kesik çizgi: golf çantasındaki dikiş gibi.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    internal class StitchBorder : MaskableGraphic
    {
        public float radius = 20f;
        public float thickness = 2f;
        public float dash = 8f;
        public float gap = 6f;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r = GetPixelAdjustedRect();
            float h = thickness * 0.5f;
            r = new Rect(r.x + h, r.y + h, r.width - thickness, r.height - thickness);
            float rad = Mathf.Min(radius, r.width * 0.5f, r.height * 0.5f);

            var path = new List<Vector2>();
            var centers = new[]
            {
                new Vector2(r.xMax - rad, r.yMax - rad), new Vector2(r.xMin + rad, r.yMax - rad),
                new Vector2(r.xMin + rad, r.yMin + rad), new Vector2(r.xMax - rad, r.yMin + rad)
            };
            for (int c = 0; c < 4; c++)
            {
                for (int i = 0; i <= 8; i++)
                {
                    float a = (c + i / 8f) * Mathf.PI * 0.5f;
                    path.Add(centers[c] + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * rad);
                }
            }
            path.Add(path[0]);

            float total = 0f;
            for (int i = 1; i < path.Count; i++) total += Vector2.Distance(path[i - 1], path[i]);
            float step = total / Mathf.Max(1, Mathf.Round(total / (dash + gap))); // son dikiş ilkine tam otursun
            float on = step * dash / (dash + gap);

            float at = 0f;
            for (int i = 1; i < path.Count; i++)
            {
                Vector2 a = path[i - 1], b = path[i];
                float len = Vector2.Distance(a, b);
                if (len < 0.001f) continue;
                Vector2 dir = (b - a) / len;
                for (float s = Mathf.Floor(at / step) * step; s < at + len; s += step)
                {
                    float from = Mathf.Max(s, at) - at, to = Mathf.Min(s + on, at + len) - at;
                    if (to > from) Quad(vh, a + dir * from, a + dir * to, dir);
                }
                at += len;
            }
        }

        private void Quad(VertexHelper vh, Vector2 a, Vector2 b, Vector2 dir)
        {
            Vector2 n = new Vector2(-dir.y, dir.x) * (thickness * 0.5f);
            int i = vh.currentVertCount;
            vh.AddVert(a - n, color, Vector2.zero);
            vh.AddVert(a + n, color, Vector2.zero);
            vh.AddVert(b + n, color, Vector2.zero);
            vh.AddVert(b - n, color, Vector2.zero);
            vh.AddTriangle(i, i + 1, i + 2);
            vh.AddTriangle(i, i + 2, i + 3);
        }
    }

    /// <summary>Fare kartın üstündeyken ürün resmi hafifçe kalkıp döner.</summary>
    internal class ShopCardHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public RectTransform icon;
        private Vector2 basePos;
        private bool over;
        private float k;

        private void Start() => basePos = icon.anchoredPosition;

        private void OnDisable()
        {
            over = false;
            if (k <= 0f) return;
            k = 0f;
            Apply();
        }

        public void OnPointerEnter(PointerEventData e) => over = true;
        public void OnPointerExit(PointerEventData e) => over = false;

        private void Update()
        {
            float target = over ? 1f : 0f;
            if (Mathf.Approximately(k, target)) return;
            k = Mathf.MoveTowards(k, target, Time.unscaledDeltaTime * 6f);
            Apply();
        }

        private void Apply()
        {
            icon.anchoredPosition = basePos + new Vector2(0f, 5f * k);
            icon.localRotation = Quaternion.Euler(0f, 0f, 3f * k);
        }
    }
}
