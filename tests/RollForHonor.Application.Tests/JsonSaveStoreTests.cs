using System.Text.Json;
using RollForHonor.Infrastructure.Persistence;

namespace RollForHonor.Application.Tests;

/// <summary>Checks independent durable slots and preservation of the last save on serialization failure.</summary>
public sealed class JsonSaveStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "rfh-save-tests", Guid.NewGuid().ToString("N"));

    /// <summary>Replacement preserves exact decimals and does not overwrite the automatic slot.</summary>
    [Fact]
    public void SlotsRoundTripIndependently()
    {
        var automatic = new JsonSaveStore(Path.Combine(_directory, "auto.json"), 1);
        var manual = new JsonSaveStore(Path.Combine(_directory, "manual.json"), 1);
        automatic.Write(new Payload(17, 2.375m));
        manual.Write(new Payload(42, 1.125m));
        manual.Write(new Payload(43, 0.625m));

        Assert.Equal(new Payload(17, 2.375m), automatic.Read<Payload>());
        Assert.Equal(new Payload(43, 0.625m), manual.Read<Payload>());
        Assert.Empty(Directory.GetFiles(_directory, "*.tmp"));
    }

    /// <summary>Unsupported and truncated saves fail explicitly without changing their bytes.</summary>
    [Fact]
    public void InvalidFilesAreNotRewritten()
    {
        var path = Path.Combine(_directory, "save.json");
        var store = new JsonSaveStore(path, 1);
        store.Write(new Payload(17, 2.375m));
        var bytes = File.ReadAllBytes(path);

        Assert.Throws<JsonException>(() => new JsonSaveStore(path, 2).Read<Payload>());
        Assert.Equal(bytes, File.ReadAllBytes(path));
        File.WriteAllText(path, "{\"Version\":1,");
        Assert.Throws<JsonException>(() => store.Read<Payload>());
        Assert.Equal("{\"Version\":1,", File.ReadAllText(path));
    }

    /// <summary>A cyclic snapshot cannot replace the last complete save.</summary>
    [Fact]
    public void SerializationFailureRetainsPriorSave()
    {
        var path = Path.Combine(_directory, "save.json");
        var store = new JsonSaveStore(path, 1);
        store.Write(new Payload(17, 2.375m));
        var cycle = new List<object>();
        cycle.Add(cycle);

        Assert.Throws<JsonException>(() => store.Write(cycle));
        Assert.Equal(new Payload(17, 2.375m), store.Read<Payload>());
        Assert.Empty(Directory.GetFiles(_directory, "*.tmp"));
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private sealed record Payload(long Gold, decimal Mana);
}
