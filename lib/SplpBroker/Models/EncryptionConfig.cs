namespace SplpBroker.Models;

/// <summary>
/// Configuration for JSON encryption
/// </summary>
public class JsonEncryptorConfig
{
    /// <summary>
    /// Base URL of the Seal API (e.g., 'https://192.168.112.153:2798')
    /// </summary>
    public string ApiBaseUrl { get; set; } = null!;

    /// <summary>
    /// Request timeout in milliseconds (default: 30000)
    /// </summary>
    public int ApiTimeout { get; set; } = 30000;

    /// <summary>
    /// TLS/SSL configuration
    /// </summary>
    public TlsConfig? TlsConfig { get; set; }

    /// <summary>
    /// Array of PEM format public keys for encryption
    /// </summary>
    public string[] PublicKeys { get; set; } = null!;

    /// <summary>
    /// Prefix for generated request IDs (default: "enc")
    /// </summary>
    public string RequestIdPrefix { get; set; } = "enc";

    /// <summary>
    /// Enable detailed logging (default: false)
    /// </summary>
    public bool EnableLogging { get; set; } = false;
}

/// <summary>
/// TLS/SSL configuration for Seal API
/// </summary>
public class TlsConfig
{
    /// <summary>
    /// Path to client certificate file
    /// </summary>
    public string? ClientCertPath { get; set; }

    /// <summary>
    /// Path to client private key file
    /// </summary>
    public string? ClientKeyPath { get; set; }

    /// <summary>
    /// Path to CA certificate file
    /// </summary>
    public string? CaPath { get; set; }

    /// <summary>
    /// Whether to verify server certificate (default: false)
    /// </summary>
    public bool RejectUnauthorized { get; set; } = false;
}

/// <summary>
/// Legacy encryption configuration (for AES-256-GCM)
/// </summary>
public class EncryptionConfig
{
    /// <summary>
    /// 32-byte hex string for AES-256 encryption
    /// </summary>
    public string EncryptionKey { get; set; } = null!;

    /// <summary>
    /// Base URL for asymmetric encryption API
    /// </summary>
    public string? ApiBaseUrl { get; set; }

    /// <summary>
    /// PEM-formatted public key for asymmetric encryption
    /// </summary>
    public string? PublicKey { get; set; }

    /// <summary>
    /// Path to CA certificate file for mTLS
    /// </summary>
    public string? CaCertPath { get; set; }

    /// <summary>
    /// Path to client certificate file for mTLS
    /// </summary>
    public string? ClientCertPath { get; set; }

    /// <summary>
    /// Path to client private key file for mTLS
    /// </summary>
    public string? ClientKeyPath { get; set; }
}

/// <summary>
/// Complete messaging configuration
/// </summary>
public class MessagingConfig
{
    /// <summary>
    /// Kafka configuration
    /// </summary>
    public KafkaConfig Kafka { get; set; } = null!;

    /// <summary>
    /// Encryption configuration
    /// </summary>
    public EncryptionConfig Encryption { get; set; } = null!;

    /// <summary>
    /// Tempo tracing endpoint
    /// </summary>
    public string? TempoEndpoint { get; set; }
}
