/**
 * SPLP Broker Example Application
 *
 * Flow:
 * 1. Receive encrypted message from Kafka (nik, no_kk)
 * 2. Decrypt payload
 * 3. Validate data
 * 4. Encrypt result (nik, no_kk, status)
 * 5. Publish to command-center-inbox
 *
 * Usage:
 *   dotnet run
 */

using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Confluent.Kafka;
using SplpBroker.Kafka;
using SplpBroker.Crypto;
using SplpBroker.Tracing;
using SplpBroker.Models;
using SplpBroker.Utils;

// =============================================================================
// CONFIGURATION
// =============================================================================

var config = new AppConfig
{
    // Kafka Configuration
    KafkaHosts = Environment.GetEnvironmentVariable("KAFKA_HOSTS") ?? "splp-kafka.layanan.go.id:443",
    KafkaClientId = Environment.GetEnvironmentVariable("KAFKA_CLIENT_ID") ?? "splp-service",
    KafkaGroupId = Environment.GetEnvironmentVariable("KAFKA_GROUP_ID") ?? "splp-consumer-group",
    KafkaInboxTopic = Environment.GetEnvironmentVariable("KAFKA_INBOX_TOPIC") ?? "testing-inbox",

    // Seal API Configuration
    SealApiUrl = Environment.GetEnvironmentVariable("SEAL_API_URL") ?? "https://192.168.112.153:2798",
    SealApiTimeout = int.Parse(Environment.GetEnvironmentVariable("SEAL_API_TIMEOUT") ?? "30000"),

    // Certificate Paths
    CertsPath = Environment.GetEnvironmentVariable("CERTS_PATH") ?? Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "certs"),

    // Tracing Configuration
    ServiceName = Environment.GetEnvironmentVariable("SERVICE_NAME") ?? "service_testing",
    TempoEndpoint = Environment.GetEnvironmentVariable("TEMPO_ENDPOINT") ?? "http://splp-tempo-http.layanan.go.id/v1/traces",
    TracingEnabled = Environment.GetEnvironmentVariable("TRACING_ENABLED") != "false",

    // Processing Configuration
    MaxConcurrentMessages = int.Parse(Environment.GetEnvironmentVariable("MAX_CONCURRENT_MESSAGES") ?? "25"),
    VerboseLogs = Environment.GetEnvironmentVariable("VERBOSE_LOGS") == "true",
    EnableEncryptionLogging = Environment.GetEnvironmentVariable("ENABLE_ENCRYPTION_LOGGING") == "true",

    // Public Key for Encryption
    PublicKeys = new[]
    {
        "-----BEGIN PUBLIC KEY-----\nMIIBojANBgkqhkiG9w0BAQEFAAOCAY8AMIIBigKCAYEAsZETxaoX2xeL+YZXijZr\nqCRgg7KgdNYB5fmpIo7ldgKmTa2EGC3BYTxCkN/W9iUnuXECxjYw8S7r5lTXX7rF\nbNXab6D53bgxrq1FDf1CzAvIPe2QdgomA2k+6ZWSQ9gFZior6BWnDOj8rNfzCs88\n+ZNz7PWBIfuKoMXC9RnPaVnxGyJv+k8/DKwWmvJjEotezgOb5b/CyCu2kokGy1kj\nxG4WHToi/9dGC2+RVZwhz82mwUqEr4NWTTrBuDKtepEEEyQ8LpfoWqADBMm8V5QX\neR99cAJTbKTMRjgRkdwW23Zw8/TuAXipqCk+2b07l9wpNX4WnL7b6hkJAh79F3gm\npifL6dXzSLundKLRcAMOKcspqzbDYZDU8BfHowIQhULkiT9nHkYAFxobqGZP4N1L\nYcFn0dLxbmfdc1ZcreimFlkuZtfBpVouMeX9ftOgbFa/XGy3IHLu0RElLpWsnj4u\nbMCjUZjBocKdirqIV/NYlashds22oTrFaWO5fGDPnZ7fAgMBAAE=\n-----END PUBLIC KEY-----\n"
    }
};

// =============================================================================
// MAIN APPLICATION
// =============================================================================

PrintConfig(config);

