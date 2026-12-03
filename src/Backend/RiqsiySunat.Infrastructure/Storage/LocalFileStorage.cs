using Microsoft.Extensions.Configuration;
using RiqsiySunat.Application.Common.Interfaces;

namespace RiqsiySunat.Infrastructure.Storage;

/// <summary>
/// Almacenamiento local compartido entre RiqsiySunat.Api y RiqsiySunat.Worker en desarrollo
/// (reemplazable por Cloudflare R2 / S3 implementando IFileStorage).
/// Incluye protección estricta contra Path Traversal.
/// </summary>
public class LocalFileStorage : IFileStorage
{
    private readonly string _rootPath;

    public LocalFileStorage(IConfiguration configuration)
    {
        var configured = configuration["Storage:LocalPath"];
        _rootPath = !string.IsNullOrWhiteSpace(configured)
            ? Path.GetFullPath(configured)
            : Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "RiqsiySunat",
                "storage");

        Directory.CreateDirectory(_rootPath);
    }

    public async Task SaveAsync(string storageKey, byte[] content, CancellationToken ct = default)
    {
        var fullPath = ResolveSafePath(storageKey);
        var dir = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        await File.WriteAllBytesAsync(fullPath, content, ct);
    }

    public async Task<byte[]?> ReadAsync(string storageKey, CancellationToken ct = default)
    {
        var fullPath = ResolveSafePath(storageKey);
        if (!File.Exists(fullPath))
            return null;

        return await File.ReadAllBytesAsync(fullPath, ct);
    }

    public Task<bool> ExistsAsync(string storageKey, CancellationToken ct = default)
    {
        var fullPath = ResolveSafePath(storageKey);
        return Task.FromResult(File.Exists(fullPath));
    }

    public Task DeleteAsync(string storageKey, CancellationToken ct = default)
    {
        var fullPath = ResolveSafePath(storageKey);
        if (File.Exists(fullPath))
            File.Delete(fullPath);
        return Task.CompletedTask;
    }

    private string ResolveSafePath(string storageKey)
    {
        if (string.IsNullOrWhiteSpace(storageKey))
            throw new ArgumentException("La clave de almacenamiento no puede estar vacía.", nameof(storageKey));

        var normalized = storageKey.Replace('\\', '/').TrimStart('/');
        if (normalized.Contains("..", StringComparison.Ordinal))
            throw new InvalidOperationException("Clave de almacenamiento inválida (path traversal detectado).");

        var combined = Path.GetFullPath(Path.Combine(_rootPath, normalized));
        if (!combined.StartsWith(_rootPath, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Acceso fuera del directorio raíz de almacenamiento denegado.");

        return combined;
    }
}
