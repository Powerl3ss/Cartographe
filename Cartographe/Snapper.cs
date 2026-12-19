using System;
using System.Collections.Generic;
using System.Numerics;

namespace Cartographe;

/// <summary>Un rectangle à l'écran, en pixels.</summary>
public readonly record struct Box(Vector2 Min, Vector2 Max)
{
    public Vector2 Size => Max - Min;
    public Vector2 Center => (Min + Max) / 2f;
    public static Box At(Vector2 pos, Vector2 size) => new(pos, pos + size);
    public bool Contains(Vector2 p) => p.X >= Min.X && p.X < Max.X && p.Y >= Min.Y && p.Y < Max.Y;
}

/// <summary>Un repère tracé pendant le déplacement : la ligne sur laquelle la fenêtre vient de s'aligner.</summary>
public readonly record struct Guide(Vector2 From, Vector2 To);

public sealed class SnapOptions
{
    /// <summary>Taille d'un carreau de la grille, 0 pour placer librement.</summary>
    public float Grid { get; init; }

    /// <summary>Distance d'attraction des bords, 0 pour couper l'aimantation.</summary>
    public float Magnet { get; init; }

    /// <summary>Écart laissé entre deux fenêtres posées côte à côte.</summary>
    public float Gap { get; init; }

    public bool ToScreen { get; init; } = true;
    public bool ToCenter { get; init; } = true;
    public bool ToWindows { get; init; } = true;
}

public sealed record SnapResult(Vector2 Pos, IReadOnlyList<Guide> Guides);

/// <summary>
/// Calcul de la position d'une fenêtre déplacée, axe par axe. Un bord proche d'un repère (bord ou milieu de
/// l'écran, bord d'une autre fenêtre) l'emporte : la fenêtre s'y colle et le repère s'affiche. Sinon, avec la
/// grille, le bord le plus proche d'une ligne de la grille s'y cale. La fenêtre reste toujours dans l'écran.
/// </summary>
public static class Snapper
{
    private readonly record struct Candidate(float Pos, float Line, float SpanMin, float SpanMax);

    public static SnapResult Snap(Vector2 raw, Vector2 size, Box screen, IReadOnlyList<Box> others, SnapOptions o)
    {
        var guides = new List<Guide>();
        var x = Axis(raw.X, size.X, raw.Y, size.Y, screen.Min.X, screen.Max.X, screen.Min.Y, screen.Max.Y,
                     others, o, horizontal: true, out var gx);
        var y = Axis(raw.Y, size.Y, raw.X, size.X, screen.Min.Y, screen.Max.Y, screen.Min.X, screen.Max.X,
                     others, o, horizontal: false, out var gy);
        if (gx is { } a) guides.Add(new Guide(new Vector2(a.Line, a.SpanMin), new Vector2(a.Line, a.SpanMax)));
        if (gy is { } b) guides.Add(new Guide(new Vector2(b.SpanMin, b.Line), new Vector2(b.SpanMax, b.Line)));
        return new SnapResult(new Vector2(x, y), guides);
    }

    /// <summary>
    /// Un axe : <paramref name="pos"/> et <paramref name="len"/> le long de l'axe, <paramref name="cross"/> et
    /// <paramref name="crossLen"/> sur l'autre (pour savoir si deux fenêtres se font face et tracer le repère).
    /// </summary>
    private static float Axis(float pos, float len, float cross, float crossLen, float lo, float hi, float crossLo, float crossHi,
                              IReadOnlyList<Box> others, SnapOptions o, bool horizontal, out Candidate? guide)
    {
        guide = null;
        var best = float.MaxValue;
        Candidate? pick = null;

        void Offer(float candidate, float line, float spanMin, float spanMax)
        {
            var d = MathF.Abs(candidate - pos);
            if (d <= o.Magnet && d < best - 0.01f)
            {
                best = d;
                pick = new Candidate(candidate, line, spanMin, spanMax);
            }
        }

        if (o.Magnet > 0f)
        {
            if (o.ToScreen)
            {
                Offer(lo, lo, crossLo, crossHi);
                Offer(hi - len, hi, crossLo, crossHi);
            }
            if (o.ToCenter)
            {
                var mid = (lo + hi) / 2f;
                Offer(mid - len / 2f, mid, crossLo, crossHi);
            }
            if (o.ToWindows)
            {
                foreach (var other in others)
                {
                    var oLo = horizontal ? other.Min.X : other.Min.Y;
                    var oHi = horizontal ? other.Max.X : other.Max.Y;
                    var oCrossLo = horizontal ? other.Min.Y : other.Min.X;
                    var oCrossHi = horizontal ? other.Max.Y : other.Max.X;
                    var spanMin = MathF.Min(cross, oCrossLo);
                    var spanMax = MathF.Max(cross + crossLen, oCrossHi);

                    // Alignements : mêmes bords, même milieu, où que soit l'autre fenêtre.
                    Offer(oLo, oLo, spanMin, spanMax);
                    Offer(oHi - len, oHi, spanMin, spanMax);
                    Offer((oLo + oHi) / 2f - len / 2f, (oLo + oHi) / 2f, spanMin, spanMax);

                    // Côte à côte, avec l'écart choisi : seulement si les deux fenêtres se font face.
                    var facing = cross < oCrossHi + o.Magnet && cross + crossLen > oCrossLo - o.Magnet;
                    if (facing)
                    {
                        Offer(oHi + o.Gap, oHi + o.Gap / 2f, spanMin, spanMax);
                        Offer(oLo - o.Gap - len, oLo - o.Gap / 2f, spanMin, spanMax);
                    }
                }
            }
        }

        float result;
        if (pick is { } p)
        {
            result = p.Pos;
            guide = p;
        }
        else if (o.Grid >= 1f)
        {
            // Le bord le plus proche d'une ligne de la grille s'y cale ; la grille part du coin de l'écran.
            var start = MathF.Round((pos - lo) / o.Grid) * o.Grid + lo;
            var end = MathF.Round((pos + len - lo) / o.Grid) * o.Grid + lo - len;
            result = MathF.Abs(start - pos) <= MathF.Abs(end - pos) ? start : end;
        }
        else
        {
            result = pos;
        }

        // Toujours visible : une fenêtre plus grande que l'écran reste collée au bord de départ.
        if (result + len > hi) result = hi - len;
        if (result < lo) result = lo;
        return MathF.Round(result);
    }

    /// <summary>
    /// Replace une position enregistrée sur un écran d'une autre taille. Sur chaque axe, une fenêtre du premier tiers
    /// garde sa distance au bord de départ, une du dernier tiers sa distance au bord de fin, une du milieu sa
    /// position relative. Les positions sont relatives au coin de l'écran.
    /// </summary>
    public static Vector2 Remap(Vector2 pos, Vector2 size, Vector2 saved, Vector2 current)
    {
        static float One(float p, float len, float s, float c)
        {
            if (s <= 0f || MathF.Abs(s - c) < 0.5f) return p;
            var center = (p + len / 2f) / s;
            if (center < 1f / 3f) return p;
            if (center > 2f / 3f) return p + (c - s);
            return center * c - len / 2f;
        }

        return new Vector2(MathF.Round(One(pos.X, size.X, saved.X, current.X)), MathF.Round(One(pos.Y, size.Y, saved.Y, current.Y)));
    }
}
