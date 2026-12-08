using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace Prismatic;

public sealed class Plugin : IDalamudPlugin
{
    private const string Command = "/prismatic";

    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static IObjectTable ObjectTable { get; private set; } = null!;
    [PluginService] internal static ICommandManager Commands { get; private set; } = null!;
    [PluginService] internal static IChatGui Chat { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;

    private readonly WindowSystem windows = new("Prismatic");
    private readonly MainWindow main;

    public Configuration Config { get; }
    public MaterialTracker Tracker { get; }

    public Plugin()
    {
        Config = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        Tracker = new MaterialTracker(Config);
        main = new MainWindow(this);
        windows.AddWindow(main);

        PluginInterface.UiBuilder.Draw += windows.Draw;
        PluginInterface.UiBuilder.OpenMainUi += main.Toggle;
        PluginInterface.UiBuilder.OpenConfigUi += main.Toggle;
        Commands.AddHandler(Command, new CommandInfo(OnCommand)
        {
            HelpMessage = "Open Prismatic. /prismatic on|off switches all animation on or off.",
        });
    }

    public void Dispose()
    {
        Commands.RemoveHandler(Command);
        PluginInterface.UiBuilder.Draw -= windows.Draw;
        PluginInterface.UiBuilder.OpenMainUi -= main.Toggle;
        PluginInterface.UiBuilder.OpenConfigUi -= main.Toggle;
        windows.RemoveAllWindows();
        Tracker.Dispose();
    }

    private void OnCommand(string command, string args)
    {
        switch (args.Trim().ToLowerInvariant())
        {
            case "on":
                Config.Enabled = true; Config.Save();
                Chat.Print("[Prismatic] Animation on.");
                break;
            case "off":
                Config.Enabled = false; Config.Save();
                Chat.Print("[Prismatic] Animation off: materials show their static colours.");
                break;
            default:
                main.Toggle();
                break;
        }
    }
}
