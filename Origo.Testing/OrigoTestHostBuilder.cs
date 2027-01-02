using System;
using System.Collections.Generic;
using System.Reflection;
using Origo.Core;
using Origo.Core.Abstractions.Runtime;
using Origo.Core.DataSource;
using Origo.Core.Runtime.Console;
using Origo.Core.Save.Meta;
using Origo.Core.Serialization;
using Origo.Core.Snd.Metadata;
using Origo.Core.Snd.Strategy;

namespace Origo.Testing;

/// <summary>
///     Fluent builder for constructing a deterministic, in-memory
///     <see cref="OrigoTestHost" /> through the public shell API.
/// </summary>
public sealed class OrigoTestHostBuilder
{
    private const string DefaultMainMenuLevel = "main_menu";
    private const string DefaultEntryConfigPath = "test://entry.json";
    private const string DefaultSaveRootPath = "test://saves";
    private const string DefaultInitialSaveRootPath = "test://initial";
    private const string DefaultTemplateMapPath = "test://templates.json";

    private readonly Dictionary<string, LevelRegistration> _levels = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SndMetaData> _templates = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _files = new(StringComparer.Ordinal);
    private readonly List<Action<ISndWorldAccess>> _strategyRegistrations = [];
    private readonly List<IConsoleCommandHandler> _consoleHandlers = [];
    private readonly List<Assembly> _additionalDiscoveryAssemblies = [];
    private readonly List<Action<OrigoHost>> _saveMetaContributorRegistrations = [];

    private OrigoMeta _meta = new("OrigoTest", "1.0.0", OrigoMeta.DefaultBanner);
    private string _entryConfigPath = DefaultEntryConfigPath;
    private string _saveRootPath = DefaultSaveRootPath;
    private string _initialSaveRootPath = DefaultInitialSaveRootPath;
    private string? _mainMenuLevel;
    private string? _firstLevelId;
    private string? _sceneAliasMapPath;
    private string? _sndTemplateMapPath;
    private bool _autoDiscoverStrategies;
    private IReadOnlyList<string>? _discoverySkipPrefixes;
    private bool _enableConsole;
    private Action<DataSourceConverterRegistry>? _configureConverters;
    private Action<TypeStringMapping, DataSourceConverterRegistry>? _configureStartupRegistry;

    /// <summary>Sets the framework metadata used to construct <see cref="OrigoHost" />.</summary>
    public OrigoTestHostBuilder WithMeta(OrigoMeta meta)
    {
        ArgumentNullException.ThrowIfNull(meta);
        _meta = meta;
        return this;
    }

    /// <summary>Overrides the virtual entry configuration path.</summary>
    public OrigoTestHostBuilder WithEntryConfigPath(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _entryConfigPath = path;
        return this;
    }

    /// <summary>Overrides the virtual save root directory path.</summary>
    public OrigoTestHostBuilder WithSaveRootPath(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _saveRootPath = path;
        return this;
    }

    /// <summary>Overrides the virtual initial-save root directory path.</summary>
    public OrigoTestHostBuilder WithInitialSaveRootPath(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _initialSaveRootPath = path;
        return this;
    }

    /// <summary>Sets the optional scene alias map file path.</summary>
    public OrigoTestHostBuilder WithSceneAliasMapPath(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _sceneAliasMapPath = path;
        return this;
    }

    /// <summary>Sets the optional SND template map file path.</summary>
    public OrigoTestHostBuilder WithSndTemplateMapPath(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _sndTemplateMapPath = path;
        return this;
    }

    /// <summary>Enables or disables automatic strategy discovery during bootstrap (disabled by default).</summary>
    public OrigoTestHostBuilder WithAutoDiscoverStrategies(bool enabled = true)
    {
        _autoDiscoverStrategies = enabled;
        return this;
    }

    /// <summary>Sets assembly simple-name prefixes skipped during strategy discovery.</summary>
    public OrigoTestHostBuilder WithDiscoverySkipPrefixes(IReadOnlyList<string> prefixes)
    {
        ArgumentNullException.ThrowIfNull(prefixes);
        _discoverySkipPrefixes = [.. prefixes];
        return this;
    }

