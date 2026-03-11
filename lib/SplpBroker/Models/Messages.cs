using System.Text.Json.Serialization;

namespace SplpBroker.Models;

/// <summary>
/// Request message structure
/// </summary>
public class RequestMessage<T>
{
    [JsonPropertyName("request_id")]
    public string RequestId { get; set; } = null!;

    [JsonPropertyName("payload")]
    public T Payload { get; set; } = default!;

    [JsonPropertyName("timestamp")]
    public long Timestamp { get; set; }
}

/// <summary>
/// Response message structure
/// </summary>
public class ResponseMessage<T>
{
    [JsonPropertyName("request_id")]
    public string RequestId { get; set; } = null!;

    [JsonPropertyName("payload")]
    public T Payload { get; set; } = default!;

    [JsonPropertyName("timestamp")]
    public long Timestamp { get; set; }

    [JsonPropertyName("success")]
    public bool Success { get; set; }

    [JsonPropertyName("error")]
    public string? Error { get; set; }
}

/// <summary>
/// Encrypted message structure
/// </summary>
public class EncryptedMessage
{
    [JsonPropertyName("request_id")]
    public string? RequestId { get; set; }

    [JsonPropertyName("data")]
    public string Data { get; set; } = null!;

    [JsonPropertyName("worker_name")]
    public string? WorkerName { get; set; }

    [JsonPropertyName("source_topic")]
    public string? SourceTopic { get; set; }

    [JsonPropertyName("iv")]
    public string? Iv { get; set; }

    [JsonPropertyName("tag")]
    public string? Tag { get; set; }
}

/// <summary>
/// Encrypted JSON output format
/// </summary>
public class EncryptedJson
{
    public string? RequestId { get; set; }
    public string Data { get; set; } = null!;
    public string? WorkerName { get; set; }
    public string? SourceTopic { get; set; }
    public string EncryptionMethod { get; set; } = "seal-api";
    public long? Timestamp { get; set; }
}

/// <summary>
/// Decrypted JSON output format
/// </summary>
public class DecryptedJson<T>
{
    public T Data { get; set; } = default!;
    public string? RequestId { get; set; }
    public long Timestamp { get; set; }
}

/// <summary>
/// Log entry structure
/// </summary>
public class LogEntry
{
    public string RequestId { get; set; } = null!;
    public DateTime Timestamp { get; set; }
    public string Type { get; set; } = null!;
    public string Topic { get; set; } = null!;
    public object Payload { get; set; } = null!;
    public bool? Success { get; set; }
    public string? Error { get; set; }
    public long? DurationMs { get; set; }
}
