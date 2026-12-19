using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using Dalamud.Bindings.ImGui;

namespace Cartographe;

/// <summary>Une fenêtre de plugin repérée à l'écran.</summary>
internal sealed record Target(nint Handle, string Name, string Label, Box Box);

/// <summary>
/// Liste les fenêtres de tous les plugins. Dalamud les dessine toutes dans la même interface : on les lit
/// directement dans sa liste, de la plus éloignée à la plus proche. Seules les vraies fenêtres sont gardées :
/// pas les infobulles, menus, fenêtres filles, fenêtres ancrées, ni les calques plein écran des plugins
/// qui dessinent directement sur le décor.
/// </summary>
internal static unsafe class Scanner
{
    private const ImGuiWindowFlags Skipped =
        ImGuiWindowFlags.ChildWindow | ImGuiWindowFlags.Tooltip | ImGuiWindowFlags.Popup |
        ImGuiWindowFlags.Modal | ImGuiWindowFlags.ChildMenu | ImGuiWindowFlags.DockNodeHost;

    private static readonly Dictionary<nint, (string Name, string Label)> Names = new();

    /// <summary>Les fenêtres visibles, de la plus éloignée à la plus proche.</summary>
    internal static List<Target> Scan(Func<string, bool> excluded)
    {
        var list = new List<Target>();
        var context = ImGui.GetCurrentContext();
        if (context.IsNull) return list;

        var viewport = ImGui.GetMainViewport();
        var screen = viewport.Size;
        var main = (nint)viewport.Handle;
        var windows = context.Windows;
        for (var i = 0; i < windows.Size; i++)
        {
            var w = windows[i];
            if (w.IsNull) continue;
            if ((w.Flags & Skipped) != 0) continue;
            if (w.RootWindow.Handle != w.Handle) continue;
            if (w.IsFallbackWindow || w.Hidden) continue;
            if (!w.Active && !w.WasActive) continue;
            if (!w.DockNode.IsNull) continue;
            if ((nint)w.Viewport.Handle != main) continue;

            var size = w.Size;
            if (size.X < 8f || size.Y < 8f) continue;
            // Calque plein écran : rien à saisir, et le saisir masquerait tout le reste.
            if (size.X >= screen.X * 0.95f && size.Y >= screen.Y * 0.95f) continue;

            var (name, label) = NameOf(w);
            if (name.Length == 0 || excluded(name)) continue;
            list.Add(new Target((nint)w.Handle, name, label, Box.At(w.Pos, size)));
        }
        return list;
    }

    /// <summary>
    /// La fenêtre repérée sous la souris, s'il n'y a rien par-dessus. Une fenêtre de Cartographe, un menu ouvert ou
    /// une fenêtre ignorée qui recouvre la souris la garde pour elle. Les calques qui laissent passer les clics et la
    /// zone de saisie de Cartographe sont transparents.
    /// </summary>
    internal static Target? TopAt(Vector2 mouse, IReadOnlyList<Target> targets, Func<string, bool> own)
    {
        var context = ImGui.GetCurrentContext();
        if (context.IsNull) return null;
        var viewport = ImGui.GetMainViewport();
        var screen = viewport.Size;
        var main = (nint)viewport.Handle;
        var windows = context.Windows;
        for (var i = windows.Size - 1; i >= 0; i--)
        {
            var w = windows[i];
            if (w.IsNull || w.Hidden || (!w.Active && !w.WasActive)) continue;
            if ((nint)w.Viewport.Handle != main) continue;
            if (!Box.At(w.Pos, w.Size).Contains(mouse)) continue;

            var handle = (nint)w.Handle;
            foreach (var t in targets)
                if (t.Handle == handle)
                    return t;

            var flags = w.Flags;
            if ((flags & (ImGuiWindowFlags.Popup | ImGuiWindowFlags.Modal | ImGuiWindowFlags.ChildMenu)) != 0) return null;
            if ((flags & (ImGuiWindowFlags.ChildWindow | ImGuiWindowFlags.Tooltip)) != 0) continue;
            if (w.RootWindow.Handle != w.Handle) continue;
            if ((flags & ImGuiWindowFlags.NoMouseInputs) != 0) continue;
            if (w.Size.X >= screen.X * 0.95f && w.Size.Y >= screen.Y * 0.95f) continue;

            var (name, _) = NameOf(w);
            if (name == "##CartographeGrab") continue;
            if (own(name)) return null;
            // Fenêtre ignorée ou ancrée qui recouvre la souris : les clics lui reviennent.
            return null;
        }
        return null;
    }

    /// <summary>Position actuelle d'une fenêtre, si elle existe encore.</summary>
    internal static Vector2? PosOf(nint handle)
    {
        var context = ImGui.GetCurrentContext();
        if (context.IsNull) return null;
        var windows = context.Windows;
        for (var i = 0; i < windows.Size; i++)
            if ((nint)windows[i].Handle == handle)
                return windows[i].Pos;
        return null;
    }

    /// <summary>Déplace une fenêtre, comme si elle avait été glissée. ImGui retient la position comme les autres.</summary>
    internal static void Move(nint handle, Vector2 pos)
    {
        if (handle == 0 || PosOf(handle) == null) return;
        ImGuiP.SetWindowPos(new ImGuiWindowPtr((ImGuiWindow*)handle), pos);
    }

    /// <summary>Cherche une fenêtre par son nom complet, pour appliquer une disposition.</summary>
    internal static nint Find(string name)
    {
        var w = ImGuiP.FindWindowByName(name);
        return w.IsNull ? 0 : (nint)w.Handle;
    }

    /// <summary>
    /// Nom complet (identifiant stable) et nom affiché. « Titre###Identifiant » s'affiche « Titre » ;
    /// une fenêtre sans titre visible s'affiche avec son identifiant.
    /// </summary>
    private static (string Name, string Label) NameOf(ImGuiWindowPtr w)
    {
        var key = (nint)w.Handle;
        var name = w.Name == null ? "" : Marshal.PtrToStringUTF8((nint)w.Name) ?? "";
        if (Names.TryGetValue(key, out var known) && known.Name == name) return known;

        var label = name;
        var cut = name.IndexOf("##", StringComparison.Ordinal);
        if (cut >= 0)
        {
            label = name[..cut].Trim();
            if (label.Length == 0) label = name[cut..].TrimStart('#').Trim();
        }
        if (label.Length == 0) label = name;
        if (Names.Count > 512) Names.Clear();
        Names[key] = (name, label);
        return (name, label);
    }
}
