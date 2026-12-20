using System;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using static Cartographe.Ui;

namespace Cartographe;

/// <summary>Roue flottante et éditeur de la rubrique sélectionnée, comme dans DailyToDo et Pomme.</summary>
internal sealed class SettingsWindow : Window, IDisposable
{
    private readonly Plugin plugin;
    private Configuration Cfg => plugin.Config;
    private static Vector4 Accent => Tip.Mist;

    private readonly Powerl3ss.Settings.SettingsDial dial = new(Plugin.Pi.UiBuilder.FontAtlas,
        (FontAwesomeIcon.Th, "Placement"), (FontAwesomeIcon.LayerGroup, "Dispositions"),
        (FontAwesomeIcon.WindowRestore, "Fenêtres"), (FontAwesomeIcon.Palette, "Apparence"));
    private int section;

    private int renaming = -1;
    private string renameText = "";
    private bool focusRename;

    private IDisposable? windowStyle;
    private IDisposable? windowColors;

    public SettingsWindow(Plugin plugin) : base("Cartographe | Réglages###CartographeSettings")
    {
        this.plugin = plugin;
        SizeCondition = ImGuiCond.Always;
    }

    // Filet de sécurité : une modification dont la fin n'a pas été vue (sélecteur de couleur) est écrite à la fermeture.
    public override void OnClose() { dial.Reset(); renaming = -1; plugin.Save(); }

    public void Dispose() => dial.Dispose();

    public override void PreDraw()
    {
        Size = new Vector2(Powerl3ss.Settings.SettingsDial.Diameter(S));
        Flags = dial.Prepare(S);
        windowStyle = ImRaii.PushStyle(ImGuiStyleVar.WindowRounding, 0f)
                            .Push(ImGuiStyleVar.WindowPadding, Vector2.Zero)
                            .Push(ImGuiStyleVar.FrameRounding, 0f)
                            .Push(ImGuiStyleVar.GrabRounding, 0f)
                            .Push(ImGuiStyleVar.PopupRounding, 0f)
                            .Push(ImGuiStyleVar.ChildRounding, 0f)
                            .Push(ImGuiStyleVar.ScrollbarRounding, 0f)
                            .Push(ImGuiStyleVar.FrameBorderSize, 1f)
                            .Push(ImGuiStyleVar.FramePadding, new Vector2(9f, 5f) * S)
                            .Push(ImGuiStyleVar.ItemSpacing, new Vector2(8f, 8f) * S)
                            .Push(ImGuiStyleVar.ScrollbarSize, 8f * S);
        windowColors = ImRaii.PushColor(ImGuiCol.WindowBg, WindowBg with { W = 0.97f })
                             .Push(ImGuiCol.TitleBg, WindowBg)
                             .Push(ImGuiCol.TitleBgActive, PanelBg)
                             .Push(ImGuiCol.TitleBgCollapsed, WindowBg)
                             .Push(ImGuiCol.Border, Line)
                             .Push(ImGuiCol.Separator, Line)
                             .Push(ImGuiCol.ChildBg, Vector4.Zero)
                             .Push(ImGuiCol.PopupBg, PopupBg)
                             .Push(ImGuiCol.Text, TextMain)
                             .Push(ImGuiCol.TextDisabled, TextDim)
                             .Push(ImGuiCol.FrameBg, InputBg)
                             .Push(ImGuiCol.FrameBgHovered, InputBgHover)
                             .Push(ImGuiCol.FrameBgActive, Tip.Mist with { W = 0.14f })
                             .Push(ImGuiCol.Border, Tip.Rule)
                             .Push(ImGuiCol.Button, InputBg)
                             .Push(ImGuiCol.ButtonHovered, InputBgHover)
                             .Push(ImGuiCol.ButtonActive, Tip.Mist with { W = 0.20f })
                             .Push(ImGuiCol.Header, Tip.Mist with { W = 0.08f })
                             .Push(ImGuiCol.HeaderHovered, Tip.Mist with { W = 0.12f })
                             .Push(ImGuiCol.HeaderActive, Tip.Mist with { W = 0.18f })
                             .Push(ImGuiCol.CheckMark, Tip.Mist)
                             .Push(ImGuiCol.SliderGrab, Tip.Mist)
                             .Push(ImGuiCol.SliderGrabActive, Tip.Mist)
                             .Push(ImGuiCol.ScrollbarBg, Vector4.Zero)
                             .Push(ImGuiCol.ScrollbarGrab, Tip.Mist with { W = 0.14f })
                             .Push(ImGuiCol.ScrollbarGrabHovered, Tip.Mist with { W = 0.24f })
                             .Push(ImGuiCol.ScrollbarGrabActive, Tip.Mist with { W = 0.5f });
    }

    public override void PostDraw()
    {
        windowColors?.Dispose();
        windowColors = null;
        windowStyle?.Dispose();
        windowStyle = null;
    }

    public override void Draw()
    {
        // Le contenu des rubriques est en Inter fine, comme le HUD ; la roue garde ses propres polices.
        using (Tip.Fonts.Push(false, ImGui.GetFontSize()))
            if (!dial.Draw("Cartographe", section, S, Accent, i => section = i, DrawSection))
                IsOpen = false;
    }