    /// <summary>Adds assemblies to scan during automatic strategy discovery.</summary>
    public OrigoTestHostBuilder WithAdditionalDiscoveryAssemblies(IEnumerable<Assembly> assemblies)
    {
        ArgumentNullException.ThrowIfNull(assemblies);
        var validated = new List<Assembly>();
        foreach (var assembly in assemblies)
        {
            ArgumentNullException.ThrowIfNull(assembly);
            validated.Add(assembly);
        }

        _additionalDiscoveryAssemblies.AddRange(validated);
        return this;
    }

    /// <summary>Registers a save display-metadata contributor on the built host.</summary>
    public OrigoTestHostBuilder WithSaveMetaContributor(ISaveMetaContributor contributor)
    {
        ArgumentNullException.ThrowIfNull(contributor);
        _saveMetaContributorRegistrations.Add(host =>
            host.Context.Persistence.Save.RegisterSaveMetaContributor(contributor));
        return this;
    }

    /// <summary>Registers a delegate-based save display-metadata contributor on the built host.</summary>
    public OrigoTestHostBuilder WithSaveMetaContributor(
        Func<SaveMetaBuildContext, IReadOnlyDictionary<string, string>> contributor)
    {
        ArgumentNullException.ThrowIfNull(contributor);
        _saveMetaContributorRegistrations.Add(host =>
            host.Context.Persistence.Save.RegisterSaveMetaContributor(contributor));
        return this;
    }

