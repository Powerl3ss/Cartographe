using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace Cartographe;

/// <summary>Les réglages de Cartographe : le placement, les dispositions, les fenêtres et l'apparence.</summary>
internal sealed class SettingsWindow(Plugin plugin) : SettingsPanel("Cartographe", Plugin.Pi, plugin.Save)
{
    private static readonly Configuration D = new();
    private readonly Plugin plugin = plugin;
    private Configuration Cfg => plugin.Config;

    protected override IReadOnlyList<string> Tabs { get; } = new[] { "Placement", "Dispositions", "Fenêtres", "Apparence" };

    protected override void DrawTab(int index)
    {
        switch (index)
        {
            case 0: Placement(); break;
            case 1: Layouts(); break;
            case 2: Windows(); break;
            default:
                ThemeRows();
                Group("Mode placement");
                Percent("Voile sur l'écran", "Assombrit le jeu pendant le placement. À 0, aucun voile.", Cfg.Dim, D.Dim, 0f, 60f, v => Cfg.Dim = v);
                Percent("Opacité de la grille", "Plus la valeur est haute, plus les lignes se voient.", Cfg.GridOpacity, D.GridOpacity, 10f, 100f, v => Cfg.GridOpacity = v);
                break;
        }
    }

    // ------------------------------------------------------------------ Placement

    private void Placement()
    {
        var active = plugin.Editor.Active;
        Group("Mode placement");
        Command("Placer les fenêtres", "Aussi avec /cartographe. Alt pour poser librement, les flèches pour ajuster au pixel près (Maj : d'un carreau).",
                active ? "Terminer" : "Commencer", plugin.ToggleEditor);
        Toggle("Ouvrir avec l'éditeur d'interface du jeu", "Avec Système > Configuration de l'interface : les fenêtres du jeu et celles des plugins se placent en même temps.",
               Cfg.WithHudEditor, D.WithHudEditor, v => Cfg.WithHudEditor = v);

        Group("Grille");
        Toggle("Caler sur la grille", "Le bord le plus proche d'une ligne s'y pose.", Cfg.Grid, D.Grid, v => Cfg.Grid = v);
        Slider("Taille des carreaux", "La distance entre deux lignes de la grille.", Cfg.GridSize, D.GridSize, 4f, 128f, 4f, " px", v => Cfg.GridSize = v, Cfg.Grid);
        Toggle("Afficher la grille", "Désactivé, la grille agit sans être tracée.", Cfg.ShowGrid, D.ShowGrid, v => Cfg.ShowGrid = v, Cfg.Grid);

        Group("Aimantation");
        Toggle("Aimanter les fenêtres", "Près d'un repère, la fenêtre s'y colle et le repère s'affiche. L'aimant passe avant la grille.",
               Cfg.Magnet, D.Magnet, v => Cfg.Magnet = v);
        Toggle("Aux bords de l'écran", "Les quatre côtés de l'écran attirent les fenêtres.", Cfg.SnapToScreen, D.SnapToScreen, v => Cfg.SnapToScreen = v, Cfg.Magnet);
        Toggle("Au milieu de l'écran", "Les deux axes du centre attirent les fenêtres.", Cfg.SnapToCenter, D.SnapToCenter, v => Cfg.SnapToCenter = v, Cfg.Magnet);
        Toggle("Aux autres fenêtres", "Bords alignés, milieux alignés, ou côte à côte.", Cfg.SnapToWindows, D.SnapToWindows, v => Cfg.SnapToWindows = v, Cfg.Magnet);
        Slider("Distance d'attraction", "À partir de quelle distance un repère attire.", Cfg.MagnetDistance, D.MagnetDistance, 2f, 40f, 1f, " px",
               v => Cfg.MagnetDistance = v, Cfg.Magnet);
        Slider("Écart entre deux fenêtres", "Quand elles se collent côte à côte.", Cfg.Gap, D.Gap, 0f, 40f, 1f, " px", v => Cfg.Gap = v, Cfg.Magnet);
    }

    // ------------------------------------------------------------------ Dispositions

    private Layout? renaming;
    private string renameText = "";
    private bool renameFocus;

