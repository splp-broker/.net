# SPLP Broker .NET

A comprehensive .NET library for SPLP messaging over Kafka with built-in asymmetric encryption via Seal API, OpenTelemetry distributed tracing, circuit breaker, retry patterns, and security sanitization.

## Project Structure

```
.net/
├── certs/                          # SSL/TLS Certificates
│   ├── kafka/                      # Kafka mTLS certificates
│   │   ├── ca.pem                  # CA certificate
│   │   ├── client.crt              # Client certificate
│   │   └── client.key              # Client private key
│   └── seal/                       # Seal API mTLS certificates
│       ├── ca.pem                  # CA certificate (optional)
│       ├── client.crt              # Client certificate
│       └── client.key              # Client private key
├── lib/                            # Package Library
│   └── SplpBroker/                 # NuGet package source
│       ├── Crypto/                 # Encryption utilities
│       ├── Kafka/                  # Kafka wrapper
│       ├── Models/                 # Data models
│       ├── Tracing/                # OpenTelemetry tracing
│       ├── Utils/                  # Utilities (CircuitBreaker, Retry, Sanitizer)
│       └── SplpBroker.csproj       # Package project file
├── example/                        # Example Code
│   └── SplpBroker.Example/         # Example application
│       └── Program.cs              # Sample implementation
└── SplpBroker.sln                  # Solution file
```

## Features

- **Kafka Wrapper**: Easy-to-use Kafka producer and consumer with SSL/mTLS support
- **JSON Encryption**: Asymmetric encryption using Seal API with broadcast support
- **Distributed Tracing**: OpenTelemetry integration with Tempo endpoint support
- **Circuit Breaker**: Fault tolerance pattern to prevent cascading failures
- **Retry Manager**: Exponential backoff retry mechanism with jitter
- **Security Sanitization**: XSS protection, injection prevention, and input validation

## Quick Start

### 1. Build the Library

```bash
cd lib/SplpBroker
dotnet build
dotnet pack
```

### 2. Run the Example

```bash
cd example/SplpBroker.Example
dotnet run
```

### 3. Install as NuGet Package

After building, the NuGet package will be in `lib/SplpBroker/nupkgs/`. You can install it locally:

```bash
dotnet add package SplpBroker --source ./lib/SplpBroker/nupkgs
```

## Configuration

### Environment Variables

| Variable | Default | Description |
|----------|---------|-------------|
| `KAFKA_HOSTS` | `splp-kafka.layanan.go.id:443` | Kafka broker addresses |
| `KAFKA_CLIENT_ID` | `splp-service` | Kafka client ID |
| `KAFKA_GROUP_ID` | `splp-consumer-group` | Consumer group ID |
| `KAFKA_INBOX_TOPIC` | `testing-inbox` | Topic to subscribe |
| `SEAL_API_URL` | `https://192.168.112.153:2798` | Seal API endpoint |
| `SEAL_API_TIMEOUT` | `30000` | API timeout in ms |
| `CERTS_PATH` | `./certs` | Path to certificates |
| `SERVICE_NAME` | `service_testing` | Service name for tracing |
| `TEMPO_ENDPOINT` | `http://splp-tempo-http.layanan.go.id/v1/traces` | Tempo endpoint |
| `TRACING_ENABLED` | `true` | Enable/disable tracing |
| `MAX_CONCURRENT_MESSAGES` | `25` | Max concurrent processing |
| `VERBOSE_LOGS` | `false` | Enable verbose logging |
| `ENABLE_ENCRYPTION_LOGGING` | `false` | Enable encryption logging |

## Usage Examples

### Basic Kafka Producer/Consumer

```csharp
using SplpBroker.Kafka;
using SplpBroker.Models;

var kafkaConfig = new KafkaConfig
{
    Brokers = new[] { "localhost:9092" },
    ClientId = "my-client",
    GroupId = "my-group"
};

using var kafka = new KafkaWrapper(kafkaConfig);
await kafka.ConnectProducerAsync();
await kafka.ConnectConsumerAsync();

// Send message
await kafka.SendMessageAsync("my-topic", "Hello World", "key-1");

// Subscribe to messages
await kafka.SubscribeAsync(new[] { "my-topic" }, async (result) =>
{
    Console.WriteLine($"Received: {result.Message.Value}");
});
```

### JSON Encryption

```csharp
using SplpBroker.Crypto;
using SplpBroker.Models;

var encryptorConfig = new JsonEncryptorConfig
{
    ApiBaseUrl = "https://seal-api:2798",
    PublicKeys = new[] { "-----BEGIN PUBLIC KEY-----\n...\n-----END PUBLIC KEY-----" },
    EnableLogging = true
};

using var encryptor = new JsonEncryptor(encryptorConfig);

// Encrypt
var payload = new { nik = "1234567890123456", no_kk = "1234567890123456" };
var encrypted = await encryptor.EncryptAsync(payload);

// Decrypt
var decrypted = await encryptor.DecryptAsync<MyPayload>(encrypted);
```

### Circuit Breaker

```csharp
using SplpBroker.Utils;

var circuitBreaker = new CircuitBreaker(new CircuitBreakerConfig
{
    FailureThreshold = 5,
    RecoveryTimeout = 30000,
    MonitoringPeriod = 60000
});

var result = await circuitBreaker.ExecuteAsync(async () =>
{
    return await SomeUnreliableOperation();
});
```

### Retry Manager

```csharp
using SplpBroker.Utils;

var retryManager = new RetryManager(RetryConfigs.Standard);

var result = await retryManager.ExecuteAsync(async () =>
{
    return await SomeFlakeyOperation();
});
```

### Distributed Tracing

```csharp
using SplpBroker.Tracing;

TracerService.InitTracing(new TracingConfig
{
    ServiceName = "my-service",
    TempoEndpoint = "http://tempo:4318/v1/traces",
    Enabled = true
});

await TracerService.WithSpanAsync("my-operation", async (activity) =>
{
    TracerService.AddSpanEvent(activity, "step-1");
    await DoSomething();
    TracerService.AddSpanEvent(activity, "step-2");
});
```

## License

MIT License
