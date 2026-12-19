using System;
using System.Collections.Generic;
using System.Numerics;
using Cartographe;

var failures = 0;
var checks = 0;

void Check(string name, bool ok, string detail = "")
{
    checks++;
    if (ok) return;
    failures++;
    Console.WriteLine($"ÉCHEC : {name} {detail}");
}

void Near(string name, Vector2 actual, Vector2 expected) =>
    Check(name, Vector2.Distance(actual, expected) < 0.01f, $"(obtenu {actual}, attendu {expected})");

var screen = new Box(Vector2.Zero, new Vector2(1920, 1080));
var none = new List<Box>();
var size = new Vector2(300, 200);
var grid = new SnapOptions { Grid = 16, Magnet = 0 };
var magnet = new SnapOptions { Grid = 16, Magnet = 10, Gap = 6 };
var free = new SnapOptions { Grid = 0, Magnet = 0 };

// --- Grille ---
// 300 × 200 ne tombe pas juste sur la grille : chaque bord peut se caler, le plus proche l'emporte.
Near("grille : le bord le plus proche", Snapper.Snap(new Vector2(37, 70), size, screen, none, grid).Pos, new Vector2(36, 72));
Near("grille : carreaux entiers", Snapper.Snap(new Vector2(41, 73), new Vector2(320, 192), screen, none, grid).Pos, new Vector2(48, 80));
// Largeur 300 : le bord droit (x + 300) d'une fenêtre à 470 tombe à 770, à 2 px de la ligne 768 ; le gauche est à 6 px de 464.
Near("grille : le bord droit peut l'emporter", Snapper.Snap(new Vector2(470, 64), size, screen, none, grid).Pos, new Vector2(468, 64));
Near("libre : position gardée", Snapper.Snap(new Vector2(37.2f, 70.6f), size, screen, none, free).Pos, new Vector2(37, 71));

// --- Écran ---
Near("toujours dans l'écran (gauche et haut)", Snapper.Snap(new Vector2(-50, -20), size, screen, none, free).Pos, new Vector2(0, 0));
Near("toujours dans l'écran (droite et bas)", Snapper.Snap(new Vector2(1800, 1000), size, screen, none, free).Pos, new Vector2(1620, 880));
Near("aimant : bord gauche de l'écran", Snapper.Snap(new Vector2(7, 300), size, screen, none, magnet).Pos, new Vector2(0, 304));
Near("aimant : bord droit de l'écran", Snapper.Snap(new Vector2(1612, 300), size, screen, none, magnet).Pos, new Vector2(1620, 304));
var centered = Snapper.Snap(new Vector2(806, 437), size, screen, none, magnet);
Near("aimant : milieu de l'écran", centered.Pos, new Vector2(810, 440));
Check("aimant : deux repères tracés", centered.Guides.Count == 2, $"({centered.Guides.Count})");
Check("repère vertical sur le milieu", centered.Guides.Count > 0 && centered.Guides[0].From.X == 960 && centered.Guides[0].To.X == 960);
Near("aimant coupé : la grille seule", Snapper.Snap(new Vector2(7, 300), size, screen, none,
    new SnapOptions { Grid = 16, Magnet = 10, ToScreen = false, ToCenter = false }).Pos, new Vector2(4, 304));
Near("hors de portée de l'aimant : la grille", Snapper.Snap(new Vector2(25, 300), size, screen, none, magnet).Pos, new Vector2(20, 304));

// --- Autres fenêtres ---
var other = new List<Box> { new(new Vector2(400, 400), new Vector2(700, 600)) };
Near("côte à côte à droite, avec l'écart", Snapper.Snap(new Vector2(710, 405), size, screen, other, magnet).Pos, new Vector2(706, 400));
Near("côte à côte à gauche, avec l'écart", Snapper.Snap(new Vector2(98, 395), size, screen, other, magnet).Pos, new Vector2(94, 400));
Near("bords gauches alignés, loin au-dessus", Snapper.Snap(new Vector2(405, 40), size, screen, other, magnet).Pos, new Vector2(400, 40));
Near("dessous, avec l'écart", Snapper.Snap(new Vector2(402, 610), size, screen, other, magnet).Pos, new Vector2(400, 606));
// Une fenêtre loin à côté ne permet pas de se coller à son bord en vis-à-vis.
Near("pas de collage sans vis-à-vis", Snapper.Snap(new Vector2(710, 50), new Vector2(100, 100), screen, other,
    new SnapOptions { Grid = 0, Magnet = 10, Gap = 6, ToScreen = false, ToCenter = false }).Pos, new Vector2(710, 50));
var picked = Snapper.Snap(new Vector2(703, 420), size, screen, other,
    new SnapOptions { Grid = 0, Magnet = 10, Gap = 0, ToScreen = false, ToCenter = false });
Near("le repère le plus proche l'emporte", picked.Pos, new Vector2(700, 420));

// --- Dispositions sur un autre écran ---
var saved = new Vector2(1920, 1080);
var bigger = new Vector2(2560, 1440);
Near("même écran : rien ne bouge", Snapper.Remap(new Vector2(100, 900), size, saved, saved), new Vector2(100, 900));
Near("premier tiers : distance au bord de départ", Snapper.Remap(new Vector2(20, 30), size, saved, bigger), new Vector2(20, 30));
Near("dernier tiers : distance au bord de fin", Snapper.Remap(new Vector2(1600, 860), size, saved, bigger), new Vector2(2240, 1220));
Near("milieu : position relative", Snapper.Remap(new Vector2(810, 440), size, saved, bigger), new Vector2(1130, 620));

Console.WriteLine($"{checks - failures}/{checks} vérifications réussies.");
return failures == 0 ? 0 : 1;