// Initialize tracing
TracerService.InitTracing(new TracingConfig
{
    ServiceName = config.ServiceName,
    TempoEndpoint = config.TempoEndpoint,
    Enabled = config.TracingEnabled
});

Console.WriteLine(new string('=', 60));
Console.WriteLine($"{config.ServiceName} - Verification Service");
Console.WriteLine($"Instance ID: {config.InstanceId}");
Console.WriteLine(new string('=', 60));
Console.WriteLine();

// Create JsonEncryptor instance
var encryptorConfig = GetEncryptorConfig(config);
using var encryptor = new JsonEncryptor(encryptorConfig);
Console.WriteLine("JsonEncryptor initialized");
Console.WriteLine($"  API URL: {encryptorConfig.ApiBaseUrl}");
Console.WriteLine();

const string TARGET_SERVICE = "service_testing";

// Create Kafka wrapper
var kafkaConfig = GetKafkaConfig(config);
using var kafka = new KafkaWrapper(kafkaConfig);
await kafka.ConnectProducerAsync();
await kafka.ConnectConsumerAsync();

// Concurrency control
var maxConcurrent = config.MaxConcurrentMessages;
var processingCount = 0;
var totalProcessed = 0;
var totalErrors = 0;
var lockObj = new object();

Console.WriteLine("Connected to Kafka");
Console.WriteLine($"  Subscribe: {config.KafkaInboxTopic}");
Console.WriteLine("  Publish to: command-center-inbox");
Console.WriteLine();

// Stats timer
var statsTimer = new Timer(_ =>
{
    lock (lockObj)
    {
        Console.WriteLine($"Stats: {totalProcessed} processed, {totalErrors} errors, {processingCount}/{maxConcurrent} active");
    }
}, null, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));

// Cancellation token for graceful shutdown
using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (s, e) =>
{
    e.Cancel = true;
    Console.WriteLine("\nShutting down...");
    cts.Cancel();
};

Console.WriteLine("Service running. Press Ctrl+C to exit.");
Console.WriteLine();

// Subscribe to inbox topic
try
{
    await kafka.SubscribeAsync(new[] { config.KafkaInboxTopic }, async (consumeResult) =>
    {
        await ProcessMessage(consumeResult);
    }, cts.Token);
}
catch (OperationCanceledException)
{
    // Expected on shutdown
}
finally
{
    statsTimer.Dispose();
    await kafka.DisconnectAsync();
    TracerService.ShutdownTracing();
}

// =============================================================================
// MESSAGE PROCESSING
// =============================================================================

