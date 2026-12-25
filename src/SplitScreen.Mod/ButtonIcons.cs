using System;
using UnityEngine;

namespace SplitScreenTimeAttack;

/// <summary>
/// Generates crisp anti-aliased procedural button icons (PlayStation Circle/Cross/Square/Triangle,
/// Xbox A/B/X/Y circles, rounded pill badges, and left/right arrows) with zero external assets.
/// </summary>
internal static class ButtonIcons
{
    public enum IconKind
    {
        None,
        PsCircle,
        PsCross,
        PsSquare,
        PsTriangle,
        XboxA,
        XboxB,
        XboxX,
        XboxY,
        Pill,
        ArrowsLR
    }

    private static Sprite _psCircle;
    private static Sprite _psCross;
    private static Sprite _psSquare;
    private static Sprite _psTriangle;
    private static Sprite _xboxCircle;
    private static Sprite _pill;
    private static Sprite _arrowsLR;

    public static Sprite GetSprite(IconKind kind)
    {
        return kind switch
        {
            IconKind.PsCircle => _psCircle ??= MakePsCircle(),
            IconKind.PsCross => _psCross ??= MakePsCross(),
            IconKind.PsSquare => _psSquare ??= MakePsSquare(),
            IconKind.PsTriangle => _psTriangle ??= MakePsTriangle(),
            IconKind.XboxA or IconKind.XboxB or IconKind.XboxX or IconKind.XboxY => _xboxCircle ??= MakeSolidCircle(),
            IconKind.Pill => _pill ??= MakeRoundedPill(),
            IconKind.ArrowsLR => _arrowsLR ??= MakeArrowsLR(),
            _ => null
        };
    }

    public static Color GetTint(IconKind kind)
    {
        return kind switch
        {
            IconKind.XboxA => new Color(0.22f, 0.72f, 0.36f, 1f),
            IconKind.XboxB => new Color(0.88f, 0.27f, 0.27f, 1f),
            IconKind.XboxX => new Color(0.23f, 0.55f, 0.91f, 1f),
            IconKind.XboxY => new Color(0.92f, 0.74f, 0.16f, 1f),
            IconKind.Pill => new Color(0.26f, 0.31f, 0.42f, 1f),
            _ => Color.white
        };
    }

    public static IconKind Resolve(string rawLabel, out string textOverlay, out Color textColor)
    {
        textOverlay = "";
        textColor = Color.white;
        if (string.IsNullOrWhiteSpace(rawLabel))
        {
            textOverlay = "A";
            textColor = Color.white;
            return IconKind.Pill;
        }

        string lower = rawLabel.Trim().ToLowerInvariant();

        // PlayStation buttons
        if (lower.Contains("circle") || lower == "cirkel" || lower == "o")
            return IconKind.PsCircle;
        if (lower.Contains("cross") || lower.Contains("kryss"))
            return IconKind.PsCross;
        if (lower.Contains("square") || lower.Contains("fyrkant"))
            return IconKind.PsSquare;
        if (lower.Contains("triangle") || lower.Contains("triangel"))
            return IconKind.PsTriangle;

        // Xbox / Nintendo face buttons
        if (lower == "a" || lower == "button a" || lower == "a button" || lower == "south")
        {
            textOverlay = "A";
            textColor = Color.white;
            return IconKind.XboxA;
        }
        if (lower == "b" || lower == "button b" || lower == "b button" || lower == "east")
        {
            textOverlay = "B";
            textColor = Color.white;
            return IconKind.XboxB;
        }
        if (lower == "x" || lower == "button x" || lower == "x button" || lower == "west")
        {
            textOverlay = "X";
            textColor = Color.white;
            return IconKind.XboxX;
        }
        if (lower == "y" || lower == "button y" || lower == "y button" || lower == "north")
        {
            textOverlay = "Y";
            textColor = new Color(0.08f, 0.08f, 0.08f, 1f);
            return IconKind.XboxY;
        }

        // Compact readable pills for bumpers, triggers, system buttons, and keyboard keys
        string shortLbl = lower switch
        {
            "options" => "OPT",
            "share" => "SHR",
            "create" => "CRT",
            "touchpad" or "touch pad" => "PAD",
            "start" => "STR",
            "select" or "back" or "view" => "SEL",
            "return" or "enter" => "ENT",
            "escape" => "ESC",
            "space" or "spacebar" => "SPC",
            "backspace" => "DEL",
            "left shift" or "right shift" or "shift" => "SHF",
            "left bumper" => "LB",
            "right bumper" => "RB",
            "left trigger" => "LT",
            "right trigger" => "RT",
            "left shoulder" => "L1",
            "right shoulder" => "R1",
            _ => rawLabel.Trim().ToUpperInvariant()
        };
        if (shortLbl.Length > 4)
            shortLbl = shortLbl.Substring(0, 4);
        textOverlay = shortLbl;
        return IconKind.Pill;
    }

