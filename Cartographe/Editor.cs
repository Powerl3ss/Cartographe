using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using static Cartographe.Ui;

namespace Cartographe;

/// <summary>
/// Le mode placement. Chaque fenêtre de plugin reçoit un cadre et son nom ; celle sous la souris peut être glissée,
/// même si son plugin l'a verrouillée ou la laisse traverser par les clics. Pendant le glissement, la fenêtre se
/// colle aux bords et au milieu de l'écran, aux bords des autres fenêtres, ou à défaut à la grille. Ailleurs, la
/// souris reste au jeu : l'éditeur d'interface du jeu peut être utilisé en même temps.
/// </summary>
internal sealed class Editor
{
    private const string GrabName = "##CartographeGrab";
    private const string ToolbarName = "Cartographe###CartographeToolbar";
    private const string MenuName = "##CartographeMenu";
    private const string LayoutsMenuName = "##CartographeLayouts";

    private readonly Plugin plugin;
    private Configuration Cfg => plugin.Config;
    private static Vector4 Accent => Tip.Mist;

    internal bool Active { get; private set; }
    internal bool OpenedByHudEditor { get; private set; }

    /// <summary>Fenêtres repérées à l'image en cours, de la plus éloignée à la plus proche.</summary>
    internal IReadOnlyList<Target> Targets => targets;
    private List<Target> targets = new();

    private sealed record Drag(nint Handle, string Name, Vector2 Grab, Vector2 Size);
    private Drag? drag;
    private SnapResult? snap;
    private Target? hovered;
    private string? selected;
    private Target? menuTarget;
    private bool openMenu;
    private bool openLayouts;
    private Box toolbar;

    // Position de départ de chaque fenêtre déplacée depuis l'ouverture du mode, pour tout annuler.
    private readonly Dictionary<string, Vector2> originals = new();

    // Fenêtres que leur plugin remet en place : repérées en comparant leur position à celle donnée juste avant.
    private readonly Dictionary<nint, (string Name, Vector2 Expected, int Frame)> watched = new();
    internal readonly HashSet<string> Imposed = new();

    // Disposition à finir d'appliquer : fenêtres pas encore ouvertes depuis le lancement du jeu.
    private readonly List<(LayoutWindow Window, Vector2 Screen)> pending = new();

    public Editor(Plugin plugin) => this.plugin = plugin;

    /// <summary>Fenêtres de Cartographe lui-même : jamais déplacées, et elles masquent ce qui est dessous.</summary>
    internal static bool Own(string name) =>
        name.Contains("###CartographeToolbar", StringComparison.Ordinal) ||
        name.Contains("###CartographeSettings", StringComparison.Ordinal) ||
        name.Contains("###Powerl3ssEditorCartographe", StringComparison.Ordinal);

    private bool Excluded(string name) => name == GrabName || Own(name) || Cfg.Ignored.Contains(name);

    internal void Toggle(bool byHudEditor)
    {
        Active = !Active;
        OpenedByHudEditor = Active && byHudEditor;
        drag = null;
        snap = null;
        hovered = null;
        selected = null;
        menuTarget = null;
        originals.Clear();
        // En entrant dans l'éditeur, la fenêtre de réglages s'efface pour laisser tout l'écran aux fenêtres.
        if (Active) plugin.CloseSettings();
    }

    private static Box Screen
    {
        get
        {
            var viewport = ImGui.GetMainViewport();
            return new Box(viewport.Pos, viewport.Pos + viewport.Size);
        }
    }

    private SnapOptions Options(bool free) => new()
    {
        Grid = !free && Cfg.Grid ? Math.Clamp(Cfg.GridSize, 4f, 128f) : 0f,
        Magnet = !free && Cfg.Magnet ? Math.Clamp(Cfg.MagnetDistance, 2f, 40f) : 0f,
        Gap = Math.Clamp(Cfg.Gap, 0f, 40f),
        ToScreen = Cfg.SnapToScreen,
        ToCenter = Cfg.SnapToCenter,
        ToWindows = Cfg.SnapToWindows,
    };