    private void DrawSection()
    {
        ImGui.SetCursorPos(new Vector2(14f, 6f) * S);
        using var content = ImRaii.Child($"##section{section}", new Vector2(-14f * S, -6f * S), false);
        if (!content.Success) return;
        switch (section)
        {
            case 0: CartographeSection(); break;
            case 1: Layouts(); break;
            case 2: Windows(); break;
            case 3: Appearance(); break;
        }
    }

    // ------------------------------------------------------------ Placement

    private void CartographeSection()
    {
        var editor = plugin.Editor;
        Section("Mode placement");
        if (Button("##mode", editor.Active ? "Terminer le placement" : "Placer les fenêtres", Accent, primary: !editor.Active))
            plugin.ToggleEditor();
        Toggle("Ouvrir avec l'éditeur d'interface du jeu",
               "Le mode placement s'ouvre et se ferme avec Système > Configuration de l'interface : les fenêtres du jeu " +
               "et celles des plugins se placent en même temps.",
               Cfg.WithHudEditor, v => Cfg.WithHudEditor = v);
        ImGui.PushTextWrapPos(0f);
        ImGui.TextColored(TextDim, "Aussi avec /cartographe. Pendant le placement : Alt pour poser librement, les flèches pour " +
                                   "ajuster au pixel près (Maj : d'un carreau), clic droit pour centrer ou ignorer une fenêtre.");
        ImGui.PopTextWrapPos();

        Section("Grille");
        Toggle("Caler sur la grille", "Le bord le plus proche d'une ligne s'y pose.", Cfg.Grid, v => Cfg.Grid = v);
        using (ImRaii.Disabled(!Cfg.Grid))
        {
            Slider("Taille des carreaux", null, Cfg.GridSize, 4f, 128f, "%.0f px", v => Cfg.GridSize = MathF.Round(v / 4f) * 4f);
            Toggle("Afficher la grille", "Désactivé, la grille agit sans être tracée.", Cfg.ShowGrid, v => Cfg.ShowGrid = v);
        }

        Section("Aimantation");
        Toggle("Aimanter les fenêtres", "Près d'un repère, la fenêtre s'y colle et le repère s'affiche. L'aimant passe avant la grille.",
               Cfg.Magnet, v => Cfg.Magnet = v);
        using (ImRaii.Disabled(!Cfg.Magnet))
        {
            Toggle("Aux bords de l'écran", null, Cfg.SnapToScreen, v => Cfg.SnapToScreen = v);
            Toggle("Au milieu de l'écran", null, Cfg.SnapToCenter, v => Cfg.SnapToCenter = v);
            Toggle("Aux autres fenêtres", "Bords alignés, milieux alignés, ou côte à côte.", Cfg.SnapToWindows, v => Cfg.SnapToWindows = v);
            Slider("Distance d'attraction", null, Cfg.MagnetDistance, 2f, 40f, "%.0f px", v => Cfg.MagnetDistance = MathF.Round(v));
            Slider("Écart entre deux fenêtres côte à côte", null, Cfg.Gap, 0f, 40f, "%.0f px", v => Cfg.Gap = MathF.Round(v));
        }
    }

    // ------------------------------------------------------------ Dispositions

