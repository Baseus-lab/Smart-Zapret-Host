// C# 5, .NET Framework 4.8. DTOs only. No process or firewall changes.
using System;
using System.Threading;
using System.Threading.Tasks;
namespace SmartZapretHost
{
    public sealed class ProbeRequest
    {
        public int Version { get; set; }
        public string RunId { get; set; }
        public long NetworkEpoch { get; set; }
        public string CatalogSha256 { get; set; }
        public string Group { get; set; }
        public string RecipeId { get; set; }
        public string TargetId { get; set; }
        public string Family { get; set; } // ipv4 or ipv6
        public string Stack { get; set; }
        public int BudgetMs { get; set; }
    }

    public sealed class ProbeResult
    {
        internal bool SystemTlsArgumentError;
        public string RunId { get; set; }
        public long NetworkEpoch { get; set; }
        public string RecipeId { get; set; }
        public string TargetId { get; set; }
        public string Status { get; set; }
        // Null on success or if unavailable. Stable codes include TCP_RST, TCP_TIMEOUT,
        // TLS_TIMEOUT, CERT_ERROR, STALL_16_20_KIB, CANCELLED and NETWORK_CHANGED.
        public string ErrorCode { get; set; }
        // Redacted detail, max 256 chars. Never use as a decision key.
        public string ErrorDetail { get; set; }
        // Elapsed monotonic ms from probe start, first passage of HTTP body KiB.
        // Exactly 8 elements when supplied. Null for unreached thresholds.
        // Order: 1, 8, 16, 20, 32, 64, 128, 256. Index 5 equals To64KiBMs.
        public int?[] CheckpointsMs { get; set; }
        public string Stage { get; set; }
        public string Stack { get; set; }
        public string Family { get; set; }
        public string Alpn { get; set; }
        public int? HelloBytes { get; set; }
        public int? HttpStatus { get; set; }
        public bool? CertificateOk { get; set; }
        public bool? DigestOk { get; set; }
        public int? ConnectMs { get; set; }
        public int? TlsMs { get; set; }
        public int? TtfbMs { get; set; }
        public int? To64KiBMs { get; set; }
        public int? MaxIdleMs { get; set; }
        public int BodyBytes { get; set; }
    }

    // One exclusive session per network epoch. Dispose rolls back unless committed.
    public interface IAutoTuneSession : IDisposable
    {
        Task<ProbeResult> ProbeAsync(ProbeRequest request, CancellationToken token);
        Task CommitAsync(string validatedPlanId, long networkEpoch, CancellationToken token);
        void Rollback();
    }

    public interface IAutoTuneBackend
    {
        IAutoTuneSession Begin(string runId, long networkEpoch, int leaseMs);
    }
}
