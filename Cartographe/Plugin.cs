using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Configuration;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace Cartographe;

/// <summary>Une fenêtre dans une disposition enregistrée, position relative au coin de l'écran.</summary>
[Serializable]
public sealed class LayoutWindow
{
    public string Name { get; set; } = "";
    public string Label { get; set; } = "";
    public float X { get; set; }
    public float Y { get; set; }
    public float Width { get; set; }
    public float Height { get; set; }
}

/// <summary>Une disposition : la place de chaque fenêtre, et la taille de l'écran au moment de l'enregistrer.</summary>
[Serializable]
public sealed class Layout
{
    public string Name { get; set; } = "";
    public float ScreenWidth { get; set; }
    public float ScreenHeight { get; set; }
    public List<LayoutWindow> Windows { get; set; } = new();
}

[Serializable]
public sealed class Configuration : IPluginConfiguration, IThemeConfig
{
    // --- Thème (voir ThemeLink) ---
    public string ThemeName { get; set; } = "Carbone";
    public bool ThemeAlone { get; set; }
    public long ThemeStamp { get; set; }

    public int Version { get; set; } = 1;

    // --- Placement ---
    public bool Grid { get; set; } = true;
    public float GridSize { get; set; } = 16f;
    public bool ShowGrid { get; set; } = true;
    public bool Magnet { get; set; } = true;
    public float MagnetDistance { get; set; } = 10f;
    public float Gap { get; set; } = 6f;
    public bool SnapToScreen { get; set; } = true;
    public bool SnapToCenter { get; set; } = true;
    public bool SnapToWindows { get; set; } = true;

    // --- Ouverture ---
    public bool WithHudEditor { get; set; } = true;

    // --- Fenêtres ignorées (nom complet) ---
    public List<string> Ignored { get; set; } = new();

    // --- Dispositions ---
    public List<Layout> Layouts { get; set; } = new();

    // --- Apparence ---
    public float GridOpacity { get; set; } = 0.50f;
    public float Dim { get; set; } = 0.20f;
}

public sealed class Plugin : IDalamudPlugin
{
    private readonly ThemeLink theme;
    [PluginService] internal static IDalamudPluginInterface Pi { get; private set; } = null!;
    [PluginService] internal static ICommandManager Commands { get; private set; } = null!;
    [PluginService] internal static IAddonLifecycle Addons { get; private set; } = null!;
    [PluginService] internal static IKeyState Keys { get; private set; } = null!;
    [PluginService] internal static IChatGui Chat { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;

    private const string Command = "/cartographe";

    /// <summary>Fenêtre de l'éditeur d'interface du jeu (Système > Configuration de l'interface).</summary>
    private const string HudEditor = "HudLayout";

    private readonly WindowSystem windows = new("Cartographe");
    private readonly SettingsWindow settings;
    internal readonly Configuration Config;
    internal readonly Editor Editor;
    private readonly bool hasCommand;

    public Plugin()
    {
        Config = Pi.GetPluginConfig() as Configuration ?? new();
        Tip.Fonts.Init(Pi.UiBuilder.FontAtlas);
        theme = new ThemeLink(Pi, Config, Save);
        Editor = new Editor(this);
        settings = new SettingsWindow(this);
        windows.AddWindow(settings);
        hasCommand = Commands.AddHandler(Command, new CommandInfo(OnCommand)
        {
            HelpMessage = "Ouvrir ou fermer le mode placement des fenêtres. « /cartographe config » ouvre les réglages ; " +
                          "« /cartographe <disposition> » applique une disposition enregistrée.",
        });
        Pi.UiBuilder.Draw += Draw;
        Pi.UiBuilder.OpenMainUi += ToggleEditor;
        Pi.UiBuilder.OpenConfigUi += ToggleSettings;
        Addons.RegisterListener(AddonEvent.PostSetup, HudEditor, OnHudEditorOpened);
        Addons.RegisterListener(AddonEvent.PreFinalize, HudEditor, OnHudEditorClosed);
    }

    internal void Save() => Pi.SavePluginConfig(Config);

    internal void ToggleSettings() => settings.Toggle();

    internal void CloseSettings() => settings.IsOpen = false;

    internal void ToggleEditor() => Editor.Toggle(byHudEditor: false);

    private void Draw()
    {
        // Le mode placement se dessine avant les réglages pour qu'ils restent au-dessus de ses repères.
        Editor.Draw();
        windows.Draw();
        Editor.DrawLast();
    }

    private void OnCommand(string command, string args)
    {
        var arg = args.Trim();
        switch (arg.ToLowerInvariant())
        {
            case "":
                ToggleEditor();
                break;
            case "config":
            case "reglages":
            case "réglages":
            case "settings":
                ToggleSettings();
                break;
            default:
                var layout = Config.Layouts.Find(l => string.Equals(l.Name, arg, StringComparison.OrdinalIgnoreCase));
                if (layout == null)
                    Chat.PrintError($"Aucune disposition nommée « {arg} ».", "Cartographe");
                else
                    Editor.Apply(layout);
                break;
        }
    }

    private void OnHudEditorOpened(AddonEvent type, AddonArgs args)
    {
        if (Config.WithHudEditor && !Editor.Active)
            Editor.Toggle(byHudEditor: true);
    }

    private void OnHudEditorClosed(AddonEvent type, AddonArgs args)
    {
        if (Editor.Active && Editor.OpenedByHudEditor)
            Editor.Toggle(byHudEditor: true);
    }

    public void Dispose()
    {
        theme.Dispose();
        Tip.Fonts.Dispose();
        Addons.UnregisterListener(AddonEvent.PostSetup, HudEditor, OnHudEditorOpened);
        Addons.UnregisterListener(AddonEvent.PreFinalize, HudEditor, OnHudEditorClosed);
        Pi.UiBuilder.Draw -= Draw;
        Pi.UiBuilder.OpenMainUi -= ToggleEditor;
        Pi.UiBuilder.OpenConfigUi -= ToggleSettings;
        if (hasCommand) Commands.RemoveHandler(Command);
        windows.RemoveAllWindows();
        settings.Dispose();
    }
}