    // ------------------------------------------------------------ Image par image

    /// <summary>Avant les autres fenêtres de Cartographe : repérage, déplacement, et zone de saisie sur la fenêtre visée.</summary>
    internal void Draw()
    {
        ApplyPending();
        if (!Active) return;

        targets = Scanner.Scan(Excluded);
        CheckImposed();
        Keyboard();
        UpdateDrag();
        DrawBackdrop();

        var mouse = ImGui.GetMousePos();
        hovered = drag != null || toolbar.Contains(mouse) || menuTarget != null && ImGui.IsPopupOpen(MenuName)
            ? null
            : Scanner.TopAt(mouse, targets, Own);
        DrawGrab();
    }

    /// <summary>Après les réglages : barre d'outils, cadres, repères et menus, au-dessus de tout.</summary>
    internal void DrawLast()
    {
        if (!Active) return;
        // Barre d'outils, noms et repères en Inter, comme le reste des plugins.
        using var font = Tip.Fonts.Push(true, ImGui.GetFontSize());
        // Dans l'éditeur d'interface du jeu, ses propres commandes suffisent : pas de barre d'outils en plus.
        if (OpenedByHudEditor) toolbar = default;
        else DrawToolbar();
        DrawOverlay();
        DrawMenus();
    }

    // ------------------------------------------------------------ Déplacement

