# SplpBroker

A comprehensive .NET library for SPLP messaging over Kafka with built-in asymmetric encryption via Seal API, OpenTelemetry distributed tracing, circuit breaker, retry patterns, and security sanitization.

## Features

- **Kafka Wrapper**: Easy-to-use Kafka producer and consumer with SSL/mTLS support
- **JSON Encryption**: Asymmetric encryption using Seal API with broadcast support
- **Distributed Tracing**: OpenTelemetry integration with Tempo endpoint support
- **Circuit Breaker**: Fault tolerance pattern to prevent cascading failures
- **Retry Manager**: Exponential backoff retry mechanism with jitter
- **Security Sanitization**: XSS protection, injection prevention, and input validation

## Installation

```bash
dotnet add package SplpBroker
```

## Quick Start

```csharp
using SplpBroker;
using SplpBroker.Kafka;
using SplpBroker.Crypto;
using SplpBroker.Tracing;

// Initialize tracing
TracerService.InitTracing(new TracingConfig
{
    ServiceName = "my-service",
    TempoEndpoint = "http://tempo:4318/v1/traces",
    Enabled = true
});

// Create Kafka wrapper
var kafkaConfig = new KafkaConfig
{
    Brokers = new[] { "localhost:9092" },
    ClientId = "my-client",
    GroupId = "my-group"
};

using var kafka = new KafkaWrapper(kafkaConfig);
await kafka.ConnectProducerAsync();
await kafka.ConnectConsumerAsync();

// Create JSON encryptor
var encryptorConfig = new JsonEncryptorConfig
{
    ApiBaseUrl = "https://seal-api:2798",
    PublicKeys = new[] { "-----BEGIN PUBLIC KEY-----\n...\n-----END PUBLIC KEY-----" },
    EnableLogging = true
};

var encryptor = new JsonEncryptor(encryptorConfig);

// Encrypt and send message
var payload = new { nik = "1234567890123456", no_kk = "1234567890123456" };
var encrypted = await encryptor.EncryptAsync(payload);
await kafka.SendMessageAsync("my-topic", encrypted.Data, encrypted.RequestId);
```

## Configuration

### Kafka Configuration

```csharp
var kafkaConfig = new KafkaConfig
{
    Brokers = new[] { "broker1:9092", "broker2:9092" },
    ClientId = "my-service",
    GroupId = "my-consumer-group",
    SessionTimeoutMs = 60000,
    HeartbeatIntervalMs = 5000,
    MaxRequestSize = 10485760, // 10MB
    Ssl = new SslConfig
    {
        CaPath = "certs/kafka/ca.pem",
        CertificatePath = "certs/kafka/client.crt",
        KeyPath = "certs/kafka/client.key"
    }
};
```

### Encryption Configuration

```csharp
var encryptorConfig = new JsonEncryptorConfig
{
    ApiBaseUrl = "https://seal-api:2798",
    ApiTimeout = 30000,
    PublicKeys = new[] { publicKey1, publicKey2 },
    TlsConfig = new TlsConfig
    {
        ClientCertPath = "certs/seal/client.crt",
        ClientKeyPath = "certs/seal/client.key",
        CaPath = "certs/seal/ca.pem",
        RejectUnauthorized = false
    },
    RequestIdPrefix = "splp",
    EnableLogging = false
};
```

## License

MIT License