async Task ProcessMessage(ConsumeResult<string, string> consumeResult)
{
    // Wait if at capacity
    while (true)
    {
        lock (lockObj)
        {
            if (processingCount < maxConcurrent)
            {
                processingCount++;
                break;
            }
        }
        await Task.Delay(10);
    }

    var startTime = DateTime.UtcNow;

    await TracerService.WithSpanAsync("process-message", async (activity) =>
    {
        try
        {
            var messageValue = consumeResult.Message?.Value;
            if (string.IsNullOrEmpty(messageValue))
            {
                return;
            }

            var parsedMsg = JsonSerializer.Deserialize<IncomingMessage>(messageValue);
            var requestId = parsedMsg?.RequestId ?? "unknown";

            if (string.IsNullOrEmpty(parsedMsg?.Data))
            {
                throw new Exception("Invalid message: missing data field");
            }

            // 1. Decrypt incoming message
            TracerService.AddSpanEvent(activity, "decrypt-start");
            var encryptedData = new EncryptedJson
            {
                RequestId = requestId,
                Data = parsedMsg.Data,
                Timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                EncryptionMethod = "seal-api"
            };

            var decrypted = await encryptor.DecryptAsync<VerificationRequest>(encryptedData);
            var nik = decrypted.Data.Nik;
            var noKk = decrypted.Data.NoKk;
            TracerService.AddSpanEvent(activity, "decrypt-complete");

            // 2. Validate data
            TracerService.AddSpanEvent(activity, "validation-start");
            var isValid = !string.IsNullOrEmpty(nik) &&
                          !string.IsNullOrEmpty(noKk) &&
                          nik.Length == 16 &&
                          noKk.Length == 16;
            TracerService.AddSpanEvent(activity, "validation-complete");

            // 3. Prepare response
            var response = new VerificationResponse
            {
                Nik = nik,
                NoKk = noKk,
                Status = isValid
            };

            // 4. Encrypt response
            TracerService.AddSpanEvent(activity, "encrypt-start");
            var encrypted = await encryptor.EncryptAsync(response, requestId);
            TracerService.AddSpanEvent(activity, "encrypt-complete");

            // 5. Publish to command-center-inbox
            var outgoingMessage = new OutgoingMessage
            {
                RequestId = requestId,
                WorkerName = TARGET_SERVICE,
                Data = encrypted.Data
            };

            await kafka.SendMessageAsync(
                "command-center-inbox",
                JsonSerializer.Serialize(outgoingMessage),
                requestId
            );
            TracerService.AddSpanEvent(activity, "message-sent");

            var duration = (DateTime.UtcNow - startTime).TotalMilliseconds;
            TracerService.AddSpanAttributes(activity, new Dictionary<string, object>
            {
                { "request_id", requestId },
                { "status", isValid },
                { "duration_ms", duration }
            });

            Console.WriteLine($"[{requestId}] nik={nik}, no_kk={noKk} => status={isValid} ({duration:F0}ms)");

            lock (lockObj)
            {
                totalProcessed++;
            }
        }
        catch (Exception ex)
        {
            lock (lockObj)
            {
                totalErrors++;
            }
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            Console.Error.WriteLine($"Error: {ex.Message}");
        }
        finally
        {
            lock (lockObj)
            {
                processingCount--;
            }
        }
    });
}

// =============================================================================
// HELPER FUNCTIONS
// =============================================================================

static KafkaConfig GetKafkaConfig(AppConfig config)
{
    var brokers = config.KafkaHosts.Split(',').Select(b => b.Trim()).ToArray();
    var isLocalBroker = brokers.Length == 1 &&
        (brokers[0] == "localhost:9092" || brokers[0].StartsWith("127.0.0.1:"));

    var kafkaConfig = new KafkaConfig
    {
        Brokers = brokers,
        ClientId = $"{config.KafkaClientId}-{config.InstanceId}",
        GroupId = config.KafkaGroupId,
        ConnectionTimeoutMs = 30000,
        RequestTimeoutMs = 60000,
        SocketTimeoutMs = 60000,
        SessionTimeoutMs = 60000,
        HeartbeatIntervalMs = 5000,
        RebalanceTimeoutMs = 120000,
        MaxRequestSize = 10485760,
        MaxBytes = 10485760,
        FetchMaxBytes = 52428800,
        LogLevel = config.VerboseLogs ? 4 : 1
    };

    // Add SSL configuration for remote brokers
    if (!isLocalBroker)
    {
        var kafkaCertsPath = Path.Combine(config.CertsPath, "kafka");
        var caPath = Path.Combine(kafkaCertsPath, "ca.pem");
        var certPath = Path.Combine(kafkaCertsPath, "client.crt");
        var keyPath = Path.Combine(kafkaCertsPath, "client.key");

        if (File.Exists(caPath) && File.Exists(certPath) && File.Exists(keyPath))
        {
            kafkaConfig.Ssl = new SslConfig
            {
                Enabled = true,
                CaPath = caPath,
                CertificatePath = certPath,
                KeyPath = keyPath,
                RejectUnauthorized = true
            };
        }
        else
        {
            Console.WriteLine("Warning: Kafka SSL certificates not found, running without SSL");
        }
    }

    return kafkaConfig;
}

static JsonEncryptorConfig GetEncryptorConfig(AppConfig config)
{
    var sealCertsPath = Path.Combine(config.CertsPath, "seal");
    var clientCertPath = Path.Combine(sealCertsPath, "client.crt");
    var clientKeyPath = Path.Combine(sealCertsPath, "client.key");
    var caPath = Path.Combine(sealCertsPath, "ca.pem");

    var tlsConfig = new TlsConfig
    {
        ClientCertPath = clientCertPath,
        ClientKeyPath = clientKeyPath,
        RejectUnauthorized = false
    };

    // Only add caPath if CA file exists
    if (File.Exists(caPath))
    {
        tlsConfig.CaPath = caPath;
    }

    return new JsonEncryptorConfig
    {
        ApiBaseUrl = config.SealApiUrl,
        PublicKeys = config.PublicKeys,
        ApiTimeout = config.SealApiTimeout,
        TlsConfig = tlsConfig,
        RequestIdPrefix = "splp",
        EnableLogging = config.EnableEncryptionLogging
    };
}