    private void DrawGrab()
    {
        var d = drag;
        var target = d != null ? targets.Find(t => t.Handle == d.Handle) : hovered;
        if (target == null) return;

        ImGui.SetNextWindowPos(target.Box.Min, ImGuiCond.Always);
        ImGui.SetNextWindowSize(target.Box.Size, ImGuiCond.Always);
        using var style = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, Vector2.Zero)
                                .Push(ImGuiStyleVar.WindowBorderSize, 0f)
                                .Push(ImGuiStyleVar.WindowMinSize, Vector2.One);
        const ImGuiWindowFlags flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground |
                                       ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing |
                                       ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoDocking |
                                       ImGuiWindowFlags.NoBringToFrontOnFocus | ImGuiWindowFlags.NoScrollWithMouse;
        if (ImGui.Begin(GrabName, flags))
        {
            // Toujours au-dessus de la fenêtre visée, pour recevoir les clics à sa place.
            ImGuiP.BringWindowToDisplayFront(ImGuiP.GetCurrentWindow());
            ImGui.SetCursorPos(Vector2.Zero);
            ImGui.InvisibleButton("##saisir", target.Box.Size, ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonRight);
            if (drag == null && ImGui.IsItemActivated() && ImGui.IsMouseDown(ImGuiMouseButton.Left))
                StartDrag(target);
            if (drag == null && ImGui.IsItemClicked(ImGuiMouseButton.Right))
            {
                menuTarget = target;
                selected = target.Name;
                openMenu = true;
            }
            if (ImGui.IsItemHovered())
                ImGui.SetMouseCursor(drag != null ? ImGuiMouseCursor.ResizeAll : ImGuiMouseCursor.Hand);
        }
        ImGui.End();
    }

    private void StartDrag(Target target)
    {
        selected = target.Name;
        originals.TryAdd(target.Name, target.Box.Min);
        drag = new Drag(target.Handle, target.Name, ImGui.GetMousePos() - target.Box.Min, target.Box.Size);
    }

    private void UpdateDrag()
    {
        var d = drag;
        if (d == null) return;
        if (!ImGui.IsMouseDown(ImGuiMouseButton.Left) || Scanner.PosOf(d.Handle) == null)
        {
            drag = null;
            snap = null;
            return;
        }

        // Alt maintenu : placement libre, sans grille ni aimant.
        var free = ImGui.GetIO().KeyAlt;
        var raw = ImGui.GetMousePos() - d.Grab;
        var others = targets.Where(t => t.Handle != d.Handle).Select(t => t.Box).ToList();
        snap = Snapper.Snap(raw, d.Size, Screen, others, Options(free));
        MoveTo(d.Handle, d.Name, snap.Pos);
    }

    private void MoveTo(nint handle, string name, Vector2 pos)
    {
        Scanner.Move(handle, pos);
        watched[handle] = (name, pos, ImGui.GetFrameCount());
    }

    /// <summary>
    /// Une fenêtre déplacée à l'image précédente qui n'est plus à sa place a été remise par son plugin :
    /// elle est signalée, et le glissement s'arrête.
    /// </summary>
    private void CheckImposed()
    {
        if (watched.Count == 0) return;
        var frame = ImGui.GetFrameCount();
        foreach (var (handle, w) in watched.ToList())
        {
            if (w.Frame >= frame) continue;
            watched.Remove(handle);
            if (Scanner.PosOf(handle) is not { } pos) continue;
            if (Vector2.Distance(pos, w.Expected) > 1.5f)
            {
                Imposed.Add(w.Name);
                if (drag?.Handle == handle)
                {
                    drag = null;
                    snap = null;
                }
            }
            else
            {
                Imposed.Remove(w.Name);
            }
        }
    }

    /// <summary>Flèches : la fenêtre sélectionnée au pixel près (Maj : d'un carreau). Échap : fin du mode.</summary>
    private void Keyboard()
    {
        if (ImGui.IsKeyPressed(ImGuiKey.Escape, false) && !ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopupId))
        {
            // Ouvert avec l'éditeur du jeu, Échap ferme d'abord celui-ci, qui referme Cartographe à son tour.
            if (!OpenedByHudEditor)
            {
                Plugin.Keys[VirtualKey.ESCAPE] = false;
                Toggle(false);
                return;
            }
        }

        if (selected == null || drag != null) return;
        var target = targets.Find(t => t.Name == selected);
        if (target == null) return;

        var step = ImGui.GetIO().KeyShift ? MathF.Max(1f, MathF.Round(Cfg.GridSize)) : 1f;
        var move = Vector2.Zero;
        if (ImGui.IsKeyPressed(ImGuiKey.LeftArrow)) move.X -= step;
        if (ImGui.IsKeyPressed(ImGuiKey.RightArrow)) move.X += step;
        if (ImGui.IsKeyPressed(ImGuiKey.UpArrow)) move.Y -= step;
        if (ImGui.IsKeyPressed(ImGuiKey.DownArrow)) move.Y += step;

        // Les flèches ne font ni tourner la caméra ni avancer le personnage tant qu'une fenêtre est sélectionnée.
        Plugin.Keys[VirtualKey.LEFT] = false;
        Plugin.Keys[VirtualKey.RIGHT] = false;
        Plugin.Keys[VirtualKey.UP] = false;
        Plugin.Keys[VirtualKey.DOWN] = false;

        if (move == Vector2.Zero) return;
        originals.TryAdd(target.Name, target.Box.Min);
        var screen = Screen;
        var pos = Vector2.Clamp(target.Box.Min + move, screen.Min, Vector2.Max(screen.Min, screen.Max - target.Box.Size));
        MoveTo(target.Handle, target.Name, pos);
    }

    internal bool CanUndo => originals.Count > 0;

    /// <summary>Remet chaque fenêtre déplacée depuis l'ouverture du mode à sa place de départ.</summary>
    internal void Undo()
    {
        foreach (var (name, pos) in originals)
        {
            var handle = Scanner.Find(name);
            if (handle != 0) MoveTo(handle, name, pos);
        }
        originals.Clear();
    }

    private void Center(Target target, bool horizontal)
    {
        var screen = Screen;
        originals.TryAdd(target.Name, target.Box.Min);
        var pos = target.Box.Min;
        if (horizontal) pos.X = MathF.Round(screen.Center.X - target.Box.Size.X / 2f);
        else pos.Y = MathF.Round(screen.Center.Y - target.Box.Size.Y / 2f);
        MoveTo(target.Handle, target.Name, pos);
    }

    // ------------------------------------------------------------ Dispositions

    /// <summary>Enregistre la place des fenêtres visibles sous un nouveau nom.</summary>
    internal Layout SaveLayout(string? name = null)
    {
        var list = Active ? targets : Scanner.Scan(Excluded);
        var screen = Screen;
        var layout = new Layout
        {
            Name = name ?? NextLayoutName(),
            ScreenWidth = screen.Size.X,
            ScreenHeight = screen.Size.Y,
            Windows = list.Select(t => new LayoutWindow
            {
                Name = t.Name,
                Label = t.Label,
                X = t.Box.Min.X - screen.Min.X,
                Y = t.Box.Min.Y - screen.Min.Y,
                Width = t.Box.Size.X,
                Height = t.Box.Size.Y,
            }).ToList(),
        };
        Cfg.Layouts.Add(layout);
        plugin.Save();
        return layout;
    }

    private string NextLayoutName()
    {
        for (var i = 1; ; i++)
        {
            var name = $"Disposition {i}";
            if (!Cfg.Layouts.Exists(l => l.Name == name)) return name;
        }
    }

    /// <summary>
    /// Remet chaque fenêtre de la disposition à sa place, adaptée à la taille actuelle de l'écran. Une fenêtre fermée
    /// mais déjà ouverte depuis le lancement du jeu est déplacée tout de suite ; les autres le seront à leur ouverture.
    /// </summary>
    internal void Apply(Layout layout)
    {
        pending.Clear();
        var saved = new Vector2(layout.ScreenWidth, layout.ScreenHeight);
        foreach (var w in layout.Windows)
            pending.Add((w, saved));
        // Les fenêtres se déplacent à la prochaine image, pendant le dessin de l'interface.
    }

    private void ApplyPending()
    {
        if (pending.Count == 0) return;
        var screen = Screen;
        for (var i = pending.Count - 1; i >= 0; i--)
        {
            var (w, saved) = pending[i];
            var handle = Scanner.Find(w.Name);
            if (handle == 0) continue;
            var size = new Vector2(w.Width, w.Height);
            var pos = screen.Min + Snapper.Remap(new Vector2(w.X, w.Y), size, saved, screen.Size);
            pos = Vector2.Clamp(pos, screen.Min, Vector2.Max(screen.Min, screen.Max - size));
            if (Active) originals.TryAdd(w.Name, Scanner.PosOf(handle) ?? pos);
            MoveTo(handle, w.Name, pos);
            pending.RemoveAt(i);
        }
    }

    // ------------------------------------------------------------ Dessin

    /// <summary>Voile léger et grille, derrière toutes les fenêtres.</summary>
    private void DrawBackdrop()
    {
        var drawList = ImGui.GetBackgroundDrawList();
        var screen = Screen;
        var dim = Math.Clamp(Cfg.Dim, 0f, 0.8f);
        if (dim > 0.001f)
            drawList.AddRectFilled(screen.Min, screen.Max, Col(new Vector4(0f, 0f, 0f, dim)));

        if (!Cfg.Grid || !Cfg.ShowGrid) return;
        var cell = Math.Clamp(Cfg.GridSize, 4f, 128f);
        var opacity = Math.Clamp(Cfg.GridOpacity, 0f, 1f);
        // Trop serrées, les lignes fines brouillent l'écran : seules les lignes marquées restent.
        var fine = cell >= 8f;
        var minor = Col(new Vector4(1f, 1f, 1f, 0.07f * opacity));
        var major = Col(new Vector4(1f, 1f, 1f, 0.16f * opacity));
        var index = 0;
        for (var x = screen.Min.X; x <= screen.Max.X; x += cell, index++)
        {
            var strong = index % 4 == 0;
            if (strong || fine)
                drawList.AddLine(new Vector2(x, screen.Min.Y), new Vector2(x, screen.Max.Y), strong ? major : minor, 1f);
        }
        index = 0;
        for (var y = screen.Min.Y; y <= screen.Max.Y; y += cell, index++)
        {
            var strong = index % 4 == 0;
            if (strong || fine)
                drawList.AddLine(new Vector2(screen.Min.X, y), new Vector2(screen.Max.X, y), strong ? major : minor, 1f);
        }

        // Les deux axes du milieu de l'écran, dans la couleur d'accent.
        var center = Col(Tip.Mist with { W = 0.30f * opacity });
        var c = screen.Center;
        drawList.AddLine(new Vector2(c.X, screen.Min.Y), new Vector2(c.X, screen.Max.Y), center, 1f);
        drawList.AddLine(new Vector2(screen.Min.X, c.Y), new Vector2(screen.Max.X, c.Y), center, 1f);
    }

    /// <summary>Cadres et noms des fenêtres, repères d'alignement et position, au premier plan.</summary>
    private void DrawOverlay()
    {
        var drawList = ImGui.GetForegroundDrawList();
        var screen = Screen;
        var rounding = 0f;

        foreach (var t in targets)
        {
            var hot = drag?.Handle == t.Handle || hovered?.Handle == t.Handle;
            var chosen = selected == t.Name;
            var imposed = Imposed.Contains(t.Name);
            var color = imposed ? Danger with { W = hot ? 0.95f : 0.65f }
                      : hot ? Tip.Mist
                      : chosen ? Tip.Mist with { W = 0.70f }
                      : new Vector4(1f, 1f, 1f, 0.30f);
            var min = t.Box.Min - new Vector2(1f);
            var max = t.Box.Max + new Vector2(1f);
            if (hot) drawList.AddRectFilled(min, max, Col((imposed ? Danger : Tip.Mist) with { W = 0.08f }), rounding);
            drawList.AddRect(min, max, Col(color), rounding, ImDrawFlags.None, hot || chosen ? MathF.Max(1f, MathF.Round(2f * S)) : 1f);
            Label(drawList, t, color, imposed, screen);
        }

        if (drag is { } d && snap is { } current)
        {
            var guide = Col(Tip.Mist with { W = 0.90f });
            foreach (var g in current.Guides)
                drawList.AddLine(g.From, g.To, guide, MathF.Max(1f, MathF.Round(1.5f * S)));
            var target = targets.Find(t => t.Handle == d.Handle);
            if (target != null)
            {
                var rel = target.Box.Min - screen.Min;
                Pill(drawList, $"X {rel.X:0}   Y {rel.Y:0}", target.Box.Max + new Vector2(-1f, 6f * S), alignRight: true, TextMain);
            }
        }

        // Aide discrète en bas de l'écran.
        var help = OpenedByHudEditor
            ? "Glisser une fenêtre de plugin pour la déplacer · Alt : sans aimant · Flèches : au pixel près"
            : "Glisser une fenêtre pour la déplacer · Alt : sans aimant · Flèches : au pixel près · Échap : terminer";
        var size = ImGui.CalcTextSize(help);
        var pos = new Vector2(screen.Center.X - size.X / 2f, screen.Max.Y - size.Y - 28f * S);
        Text(drawList, pos, TextDim with { W = 0.9f }, help, 0.9f);
    }

    /// <summary>Nom de la fenêtre dans une pastille, au-dessus de son coin gauche (dedans s'il n'y a pas la place).</summary>
    private void Label(ImDrawListPtr drawList, Target t, Vector4 color, bool imposed, Box screen)
    {
        var text = imposed ? $"{t.Label} · position imposée par son plugin" : t.Label;
        var pad = new Vector2(7f, 3f) * S;
        var lineH = ImGui.GetTextLineHeight();
        var pillH = lineH + pad.Y * 2f;
        var room = MathF.Max(t.Box.Size.X, 140f * S) - pad.X * 2f;
        text = Fit(text, room);
        var y = t.Box.Min.Y - pillH - 4f * S;
        if (y < screen.Min.Y) y = t.Box.Min.Y + 4f * S;
        var x = t.Box.Min.X;
        Pill(drawList, text, new Vector2(x, y), alignRight: false, imposed ? Danger : color with { W = 1f });
    }

    private static void Pill(ImDrawListPtr drawList, string text, Vector2 at, bool alignRight, Vector4 textColor)
    {
        var pad = new Vector2(7f, 3f) * S;
        var size = ImGui.CalcTextSize(text) + pad * 2f;
        var min = new Vector2(MathF.Round(alignRight ? at.X - size.X : at.X), MathF.Round(at.Y));
        var max = min + size;
        drawList.AddRectFilled(min, max, Col(Tip.Background));
        drawList.AddRect(min, max, Col(Tip.Border), 0f, ImDrawFlags.None, 1f);
        drawList.AddText(min + pad, Col(textColor), text);
    }

    // ------------------------------------------------------------ Barre d'outils

    private void DrawToolbar()
    {
        var viewport = ImGui.GetMainViewport();
        var lineH = ImGui.GetTextLineHeight();
        var button = MathF.Round(lineH + 8f * S);
        var gap = 2f * S;
        var edge = 8f * S;
        var height = MathF.Round(button + 12f * S);
        var axis = MathF.Round(height / 2f);
        var sizeText = $"{Math.Clamp(Cfg.GridSize, 4f, 128f):0} px";
        var sizeW = MathF.Round(ImGui.CalcTextSize("128 px").X);
        var finish = "Terminer";
        var finishW = MathF.Round(ImGui.CalcTextSize(finish).X + 24f * S);
        var divider = 12f * S;
        var width = edge + button * 2f + gap + divider + button + 6f * S + sizeW + 6f * S + button + divider +
                    button * 3f + gap * 2f + divider + finishW + edge;

        ImGui.SetNextWindowPos(viewport.Pos + new Vector2(viewport.Size.X / 2f, 56f * S), ImGuiCond.FirstUseEver, new Vector2(0.5f, 0f));
        ImGui.SetNextWindowSize(new Vector2(width, height), ImGuiCond.Always);
        using var style = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, Vector2.Zero)
                                .Push(ImGuiStyleVar.WindowRounding, 0f)
                                .Push(ImGuiStyleVar.WindowBorderSize, 1f)
                                .Push(ImGuiStyleVar.WindowMinSize, Vector2.One);
        using var colors = ImRaii.PushColor(ImGuiCol.WindowBg, WindowBg with { W = 0.94f })
                                 .Push(ImGuiCol.Border, Tip.Rule);
        const ImGuiWindowFlags flags = ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoCollapse |
                                       ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse |
                                       ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoDocking | ImGuiWindowFlags.NoNav;
        if (ImGui.Begin(ToolbarName, flags))
        {
            ImGuiP.BringWindowToDisplayFront(ImGuiP.GetCurrentWindow());
            var origin = ImGui.GetWindowPos();
            toolbar = Box.At(origin, ImGui.GetWindowSize());
            var drawList = ImGui.GetWindowDrawList();
            var buttonY = MathF.Round(axis - button / 2f);
            var x = edge;

            if (Tool("##grille", FontAwesomeIcon.Th, ref x, buttonY, button, Cfg.Grid, "Grille"))
                Flip(() => Cfg.Grid = !Cfg.Grid);
            x += gap;
            if (Tool("##aimant", FontAwesomeIcon.Magnet, ref x, buttonY, button, Cfg.Magnet, "Aimantation aux bords et aux autres fenêtres"))
                Flip(() => Cfg.Magnet = !Cfg.Magnet);

            x = Divider(drawList, origin, x, divider, axis, button);

            using (ImRaii.Disabled(!Cfg.Grid))
            {
                if (Tool("##moins", FontAwesomeIcon.Minus, ref x, buttonY, button, false, "Carreaux plus petits"))
                    Flip(() => Cfg.GridSize = Math.Clamp(Cfg.GridSize - 4f, 4f, 128f));
                x += 6f * S;
                var textW = ImGui.CalcTextSize(sizeText).X;
                var textPos = new Vector2(x + (sizeW - textW) / 2f, axis - CapMiddle());
                drawList.AddText(origin + new Vector2(MathF.Round(textPos.X), MathF.Round(textPos.Y)),
                                 Col(Cfg.Grid ? TextMain : TextDim), sizeText);
                x += sizeW + 6f * S;
                if (Tool("##plus", FontAwesomeIcon.Plus, ref x, buttonY, button, false, "Carreaux plus grands"))
                    Flip(() => Cfg.GridSize = Math.Clamp(Cfg.GridSize + 4f, 4f, 128f));
            }

            x = Divider(drawList, origin, x, divider, axis, button);

            using (ImRaii.Disabled(!CanUndo))
                if (Tool("##annuler", FontAwesomeIcon.Undo, ref x, buttonY, button, false, "Annuler les déplacements"))
                    Undo();
            x += gap;
            if (Tool("##dispositions", FontAwesomeIcon.LayerGroup, ref x, buttonY, button, false, "Dispositions"))
                openLayouts = true;
            x += gap;
            if (Tool("##reglages", FontAwesomeIcon.Cog, ref x, buttonY, button, false, "Réglages"))
                plugin.ToggleSettings();

            x = Divider(drawList, origin, x, divider, axis, button);

            ImGui.SetCursorPos(new Vector2(x, MathF.Round(axis - ImGui.GetFrameHeight() / 2f)));
            if (Button("##terminer", finish, Accent, primary: true, width: finishW))
                Toggle(false);
        }
        ImGui.End();
    }

    /// <summary>Taille des icônes de la barre d'outils : 90 % de leur taille native, comme les en-têtes des autres plugins.</summary>
    private const float IconScale = 0.9f;

    private bool Tool(string id, FontAwesomeIcon icon, ref float x, float y, float size, bool active, string tip)
    {
        ImGui.SetCursorPos(new Vector2(x, y));
        var clicked = IconButton(id, icon, size, Accent, active, tip, brightIdle: true, px: MathF.Round(NativeIconPx() * IconScale));
        x += size;
        return clicked;
    }

    private static float Divider(ImDrawListPtr drawList, Vector2 origin, float x, float width, float axis, float button)
    {
        // Filet vertical sur toute la hauteur de la barre, comme entre les cases de l'en-tête des HUD.
        var lineX = MathF.Round(x + width / 2f);
        drawList.AddRectFilled(origin + new Vector2(lineX, 0f), origin + new Vector2(lineX + 1f, MathF.Round(axis * 2f)), Col(Tip.Rule));
        return x + width;
    }

    private void Flip(Action change)
    {
        change();
        plugin.Save();
    }

    // ------------------------------------------------------------ Menus

    private void DrawMenus()
    {
        if (openMenu)
        {
            ImGui.OpenPopup(MenuName);
            openMenu = false;
        }
        if (openLayouts)
        {
            ImGui.OpenPopup(LayoutsMenuName);
            openLayouts = false;
        }

        if (menuTarget != null && Tip.BeginMenu(MenuName))
        {
            var t = targets.Find(x => x.Handle == menuTarget.Handle) ?? menuTarget;
            Tip.MenuTitle(t.Label);
            Tip.MenuSeparator();
            if (Tip.MenuItem("Centrer horizontalement", FontAwesomeIcon.ArrowsAltH)) Center(t, horizontal: true);
            if (Tip.MenuItem("Centrer verticalement", FontAwesomeIcon.ArrowsAltV)) Center(t, horizontal: false);
            if (Tip.MenuItem("Ignorer la fenêtre", FontAwesomeIcon.EyeSlash))
            {
                if (!Cfg.Ignored.Contains(t.Name)) Cfg.Ignored.Add(t.Name);
                plugin.Save();
                if (selected == t.Name) selected = null;
            }
            Tip.EndMenu();
        }
        else if (menuTarget != null && !ImGui.IsPopupOpen(MenuName))
        {
            menuTarget = null;
        }

        if (Tip.BeginMenu(LayoutsMenuName))
        {
            Tip.MenuTitle("Dispositions");
            Tip.MenuSeparator();
            if (Tip.MenuItem("Enregistrer la disposition", FontAwesomeIcon.Save))
                SaveLayout();
            if (Cfg.Layouts.Count > 0)
            {
                Tip.MenuSection("Appliquer");
                foreach (var layout in Cfg.Layouts.ToList())
                    if (Tip.MenuItem(layout.Name, FontAwesomeIcon.LayerGroup))
                        Apply(layout);
            }
            Tip.EndMenu();
        }
    }
}