    private void Layouts()
    {
        Section("Dispositions");
        ImGui.PushTextWrapPos(0f);
        ImGui.TextColored(TextDim, "Une disposition retient la place des fenêtres affichées. Appliquée sur un écran d'une autre " +
                                   "taille, chaque fenêtre garde sa distance au bord le plus proche. « /cartographe Nom » l'applique " +
                                   "aussi, depuis une macro par exemple.");
        ImGui.PopTextWrapPos();
        if (Button("##enregistrer", "Enregistrer la disposition", Accent, primary: true))
        {
            plugin.Editor.SaveLayout();
            renaming = Cfg.Layouts.Count - 1;
            renameText = Cfg.Layouts[^1].Name;
            focusRename = true;
        }

        if (Cfg.Layouts.Count == 0)
        {
            ImGui.TextColored(TextDim, "Aucune disposition enregistrée.");
            return;
        }

        ImGui.Spacing();
        for (var i = 0; i < Cfg.Layouts.Count; i++)
        {
            var layout = Cfg.Layouts[i];
            using var id = ImRaii.PushId(i);
            if (renaming == i)
            {
                ImGui.SetNextItemWidth(-1);
                if (focusRename)
                {
                    ImGui.SetKeyboardFocusHere();
                    focusRename = false;
                }
                var done = ImGui.InputText("##nom", ref renameText, 40, ImGuiInputTextFlags.EnterReturnsTrue | ImGuiInputTextFlags.AutoSelectAll);
                if (done || ImGui.IsItemDeactivated())
                {
                    var name = renameText.Trim();
                    if (name.Length > 0 && !Cfg.Layouts.Where((l, j) => j != i).Any(l => string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase)))
                        layout.Name = name;
                    renaming = -1;
                    plugin.Save();
                }
                continue;
            }

            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(layout.Name);
            ImGui.SameLine();
            ImGui.TextColored(TextDim, $"{layout.Windows.Count} fenêtre{(layout.Windows.Count > 1 ? "s" : "")} · {layout.ScreenWidth:0}×{layout.ScreenHeight:0}");
            if (Button("##appliquer", "Appliquer", Accent))
                plugin.Editor.Apply(layout);
            ImGui.SameLine();
            if (Button("##remplacer", "Remplacer", Accent))
            {
                var fresh = plugin.Editor.SaveLayout(layout.Name);
                Cfg.Layouts.Remove(fresh);
                Cfg.Layouts[i] = fresh;
                plugin.Save();
            }
            ImGui.SameLine();
            if (Button("##renommer", "Renommer", Accent))
            {
                renaming = i;
                renameText = layout.Name;
                focusRename = true;
            }
            ImGui.SameLine();
            if (Button("##supprimer", "Supprimer", Accent, danger: true))
            {
                Cfg.Layouts.RemoveAt(i);
                plugin.Save();
                break;
            }
            ImGui.Spacing();
        }
    }

    // ------------------------------------------------------------ Fenêtres

    private void Windows()
    {
        var editor = plugin.Editor;
        Section("Fenêtres repérées");
        ImGui.PushTextWrapPos(0f);
        ImGui.TextColored(TextDim, editor.Active
            ? "Les fenêtres de plugins affichées en ce moment. Une fenêtre ignorée n'a plus de cadre et ne se déplace plus."
            : "La liste se remplit pendant le placement.");
        ImGui.PopTextWrapPos();

        foreach (var t in editor.Targets)
        {
            using var id = ImRaii.PushId(t.Name);
            var ignored = Cfg.Ignored.Contains(t.Name);
            var shown = !ignored;
            if (Switch("##suivie", ref shown, Accent))
            {
                if (shown) Cfg.Ignored.Remove(t.Name); else Cfg.Ignored.Add(t.Name);
                plugin.Save();
            }
            ImGui.SameLine(0f, 10f * S);
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(t.Label);
            if (editor.Imposed.Contains(t.Name))
            {
                ImGui.SameLine();
                ImGui.TextColored(Danger, "position imposée par son plugin");
            }
        }

        Section("Fenêtres ignorées");
        if (Cfg.Ignored.Count == 0)
        {
            ImGui.TextColored(TextDim, "Aucune.");
            return;
        }
        foreach (var name in Cfg.Ignored.ToList())
        {
            using var id = ImRaii.PushId(name);
            if (Button("##retablir", "Rétablir", Accent))
            {
                Cfg.Ignored.Remove(name);
                plugin.Save();
            }
            ImGui.SameLine(0f, 10f * S);
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(Display(name));
        }
    }

    private static string Display(string name)
    {
        var cut = name.IndexOf("##", StringComparison.Ordinal);
        if (cut < 0) return name;
        var label = name[..cut].Trim();
        return label.Length > 0 ? label : name[cut..].TrimStart('#');
    }

    // ------------------------------------------------------------ Apparence

    private void Appearance()
    {
        Section("Apparence");
        Slider("Voile sur l'écran", "0 = aucun.", Cfg.Dim, 0f, 0.6f, "%.2f", v => Cfg.Dim = v);
        Slider("Opacité de la grille", null, Cfg.GridOpacity, 0.1f, 1f, "%.2f", v => Cfg.GridOpacity = v);

        ImGui.Spacing();
        if (Button("##defaut", "Rétablir l'affichage par défaut", Accent))
        {
            var d = new Configuration();
            Cfg.Dim = d.Dim;
            Cfg.GridOpacity = d.GridOpacity;
            plugin.Save();
        }
    }

    // ------------------------------------------------------------ Petits blocs

    private void Section(string text)
    {
        // Titre de rubrique : petites lettres grises, puis un filet.
        ImGui.Spacing();
        ImGui.TextColored(TextDim, text.ToLowerInvariant());
        using (ImRaii.PushColor(ImGuiCol.Separator, Tip.Rule))
            ImGui.Separator();
    }

    private void Toggle(string label, string? description, bool value, Action<bool> setter)
    {
        var v = value;
        if (Switch($"##{label}", ref v, Accent))
        {
            setter(v);
            plugin.Save();
        }
        ImGui.SameLine(0f, 10f * S);
        ImGui.BeginGroup();
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(label);
        if (description != null)
        {
            ImGui.PushTextWrapPos(0f);
            ImGui.TextColored(TextDim, description);
            ImGui.PopTextWrapPos();
        }
        ImGui.EndGroup();
    }

    private void Slider(string label, string? description, float value, float min, float max, string format, Action<float> setter)
    {
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(label);
        if (description != null)
        {
            ImGui.SameLine();
            ImGui.TextDisabled(description);
        }
        var v = value;
        ImGui.SetNextItemWidth(-1);
        // La grille suit le curseur en direct ; le fichier n'est écrit qu'une fois le curseur relâché.
        if (ImGui.SliderFloat($"##{label}", ref v, min, max, format))
            setter(v);
        if (ImGui.IsItemDeactivatedAfterEdit())
            plugin.Save();
    }
}
