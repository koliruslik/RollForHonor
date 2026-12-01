using System.Text.Json;

namespace RollForHonor.Infrastructure.Persistence;

/// <summary>Stores versioned JSON snapshots through a flushed temporary file and atomic replacement.</summary>
public sealed class JsonSaveStore
{
    private readonly string _path;
    private readonly int _version;

    /// <summary>Creates a store for one independent save slot.</summary>
    /// <param name="path">The full destination file path.</param>
    /// <param name="version">The positive schema version accepted by this store.</param>
    /// <exception cref="ArgumentException">The path is blank or not fully qualified.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The version is not positive.</exception>
    public JsonSaveStore(string path, int version)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(version);
        if (!Path.IsPathFullyQualified(path))
        {
            throw new ArgumentException("A save slot requires an absolute path.", nameof(path));
        }

        _path = path;
        _version = version;
    }

    /// <summary>Serializes the complete snapshot before replacing an existing slot.</summary>
    /// <typeparam name="T">The snapshot contract.</typeparam>
    /// <param name="snapshot">The complete snapshot to retain.</param>
    /// <exception cref="ArgumentNullException">The snapshot is null.</exception>
    /// <exception cref="IOException">Writing or replacing the slot failed; the prior slot is retained.</exception>
    /// <exception cref="UnauthorizedAccessException">The destination is not writable.</exception>
    /// <exception cref="NotSupportedException">The snapshot cannot be serialized.</exception>
    public void Write<T>(T snapshot) where T : notnull
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new Envelope<T>(_version, snapshot));
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temporary = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";

        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporary, _path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary))
            {
                File.Delete(temporary);
            }
        }
    }

    /// <summary>Reads a slot without mutating the file or any live game state.</summary>
    /// <typeparam name="T">The expected snapshot contract.</typeparam>
    /// <returns>The deserialized snapshot; callers must validate its gameplay invariants before applying it.</returns>
    /// <exception cref="IOException">The slot is missing or cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The slot is not readable.</exception>
    /// <exception cref="JsonException">The JSON, schema version or snapshot is invalid.</exception>
    /// <exception cref="NotSupportedException">The contract cannot be deserialized.</exception>
    public T Read<T>() where T : notnull
    {
        using var stream = File.OpenRead(_path);
        var envelope = JsonSerializer.Deserialize<Envelope<T>>(stream);
        if (envelope is null || envelope.Version != _version || envelope.Snapshot is null)
        {
            throw new JsonException("The save schema is unsupported or the snapshot is missing.");
        }

        return envelope.Snapshot;
    }

    private sealed record Envelope<T>(int Version, T Snapshot);
}
