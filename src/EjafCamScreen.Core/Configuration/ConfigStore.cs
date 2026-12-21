using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;

namespace EjafCamScreen.Core.Configuration;

/// <summary>Upgrades the raw JSON of a config from <see cref="FromVersion"/> to <c>FromVersion + 1</c>.</summary>
public interface IConfigMigration
{
    int FromVersion { get; }

    void Migrate(JsonObject config);
}

/// <summary>
/// Loads and saves <see cref="AppConfig"/> as JSON with versioned, sequential migrations.
/// Saves are atomic (write to temp, then replace). A corrupt file is moved aside and defaults are used,
/// so a bad config never prevents the camera from starting.
/// </summary>
public sealed class ConfigStore
{
    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private readonly string _path;
    private readonly IReadOnlyList<IConfigMigration> _migrations;
    private readonly ILogger _logger;
    private readonly int _targetVersion;

    public ConfigStore(string path, ILogger logger, IReadOnlyList<IConfigMigration>? migrations = null, int targetVersion = AppConfig.CurrentSchemaVersion)
    {
        _path = path;
        _logger = logger;
        _migrations = migrations ?? DefaultMigrations;
        _targetVersion = targetVersion;
    }

    /// <summary>Production migrations. Empty until schema version 2 exists.</summary>
    public static IReadOnlyList<IConfigMigration> DefaultMigrations { get; } = [];

    public string Path => _path;

    public AppConfig Load()
    {
        if (!File.Exists(_path))
        {
            _logger.LogInformation("No config at {Path}; using defaults", _path);
            return new AppConfig();
        }

        try
        {
            var root = JsonNode.Parse(File.ReadAllText(_path)) as JsonObject
                ?? throw new JsonException("Config root is not an object.");

            var version = root["schemaVersion"]?.GetValue<int>() ?? 0;
            if (version > _targetVersion)
            {
                // Written by a newer build (e.g. after a downgrade). Do not migrate down; do not overwrite.
                throw new JsonException($"Config schema {version} is newer than supported {_targetVersion}.");
            }

            var originalVersion = version;
            while (version < _targetVersion)
            {
                var migration = _migrations.SingleOrDefault(m => m.FromVersion == version)
                    ?? throw new InvalidOperationException($"No config migration from schema {version}.");
                migration.Migrate(root);
                version++;
                root["schemaVersion"] = version;
                _logger.LogInformation("Migrated config to schema {Version}", version);
            }

            var config = root.Deserialize<AppConfig>(JsonOptions) ?? new AppConfig();
            if (originalVersion < _targetVersion)
            {
                // Keep the pre-migration file so an upgrade can be rolled back by hand.
                Backup(".v" + originalVersion.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".bak", copy: true);
                Save(config);
            }

            return config;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            var moved = Backup(".corrupt-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture), copy: false);
            _logger.LogError(ex, "Config at {Path} could not be loaded; moved to {Backup} and using defaults", _path, moved);
            return new AppConfig();
        }
    }

    public void Save(AppConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        var dir = System.IO.Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var temp = _path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(config with { SchemaVersion = _targetVersion }, JsonOptions));
        File.Move(temp, _path, overwrite: true);
    }

    private string Backup(string suffix, bool copy)
    {
        var target = _path + suffix;
        if (copy)
        {
            File.Copy(_path, target, overwrite: true);
        }
        else
        {
            File.Move(_path, target, overwrite: true);
        }

        return target;
    }
}
