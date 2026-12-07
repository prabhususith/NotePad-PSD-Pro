namespace NotePadPSD.Plugins;

public interface IPluginContext
{
    string ActiveFilePath { get; }
    string GetActiveText();
    void SetActiveText(string text);
    void ShowNotification(string message);
}

public record PluginCommand(
    string Id,
    string Title,
    Action<IPluginContext> Execute);

public interface INotePadPlugin
{
    string Id { get; }
    string Name { get; }
    string Version { get; }
    string Author { get; }
    void Initialize(IPluginContext context);
    IReadOnlyList<PluginCommand> GetCommands();
}

public interface IPluginHost
{
    IReadOnlyList<INotePadPlugin> LoadedPlugins { get; }
    Task LoadPluginsAsync(string pluginsDirectory, IPluginContext context, CancellationToken ct = default);
}