static void PrintConfig(AppConfig config)
{
    Console.WriteLine();
    Console.WriteLine(new string('=', 60));
    Console.WriteLine("SPLP Configuration");
    Console.WriteLine(new string('=', 60));
    Console.WriteLine();
    Console.WriteLine("Kafka:");
    Console.WriteLine($"  Hosts: {config.KafkaHosts}");
    Console.WriteLine($"  Client ID: {config.KafkaClientId}-{config.InstanceId}");
    Console.WriteLine($"  Group ID: {config.KafkaGroupId}");
    Console.WriteLine($"  Inbox Topic: {config.KafkaInboxTopic}");
    Console.WriteLine();
    Console.WriteLine("Seal API:");
    Console.WriteLine($"  URL: {config.SealApiUrl}");
    Console.WriteLine($"  Timeout: {config.SealApiTimeout}ms");
    Console.WriteLine();
    Console.WriteLine("Tracing:");
    Console.WriteLine($"  Service Name: {config.ServiceName}");
    Console.WriteLine($"  Tempo Endpoint: {config.TempoEndpoint}");
    Console.WriteLine($"  Enabled: {config.TracingEnabled}");
    Console.WriteLine();
    Console.WriteLine("Processing:");
    Console.WriteLine($"  Instance ID: {config.InstanceId}");
    Console.WriteLine($"  Max Concurrent: {config.MaxConcurrentMessages}");
    Console.WriteLine($"  Verbose Logs: {config.VerboseLogs}");
    Console.WriteLine();
    Console.WriteLine(new string('=', 60));
    Console.WriteLine();
}

// =============================================================================
// TYPE DECLARATIONS (must be after top-level statements)
// =============================================================================

public record VerificationRequest
{
    [JsonPropertyName("nik")]
    public string Nik { get; init; } = null!;

    [JsonPropertyName("no_kk")]
    public string NoKk { get; init; } = null!;
}

public record VerificationResponse
{
    [JsonPropertyName("nik")]
    public string Nik { get; init; } = null!;

    [JsonPropertyName("no_kk")]
    public string NoKk { get; init; } = null!;

    [JsonPropertyName("status")]
    public bool Status { get; init; }
}

public record IncomingMessage
{
    [JsonPropertyName("request_id")]
    public string? RequestId { get; init; }

    [JsonPropertyName("data")]
    public string? Data { get; init; }
}

public record OutgoingMessage
{
    [JsonPropertyName("request_id")]
    public string RequestId { get; init; } = null!;

    [JsonPropertyName("worker_name")]
    public string WorkerName { get; init; } = null!;

    [JsonPropertyName("data")]
    public string Data { get; init; } = null!;
}

public class AppConfig
{
    // Kafka
    public string KafkaHosts { get; set; } = null!;
    public string KafkaClientId { get; set; } = null!;
    public string KafkaGroupId { get; set; } = null!;
    public string KafkaInboxTopic { get; set; } = null!;

    // Seal API
    public string SealApiUrl { get; set; } = null!;
    public int SealApiTimeout { get; set; }

    // Certificates
    public string CertsPath { get; set; } = null!;

    // Tracing
    public string ServiceName { get; set; } = null!;
    public string TempoEndpoint { get; set; } = null!;
    public bool TracingEnabled { get; set; }

    // Processing
    public int MaxConcurrentMessages { get; set; }
    public bool VerboseLogs { get; set; }
    public bool EnableEncryptionLogging { get; set; }

    // Public Keys
    public string[] PublicKeys { get; set; } = null!;

    // Instance ID (auto-generated)
    public string InstanceId { get; } = Guid.NewGuid().ToString("N").Substring(0, 7);
}
