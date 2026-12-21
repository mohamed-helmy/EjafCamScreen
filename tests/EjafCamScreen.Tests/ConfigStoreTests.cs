using System.Text.Json.Nodes;
using EjafCamScreen.Core.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace EjafCamScreen.Tests;

public sealed class ConfigStoreTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("ejaf-cfg-").FullName;

    private string ConfigPath => Path.Combine(_dir, "config.json");

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void Missing_file_gives_defaults()
    {
        var config = new ConfigStore(ConfigPath, NullLogger.Instance).Load();
        Assert.Equal(new AppConfig().Rtsp, config.Rtsp);
        Assert.Equal(AppConfig.CurrentSchemaVersion, config.SchemaVersion);
    }

    [Fact]
    public void Save_then_load_round_trips()
    {
        var store = new ConfigStore(ConfigPath, NullLogger.Instance);
        var config = new AppConfig { Rtsp = new RtspConfig { Port = 9554, Path = "pos1" }, Ui = new UiConfig { CloseBehavior = CloseBehavior.Exit } };
        store.Save(config);

        var loaded = store.Load();
        Assert.Equal(9554, loaded.Rtsp.Port);
        Assert.Equal("pos1", loaded.Rtsp.Path);
        Assert.Equal(CloseBehavior.Exit, loaded.Ui.CloseBehavior);
        Assert.False(File.Exists(ConfigPath + ".tmp"));
        Assert.Contains("\"closeBehavior\": \"exit\"", File.ReadAllText(ConfigPath), StringComparison.Ordinal);
    }

    [Fact]
    public void Corrupt_file_is_moved_aside_and_defaults_used()
    {
        File.WriteAllText(ConfigPath, "{ not json");
        var config = new ConfigStore(ConfigPath, NullLogger.Instance).Load();
        Assert.Equal(8554, config.Rtsp.Port);
        Assert.False(File.Exists(ConfigPath));
        Assert.Single(Directory.GetFiles(_dir, "config.json.corrupt-*"));
    }

    [Fact]
    public void Newer_schema_is_not_overwritten()
    {
        File.WriteAllText(ConfigPath, """{ "schemaVersion": 99 }""");
        new ConfigStore(ConfigPath, NullLogger.Instance).Load();
        Assert.Single(Directory.GetFiles(_dir, "config.json.corrupt-*"));
    }

    [Fact]
    public void Migrations_run_in_order_back_up_original_and_persist()
    {
        // v1 file with the RTSP port at the top level; v2 moved it, v3 renamed the path.
        File.WriteAllText(ConfigPath, """{ "schemaVersion": 1, "rtspPort": 7000, "rtsp": { "path": "old" } }""");
        var store = new ConfigStore(ConfigPath, NullLogger.Instance, [new V2MoveRtspPort(), new V1ToV2Placeholder(), new V3RenamePath()], targetVersion: 3);

        var config = store.Load();

        Assert.Equal(7000, config.Rtsp.Port);
        Assert.Equal("old-migrated", config.Rtsp.Path);
        Assert.True(File.Exists(ConfigPath + ".v1.bak"));
        var saved = JsonNode.Parse(File.ReadAllText(ConfigPath))!;
        Assert.Equal(3, saved["schemaVersion"]!.GetValue<int>());
        Assert.Null(saved["rtspPort"]);
    }

    [Fact]
    public void Missing_migration_falls_back_to_defaults_without_crashing()
    {
        File.WriteAllText(ConfigPath, """{ "schemaVersion": 1 }""");
        var config = new ConfigStore(ConfigPath, NullLogger.Instance, [], targetVersion: 2).Load();
        Assert.Equal(8554, config.Rtsp.Port);
    }

    private sealed class V1ToV2Placeholder : IConfigMigration
    {
        public int FromVersion => 99; // never matches; proves selection is by version, not list order

        public void Migrate(JsonObject config) => throw new InvalidOperationException();
    }

    private sealed class V2MoveRtspPort : IConfigMigration
    {
        public int FromVersion => 1;

        public void Migrate(JsonObject config)
        {
            var port = config["rtspPort"]!.GetValue<int>();
            config.Remove("rtspPort");
            ((JsonObject)config["rtsp"]!)["port"] = port;
        }
    }

    private sealed class V3RenamePath : IConfigMigration
    {
        public int FromVersion => 2;

        public void Migrate(JsonObject config)
        {
            var rtsp = (JsonObject)config["rtsp"]!;
            rtsp["path"] = rtsp["path"]!.GetValue<string>() + "-migrated";
        }
    }
}
