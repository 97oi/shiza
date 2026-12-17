using UnityEngine;

namespace Schizophasia
{
    internal static class HorrorImages
    {
        internal enum Kind { Damp, Mold, Cracks, Dirt, Insect, Eye, Pupil, SoftEye }

        internal static Texture2D Create(Kind kind)
        {
            const int size = 128;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true);
            texture.name = kind.ToString();
            texture.wrapMode = TextureWrapMode.Clamp;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var p = new Vector2((x + .5f) * 2 / size - 1, (y + .5f) * 2 / size - 1);
                pixels[y * size + x] = Pixel(kind, p);
            }
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }

        private static Color Pixel(Kind kind, Vector2 p)
        {
            if (kind == Kind.SoftEye)
            {
                var sum = Color.clear;
                float weight = 0f;
                for (int x = -2; x <= 2; x++)
                for (int y = -2; y <= 2; y++)
                {
                    Vector2 sample = p + new Vector2(x, y) * .075f;
                    Color baseEye = Pixel(Kind.Eye, sample);
                    Vector2 irisPoint = sample / .29f;
                    Color iris = Pixel(Kind.Pupil, irisPoint);
                    iris.a *= baseEye.a;
                    Color combined = Color.Lerp(baseEye, iris, iris.a);
                    combined.a = baseEye.a;
                    float amount = Mathf.Exp(-(x * x + y * y) / 3f);
                    sum += combined * amount;
                    weight += amount;
                }
                return sum / weight;
            }
            float radius = p.magnitude;
            if (kind == Kind.Pupil)
            {
                float shine = Mathf.Clamp01(1 - Vector2.Distance(p, new Vector2(.26f, .29f)) * 4);
                float fibers = Mathf.PerlinNoise(3 + Mathf.Atan2(p.y, p.x) * 13, radius * 2);
                float iris = Mathf.SmoothStep(0, 1, (radius - .35f) * 7) *
                    Mathf.Clamp01((1 - radius) * 6) * (.04f + .16f * fibers);
                return new Color(.012f + iris + shine * .53f, .009f + iris * .64f + shine * .51f,
                    .007f + iris * .43f + shine * .49f,
                    Mathf.Clamp01((1 - radius) * 14));
            }
            if (kind == Kind.Eye)
            {
                float lid = Mathf.Max(0, .66f * (1 - p.x * p.x) - Mathf.Abs(p.y));
                float vein = Mathf.PerlinNoise(p.x * 21 + 9, p.y * 17 + 7);
                float light = Mathf.Clamp01(lid * 4) * (.09f + vein * .20f);
                return new Color(.048f + light, .023f + light * .69f, .020f + light * .58f,
                    Mathf.Clamp01(lid * 21) * .96f);
            }
            if (kind == Kind.Insect)
            {
                float shell = new Vector2(p.x / .36f, (p.y + .08f) / .77f).magnitude;
                float leg = 0;
                for (int n = 0; n < 3; n++)
                {
                    float h = -.47f + n * .36f;
                    leg = Mathf.Max(leg, Line(new Vector2(Mathf.Abs(p.x), p.y), new Vector2(.22f, h),
                        new Vector2(.86f - .1f * n, h + .28f - .1f * n), .024f));
                }
                float antenna = Line(new Vector2(Mathf.Abs(p.x), p.y), new Vector2(.12f, .49f),
                    new Vector2(.54f, .97f), .015f);
                float tone = Mathf.Max(0, 1 - shell) * (.10f + .07f * Mathf.Abs(p.x * 3));
                return new Color(.16f + tone, .085f + tone * .48f, .045f + tone * .24f,
                    Mathf.Max(Mathf.Clamp01((1 - shell) * 14), Mathf.Max(leg, antenna)));
            }

            float edge = Mathf.Clamp01((1 - radius) * 2.6f);
            float coarse = Mathf.PerlinNoise(4 + p.x * 3, 5 + p.y * 4);
            float grain = Mathf.PerlinNoise(23 + p.x * 31, 41 + p.y * 23);
            if (kind == Kind.Damp)
                return new Color(.24f, .28f, .24f, edge * coarse * (.31f + grain * .3f));
            if (kind == Kind.Mold)
                return new Color(.13f, .19f + grain * .13f, .11f, edge * Mathf.Clamp01((coarse + grain - .76f) * 2.8f));
            if (kind == Kind.Dirt)
                return new Color(.12f + grain * .17f, .10f + grain * .09f, .07f, edge * Mathf.Clamp01((coarse + grain - .57f) * 1.5f));
            float branches = Mathf.Abs(Mathf.Sin(p.x * 13 + coarse * 7) + Mathf.Sin(p.y * 9 + coarse * 4));
            return new Color(.12f, .105f, .08f, edge * Mathf.Clamp01((.12f - branches) * 15));
        }

        private static float Line(Vector2 p, Vector2 a, Vector2 b, float width)
        {
            Vector2 v = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, v) / v.sqrMagnitude);
            return Mathf.Clamp01(1 - Vector2.Distance(p, a + v * t) / width);
        }
    }
}