    private void Layouts()
    {
        Group("Dispositions", Cfg.Layouts.Count == 0 ? "aucune" : Cfg.Layouts.Count.ToString());
        Command("Nouvelle disposition", "Retient la place des fenêtres affichées. « /cartographe Nom » l'applique aussi, depuis une macro par exemple.", "Enregistrer", () =>
        {
            plugin.Editor.SaveLayout();
            Rename(Cfg.Layouts[^1]);
        });

        for (var i = 0; i < Cfg.Layouts.Count; i++)
        {
            var layout = Cfg.Layouts[i];
            var editing = renaming == layout;
            ImGui.PushID(i);
            if (Begin(editing ? "Nom" : layout.Name, "Sur un écran d'une autre taille, chaque fenêtre garde sa distance au bord le plus proche.",
                      detail: editing ? null : $"{layout.Windows.Count} fenêtre{(layout.Windows.Count > 1 ? "s" : "")} · {layout.ScreenWidth:0}×{layout.ScreenHeight:0}"))
            {
                if (editing)
                {
                    var focus = renameFocus;
                    renameFocus = false;
                    Field("##nom", ref renameText, 40, 300f, focus);
                    if (!focus && ImGui.IsItemDeactivated()) EndRename(layout);
                }
                else
                {
                    if (Cell("##supprimer", FontAwesomeIcon.Times, "Supprimer", danger: true))
                        Confirm($"Supprimer « {layout.Name} »", FontAwesomeIcon.TrashAlt, () => Cfg.Layouts.Remove(layout));
                    if (Cell("##renommer", FontAwesomeIcon.Pen, "Renommer")) Rename(layout);
                    if (Cell("##remplacer", FontAwesomeIcon.Save, "Remplacer par la place actuelle des fenêtres"))
                        Confirm($"Remplacer « {layout.Name} »", FontAwesomeIcon.Save, () => Replace(layout));
                    Space(8f);
                    if (PushButton("##appliquer", "Appliquer")) plugin.Editor.Apply(layout);
                }
                End();
            }
            ImGui.PopID();
        }
    }

    private void Rename(Layout layout)
    {
        renaming = layout;
        renameText = layout.Name;
        renameFocus = true;
    }

    private void EndRename(Layout layout)
    {
        renaming = null;
        var name = renameText.Trim();
        if (name.Length == 0 || name == layout.Name) return;
        if (Cfg.Layouts.Any(l => l != layout && string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            Say("Ce nom est déjà pris par une autre disposition.", true);
            return;
        }
        layout.Name = name;
        Touch();
    }

    private void Replace(Layout layout)
    {
        var index = Cfg.Layouts.IndexOf(layout);
        if (index < 0) return;
        var fresh = plugin.Editor.SaveLayout(layout.Name);
        Cfg.Layouts.Remove(fresh);
        Cfg.Layouts[index] = fresh;
    }

    // ------------------------------------------------------------------ Fenêtres

    // Hors du placement, les fenêtres à l'écran sont relues une fois par seconde.
    private List<Target> onScreen = new();
    private DateTime lastScan = DateTime.MinValue;

    /// <summary>Une seule liste : les fenêtres à l'écran, et celles qui sont ignorées même si elles sont fermées.</summary>
    private void Windows()
    {
        var editor = plugin.Editor;
        if (Drawing && (DateTime.UtcNow - lastScan).TotalSeconds > 1d)
        {
            lastScan = DateTime.UtcNow;
            onScreen = editor.Visible();
        }
        var rows = onScreen.Where(t => !Cfg.Ignored.Contains(t.Name)).Select(t => (t.Name, t.Label))
            .Concat(Cfg.Ignored.Select(name => (Name: name, Label: Display(name))))
            .DistinctBy(r => r.Name)
            .OrderBy(r => r.Label, StringComparer.CurrentCultureIgnoreCase).ThenBy(r => r.Name, StringComparer.Ordinal)
            .ToList();

        Group("Fenêtres à placer", Cfg.Ignored.Count switch { 0 => "", 1 => "1 ignorée", _ => $"{Cfg.Ignored.Count} ignorées" });
        if (rows.Count == 0) Note("Aucune fenêtre de plugin à l'écran.");
        foreach (var (name, label) in rows)
        {
            ImGui.PushID(name);
            var imposed = editor.Imposed.Contains(name);
            if (Begin(label, imposed ? "Sa position est imposée par son plugin : elle ne peut pas être déplacée." : "Désactivée, la fenêtre est ignorée : plus de cadre, et elle ne se déplace plus.",
                      detail: imposed ? "position imposée par son plugin" : null))
            {
                var shown = !Cfg.Ignored.Contains(name);
                if (SwitchControl("##suivie", shown))
                {
                    if (shown) Cfg.Ignored.Add(name); else Cfg.Ignored.Remove(name);
                    Touch();
                }
                End();
            }
            ImGui.PopID();
        }
    }

    private static string Display(string name)
    {
        var cut = name.IndexOf("##", StringComparison.Ordinal);
        if (cut < 0) return name;
        var label = name[..cut].Trim();
        return label.Length > 0 ? label : name[cut..].TrimStart('#');
    }
}
