namespace EleosHope.Api.Endpoints;

/// <summary>
/// Media storage configuration (section "Media", values from .env):
/// the five flow videos live once in local SeaweedFS (S3 compatible,
/// Arlex 2026-12-29; MinIO discarded, its community edition is no
/// longer maintained) and the Api serves them under /unirse/videos/.
/// The bucket is never public and the S3 port is never exposed through
/// the tunnel: only the Api reads it, on the internal network (or
/// loopback when the Api runs as a local process).
/// </summary>
public sealed class MediaSettings
{
    /// <summary>Internal S3 endpoint of SeaweedFS (no trailing slash needed).</summary>
    public string S3Endpoint { get; set; } = "http://localhost:18333";
    public string Bucket { get; set; } = "eleos-media";
    /// <summary>Key prefix inside the bucket.</summary>
    public string FlowVideosPrefix { get; set; } = "flow-videos";
}
