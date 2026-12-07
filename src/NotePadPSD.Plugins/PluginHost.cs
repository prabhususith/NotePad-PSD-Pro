using System.Reflection;
using System.Runtime.Loader;

namespace NotePadPSD.Plugins;

public sealed class PluginHost : IPluginHost, IDisposable
{
    private readonly List<INotePadPlugin> _loadedPlugins = new();
    private readonly List<PluginLoadContext> _loadContexts = new();
    private readonly object _sync = new();

    public IReadOnlyList<INotePadPlugin> LoadedPlugins
    {
        get
        {
            lock (_sync)
            {
                return _loadedPlugins.ToList();
            }
        }
    }

    public Task LoadPluginsAsync(
        string pluginsDirectory,
        IPluginContext context,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (string.IsNullOrWhiteSpace(pluginsDirectory) || !Directory.Exists(pluginsDirectory))
        {
            return Task.CompletedTask;
        }

        var dllFiles = Directory.EnumerateFiles(pluginsDirectory, "*.dll", SearchOption.TopDirectoryOnly);

        foreach (var dllPath in dllFiles)
        {
            ct.ThrowIfCancellationRequested();

            try
            {
                var fullPath = Path.GetFullPath(dllPath);
                var loadContext = new PluginLoadContext(fullPath);
                var assembly = loadContext.LoadFromAssemblyPath(fullPath);

                var pluginTypes = GetLoadableTypes(assembly)
                    .Where(t => typeof(INotePadPlugin).IsAssignableFrom(t) &&
                                !t.IsInterface &&
                                !t.IsAbstract &&
                                t.GetConstructor(Type.EmptyTypes) is not null)
                    .ToList();

                if (pluginTypes.Count == 0)
                {
                    loadContext.Unload();
                    continue;
                }

                var instantiated = new List<INotePadPlugin>();
                foreach (var type in pluginTypes)
                {
                    if (Activator.CreateInstance(type) is INotePadPlugin plugin)
                    {
                        plugin.Initialize(context);
                        instantiated.Add(plugin);
                    }
                }

                lock (_sync)
                {
                    _loadContexts.Add(loadContext);
                    _loadedPlugins.AddRange(instantiated);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Skip invalid or incompatible plugin assemblies.
            }
        }

        return Task.CompletedTask;
    }

    public void Dispose()
    {
        lock (_sync)
        {
            _loadedPlugins.Clear();
            foreach (var ctx in _loadContexts)
            {
                ctx.Unload();
            }

            _loadContexts.Clear();
        }
    }

    private static IEnumerable<Type> GetLoadableTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            return ex.Types.Where(t => t is not null)!;
        }
    }

    private sealed class PluginLoadContext : AssemblyLoadContext
    {
        private readonly AssemblyDependencyResolver _resolver;

        public PluginLoadContext(string pluginPath) : base(isCollectible: true)
        {
            _resolver = new AssemblyDependencyResolver(pluginPath);
        }

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            if (assemblyName.Name is "NotePadPSD.Plugins" or "NotePadPSD.Core")
            {
                return null;
            }

            var assemblyPath = _resolver.ResolveAssemblyToPath(assemblyName);
            return assemblyPath is not null ? LoadFromAssemblyPath(assemblyPath) : null;
        }

        protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
        {
            var libraryPath = _resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
            return libraryPath is not null ? LoadUnmanagedDllFromPath(libraryPath) : IntPtr.Zero;
        }
    }
}