    private const int Size = 64;

    private static Sprite Finalize(Texture2D tex)
    {
        tex.filterMode = FilterMode.Bilinear;
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.Apply(false, true);
        return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
    }

    private static Color BlendOver(Color dst, Color src, float alpha)
    {
        float a = Mathf.Clamp01(alpha) * src.a;
        return new Color(
            Mathf.Lerp(dst.r, src.r, a),
            Mathf.Lerp(dst.g, src.g, a),
            Mathf.Lerp(dst.b, src.b, a),
            Mathf.Max(dst.a, a));
    }

    private static float SmoothCoverage(float dist, float edge = 1.5f)
    {
        return Mathf.Clamp01(0.5f - dist / edge);
    }

    private static float DistToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(0.0001f, Vector2.Dot(ab, ab)));
        return Vector2.Distance(p, a + ab * t);
    }

    private static Texture2D MakeBaseCircle(out Color[] pixels, Color fill)
    {
        var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
        pixels = new Color[Size * Size];
        Vector2 center = new(Size * 0.5f, Size * 0.5f);
        float radius = Size * 0.45f;
        float border = Size * 0.415f;
        Color rim = new(0.95f, 0.96f, 0.99f, 0.25f);

        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), center);
                float outer = SmoothCoverage(d - radius);
                Color c = new(fill.r, fill.g, fill.b, fill.a * outer);
                float rimCov = SmoothCoverage(Mathf.Abs(d - border) - 1.2f);
                if (outer > 0.01f && rimCov > 0.01f)
                    c = BlendOver(c, rim, rimCov);
                pixels[y * Size + x] = c;
            }
        }
        return tex;
    }

    private static Sprite MakeSolidCircle()
    {
        var tex = MakeBaseCircle(out Color[] pixels, Color.white);
        tex.SetPixels(pixels);
        return Finalize(tex);
    }

    private static Sprite MakePsCircle()
    {
        Color dark = new(0.11f, 0.13f, 0.18f, 1f);
        Color red = new(1.00f, 0.36f, 0.36f, 1f);
        var tex = MakeBaseCircle(out Color[] pixels, dark);
        Vector2 center = new(Size * 0.5f, Size * 0.5f);

        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), center);
                float glyph = SmoothCoverage(Mathf.Abs(d - 14.5f) - 3.0f);
                if (glyph > 0.01f)
                    pixels[y * Size + x] = BlendOver(pixels[y * Size + x], red, glyph);
            }
        }
        tex.SetPixels(pixels);
        return Finalize(tex);
    }

    private static Sprite MakePsCross()
    {
        Color dark = new(0.11f, 0.13f, 0.18f, 1f);
        Color blue = new(0.38f, 0.72f, 1.00f, 1f);
        var tex = MakeBaseCircle(out Color[] pixels, dark);
        Vector2 c = new(Size * 0.5f, Size * 0.5f);
        const float r = 13.5f;

        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                Vector2 p = new(x + 0.5f, y + 0.5f);
                float d1 = DistToSegment(p, c + new Vector2(-r, -r), c + new Vector2(r, r));
                float d2 = DistToSegment(p, c + new Vector2(-r, r), c + new Vector2(r, -r));
                float glyph = SmoothCoverage(Mathf.Min(d1, d2) - 3.2f);
                if (glyph > 0.01f)
                    pixels[y * Size + x] = BlendOver(pixels[y * Size + x], blue, glyph);
            }
        }
        tex.SetPixels(pixels);
        return Finalize(tex);
    }

    private static Sprite MakePsSquare()
    {
        Color dark = new(0.11f, 0.13f, 0.18f, 1f);
        Color pink = new(0.96f, 0.50f, 0.82f, 1f);
        var tex = MakeBaseCircle(out Color[] pixels, dark);
        Vector2 c = new(Size * 0.5f, Size * 0.5f);
        const float r = 13.0f;

        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                Vector2 p = new(x + 0.5f, y + 0.5f);
                float d = Mathf.Min(
                    Mathf.Min(DistToSegment(p, c + new Vector2(-r, -r), c + new Vector2(r, -r)),
                              DistToSegment(p, c + new Vector2(r, -r), c + new Vector2(r, r))),
                    Mathf.Min(DistToSegment(p, c + new Vector2(r, r), c + new Vector2(-r, r)),
                              DistToSegment(p, c + new Vector2(-r, r), c + new Vector2(-r, -r))));
                float glyph = SmoothCoverage(d - 2.9f);
                if (glyph > 0.01f)
                    pixels[y * Size + x] = BlendOver(pixels[y * Size + x], pink, glyph);
            }
        }
        tex.SetPixels(pixels);
        return Finalize(tex);
    }

    private static Sprite MakePsTriangle()
    {
        Color dark = new(0.11f, 0.13f, 0.18f, 1f);
        Color green = new(0.32f, 0.88f, 0.58f, 1f);
        var tex = MakeBaseCircle(out Color[] pixels, dark);
        Vector2 c = new(Size * 0.5f, Size * 0.5f - 1.5f);
        Vector2 top = c + new Vector2(0f, 15.5f);
        Vector2 bl = c + new Vector2(-15.0f, -10.5f);
        Vector2 br = c + new Vector2(15.0f, -10.5f);

        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                Vector2 p = new(x + 0.5f, y + 0.5f);
                float d = Mathf.Min(
                    DistToSegment(p, top, bl),
                    Mathf.Min(DistToSegment(p, bl, br), DistToSegment(p, br, top)));
                float glyph = SmoothCoverage(d - 2.9f);
                if (glyph > 0.01f)
                    pixels[y * Size + x] = BlendOver(pixels[y * Size + x], green, glyph);
            }
        }
        tex.SetPixels(pixels);
        return Finalize(tex);
    }

    private static Sprite MakeRoundedPill()
    {
        const int w = 96;
        const int h = 48;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        var pixels = new Color[w * h];
        const float r = 12f;

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float dx = Mathf.Max(0f, Mathf.Abs(x + 0.5f - w * 0.5f) - (w * 0.5f - r - 2f));
                float dy = Mathf.Max(0f, Mathf.Abs(y + 0.5f - h * 0.5f) - (h * 0.5f - r - 2f));
                float d = Mathf.Sqrt(dx * dx + dy * dy) - r;
                float a = SmoothCoverage(d);
                pixels[y * w + x] = new Color(1f, 1f, 1f, a);
            }
        }
        tex.SetPixels(pixels);
        tex.filterMode = FilterMode.Bilinear;
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.Apply(false, true);
        return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(14, 14, 14, 14));
    }

    private static Sprite MakeArrowsLR()
    {
        const int w = 64;
        const int h = 36;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        var pixels = new Color[w * h];
        Color gold = new(1f, 0.85f, 0.22f, 1f);
        float cy = h * 0.5f;

        // Crisp left & right filled chevrons
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float px = x + 0.5f;
                float py = y + 0.5f;
                float dy = Mathf.Abs(py - cy);

                // Left triangle: tip at x=8, base at x=22
                float leftCov = 0f;
                if (px >= 7f && px <= 23f)
                {
                    float halfH = (px - 8f) * 0.82f;
                    leftCov = SmoothCoverage(dy - halfH, 1.2f) * SmoothCoverage(8f - px, 1.2f) * SmoothCoverage(px - 22f, 1.2f);
                }

                // Right triangle: base at x=42, tip at x=56
                float rightCov = 0f;
                if (px >= 41f && px <= 57f)
                {
                    float halfH = (56f - px) * 0.82f;
                    rightCov = SmoothCoverage(dy - halfH, 1.2f) * SmoothCoverage(px - 56f, 1.2f) * SmoothCoverage(42f - px, 1.2f);
                }

                float a = Mathf.Max(leftCov, rightCov);
                pixels[y * w + x] = new Color(gold.r, gold.g, gold.b, a);
            }
        }
        tex.SetPixels(pixels);
        return Finalize(tex);
    }
}
