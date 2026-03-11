namespace SplpBroker.Models;

/// <summary>
/// Configuration for Kafka connection
/// </summary>
public class KafkaConfig
{
    /// <summary>
    /// List of Kafka broker addresses
    /// </summary>
    public string[] Brokers { get; set; } = null!;

    /// <summary>
    /// Unique client identifier
    /// </summary>
    public string ClientId { get; set; } = null!;

    /// <summary>
    /// Consumer group ID (optional)
    /// </summary>
    public string? GroupId { get; set; }

    /// <summary>
    /// Connection timeout in milliseconds (default: 30000)
    /// </summary>
    public int? ConnectionTimeoutMs { get; set; }

    /// <summary>
    /// Request timeout in milliseconds (default: 60000)
    /// </summary>
    public int? RequestTimeoutMs { get; set; }

    /// <summary>
    /// Socket timeout in milliseconds (default: 60000)
    /// </summary>
    public int? SocketTimeoutMs { get; set; }

    /// <summary>
    /// Session timeout in milliseconds (default: 60000)
    /// </summary>
    public int? SessionTimeoutMs { get; set; }

    /// <summary>
    /// Heartbeat interval in milliseconds (default: 5000)
    /// </summary>
    public int? HeartbeatIntervalMs { get; set; }

    /// <summary>
    /// Rebalance timeout in milliseconds (default: 120000)
    /// </summary>
    public int? RebalanceTimeoutMs { get; set; }

    /// <summary>
    /// Producer: Maximum request size in bytes (default: 10485760 = 10MB)
    /// </summary>
    public int? MaxRequestSize { get; set; }

    /// <summary>
    /// Consumer: Maximum bytes per partition in fetch request (default: 10485760 = 10MB)
    /// </summary>
    public int? MaxBytes { get; set; }

    /// <summary>
    /// Consumer: Alias for MaxBytes
    /// </summary>
    public int? MaxBytesPerPartition { get; set; }

    /// <summary>
    /// Consumer: Total fetch size across all partitions (default: 52428800 = 50MB)
    /// </summary>
    public int? FetchMaxBytes { get; set; }

    /// <summary>
    /// Topic: Maximum message size for topic creation (default: 10485760 = 10MB)
    /// </summary>
    public int? MaxMessageBytes { get; set; }

    /// <summary>
    /// SSL/TLS configuration for mTLS
    /// </summary>
    public SslConfig? Ssl { get; set; }

    /// <summary>
    /// Log level (0=None, 1=Error, 2=Warn, 3=Info, 4=Debug)
    /// </summary>
    public int? LogLevel { get; set; }
}

/// <summary>
/// SSL/TLS configuration for Kafka mTLS
/// </summary>
public class SslConfig
{
    /// <summary>
    /// Enable SSL/TLS (default: true for remote brokers)
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Whether to verify server certificate (default: true)
    /// </summary>
    public bool RejectUnauthorized { get; set; } = true;

    /// <summary>
    /// Path to CA certificate file (PEM format)
    /// </summary>
    public string? CaPath { get; set; }

    /// <summary>
    /// Path to client certificate file (PEM format)
    /// </summary>
    public string? CertificatePath { get; set; }

    /// <summary>
    /// Path to client private key file (PEM format)
    /// </summary>
    public string? KeyPath { get; set; }

    /// <summary>
    /// Password for the private key (if encrypted)
    /// </summary>
    public string? KeyPassword { get; set; }

    /// <summary>
    /// SSL endpoint identification algorithm (https or none)
    /// </summary>
    public string? SslEndpointIdentificationAlgorithm { get; set; }
}