    /// <summary>Seeds an arbitrary file into the host's <see cref="InMemoryFileSystem" />.</summary>
    public OrigoTestHostBuilder WithFile(string path, string content)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(content);
        _files[path] = content;
        return this;
    }

    /// <summary>Registers a level whose initial SND scene is serialized from <paramref name="entities" />.</summary>
    public OrigoTestHostBuilder WithLevel(
        string levelId,
        IEnumerable<SndMetaData> entities,
        string? scenePath = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(levelId);
        ArgumentNullException.ThrowIfNull(entities);
        if (scenePath is not null)
            ArgumentException.ThrowIfNullOrWhiteSpace(scenePath);
        var entityList = new List<SndMetaData>(entities);
        var resolvedPath = scenePath ?? $"test://levels/{levelId}.json";
        _levels[levelId] = new LevelRegistration(resolvedPath, entityList, RawJson: null);
        _firstLevelId ??= levelId;
        return this;
    }

    /// <summary>Registers a level whose initial SND scene comes from raw JSON text.</summary>
    public OrigoTestHostBuilder WithLevelJson(
        string levelId,
        string sndSceneJson,
        string? scenePath = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(levelId);
        ArgumentNullException.ThrowIfNull(sndSceneJson);
        if (scenePath is not null)
            ArgumentException.ThrowIfNullOrWhiteSpace(scenePath);
        var resolvedPath = scenePath ?? $"test://levels/{levelId}.json";
        _levels[levelId] = new LevelRegistration(resolvedPath, Entities: null, RawJson: sndSceneJson);
        _firstLevelId ??= levelId;
        return this;
    }

    /// <summary>Selects which registered level acts as <c>main_menu_level</c> in <c>entry.json</c>.</summary>
    public OrigoTestHostBuilder WithMainMenuLevel(string levelId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(levelId);
        _mainMenuLevel = levelId;
        return this;
    }

    /// <summary>Registers an entity template under <paramref name="templateKey" />.</summary>
    public OrigoTestHostBuilder WithTemplate(string templateKey, SndMetaData template)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(templateKey);
        ArgumentNullException.ThrowIfNull(template);
        _templates[templateKey] = template;
        return this;
    }

    /// <summary>Registers a strategy factory before bootstrap.</summary>
    public OrigoTestHostBuilder WithStrategy<TStrategy>(Func<TStrategy> factory)
        where TStrategy : BaseStrategy
    {
        ArgumentNullException.ThrowIfNull(factory);
        _strategyRegistrations.Add(world => world.RegisterStrategy(factory));
        return this;
    }

    /// <summary>Registers a parameterless strategy type before bootstrap.</summary>
    public OrigoTestHostBuilder WithStrategy<TStrategy>()
        where TStrategy : BaseStrategy, new() =>
        WithStrategy(static () => new TStrategy());

    /// <summary>Enables in-memory console input and output channels on the test host.</summary>
    public OrigoTestHostBuilder WithConsole()
    {
        _enableConsole = true;
        return this;
    }

    /// <summary>Enables console channels and registers a console command handler.</summary>
    public OrigoTestHostBuilder WithConsoleCommandHandler(IConsoleCommandHandler handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        _enableConsole = true;
        _consoleHandlers.Add(handler);
        return this;
    }

    /// <summary>Configures custom data-source converters for the host. Multiple calls compose in registration order.</summary>
    public OrigoTestHostBuilder WithConverters(Action<DataSourceConverterRegistry> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        _configureConverters += configure;
        return this;
    }

    /// <summary>Configures startup type-name mappings and converters before system blackboard load. Multiple calls compose in registration order.</summary>
    public OrigoTestHostBuilder WithStartupRegistry(
        Action<TypeStringMapping, DataSourceConverterRegistry> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        _configureStartupRegistry += configure;
        return this;
    }

    /// <summary>
    ///     Builds the configured <see cref="OrigoTestHost" /> without calling
    ///     <see cref="OrigoTestHost.Bootstrap" />.
    /// </summary>
    public OrigoTestHost Build()
    {
        var fileSystem = new InMemoryFileSystem();
        var logger = new TestLogger();
        var consoleInput = _enableConsole ? new TestConsoleInput() : null;
        var consoleOutput = _enableConsole ? new TestConsoleOutput() : null;

        var templateMapPath = _sndTemplateMapPath;
        if (templateMapPath is null && _templates.Count > 0)
            templateMapPath = DefaultTemplateMapPath;

        // Apply both startup-registry and converter callbacks during host
        // creation so SeedLevelsAndEntry / SeedTemplates can serialize custom
        // entity/template types before Bootstrap() runs (without double-running
        // ConfigureConverters during Bootstrap).
        Action<TypeStringMapping, DataSourceConverterRegistry>? startupRegistry = null;
        if (_configureStartupRegistry is not null || _configureConverters is not null)
        {
            startupRegistry = (typeMapping, converterRegistry) =>
            {
                _configureStartupRegistry?.Invoke(typeMapping, converterRegistry);
                _configureConverters?.Invoke(converterRegistry);
            };
        }

        // Seed caller-supplied files before OrigoHost.Create so pre-seeded
        // system.json files are loaded by PersistentBlackboard with
        // WithStartupRegistry converters already registered.
        foreach (var (path, content) in _files)
            fileSystem.SeedFile(path, content);

        var host = OrigoHost.Create(new OrigoHostOptions
        {
            Meta = _meta,
            Logger = logger,
            FileSystem = fileSystem,
            SaveRootPath = _saveRootPath,
            InitialSaveRootPath = _initialSaveRootPath,
            EntryConfigPath = _entryConfigPath,
            AutoDiscoverStrategies = _autoDiscoverStrategies,
            DiscoverySkipPrefixes = _discoverySkipPrefixes,
            AdditionalDiscoveryAssemblies = _additionalDiscoveryAssemblies.Count > 0
                ? [.. _additionalDiscoveryAssemblies]
                : null,
            SceneAliasMapPath = _sceneAliasMapPath,
            SndTemplateMapPath = templateMapPath,
            ConsoleInput = consoleInput,
            ConsoleOutputChannel = consoleOutput,
            ConfigureConverters = null,
            ConfigureStartupRegistry = startupRegistry,
        });

        try
        {
            foreach (var register in _strategyRegistrations)
                register(host.Runtime.SndWorld);

            foreach (var handler in _consoleHandlers)
                host.Runtime.RegisterConsoleCommandHandler(handler);

            foreach (var registerContributor in _saveMetaContributorRegistrations)
                registerContributor(host);

            SeedLevelsAndEntry(host, fileSystem);
            SeedTemplates(host, templateMapPath);

            return new OrigoTestHost(host, fileSystem, logger, consoleInput, consoleOutput);
        }
        catch
        {
            host.Dispose();
            throw;
        }
    }

    /// <summary>
    ///     Builds the host, runs <see cref="OrigoTestHost.Bootstrap" />, and
    ///     drives <paramref name="initialFrames" /> frames so the initial entry
    ///     level is mounted before returning.
    /// </summary>
    public OrigoTestHost BuildAndBootstrap(int initialFrames = 1, double frameDelta = 1.0 / 60.0)
    {
        if (initialFrames < 0)
            throw new ArgumentOutOfRangeException(nameof(initialFrames), initialFrames, "Initial frame count cannot be negative.");

        var testHost = Build();
        try
        {
            testHost.Bootstrap();
            testHost.DriveFrames(initialFrames, frameDelta);
            return testHost;
        }
        catch
        {
            testHost.Dispose();
            throw;
        }
    }

    private void SeedLevelsAndEntry(OrigoHost host, InMemoryFileSystem fileSystem)
    {
        var levelsToWrite = new Dictionary<string, LevelRegistration>(_levels, StringComparer.Ordinal);
        if (levelsToWrite.Count == 0 && !_files.ContainsKey(_entryConfigPath))
        {
            var defaultId = _mainMenuLevel ?? DefaultMainMenuLevel;
            levelsToWrite[defaultId] = new LevelRegistration(
                $"test://levels/{defaultId}.json",
                Entities: null,
                RawJson: "[]");
        }

        if (levelsToWrite.Count == 0)
            return;

        var mainMenu = _mainMenuLevel ?? _firstLevelId ?? DefaultMainMenuLevel;
        if (!levelsToWrite.ContainsKey(mainMenu))
            throw new InvalidOperationException(
                $"Main menu level '{mainMenu}' was not registered on {nameof(OrigoTestHostBuilder)}.");

        using var levelsNode = DataSourceNode.CreateObject();
        foreach (var (levelId, registration) in levelsToWrite)
        {
            if (registration.Entities is not null)
            {
                using var metaListNode = host.Runtime.SndWorld.WriteMetaListNode(registration.Entities);
                host.Runtime.SndWorld.DataSourceIo.WriteTree(registration.ScenePath, metaListNode);
            }
            else
            {
                fileSystem.SeedFile(registration.ScenePath, registration.RawJson!);
            }

            var entry = DataSourceNode.CreateObject()
                .Add("snd_scene", DataSourceNode.CreateString(registration.ScenePath));
            levelsNode.Add(levelId, entry);
        }

        if (!_files.ContainsKey(_entryConfigPath))
        {
            using var entryRoot = DataSourceNode.CreateObject()
                .Add("levels", levelsNode)
                .Add("main_menu_level", DataSourceNode.CreateString(mainMenu));
            host.Runtime.SndWorld.DataSourceIo.WriteTree(_entryConfigPath, entryRoot);
        }
    }

    private void SeedTemplates(OrigoHost host, string? templateMapPath)
    {
        if (_templates.Count == 0 || templateMapPath is null)
            return;

        using var mapNode = DataSourceNode.CreateObject();
        foreach (var (key, template) in _templates)
        {
            var templatePath = $"test://templates/{key}.json";
            using var templateNode = host.Runtime.SndWorld.WriteMetaNode(template);
            host.Runtime.SndWorld.DataSourceIo.WriteTree(templatePath, templateNode);
            mapNode.Add(key, DataSourceNode.CreateString(templatePath));
        }

        if (!_files.ContainsKey(templateMapPath))
            host.Runtime.SndWorld.DataSourceIo.WriteTree(templateMapPath, mapNode);
    }

    private sealed record LevelRegistration(
        string ScenePath,
        List<SndMetaData>? Entities,
        string? RawJson);
}
