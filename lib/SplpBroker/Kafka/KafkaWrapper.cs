using Confluent.Kafka;
using Confluent.Kafka.Admin;
using Microsoft.Extensions.Logging;
using SplpBroker.Models;

namespace SplpBroker.Kafka;

/// <summary>
/// Wrapper for Kafka producer and consumer operations
/// </summary>
public class KafkaWrapper : IDisposable
{
    private readonly KafkaConfig _config;
    private readonly ILogger<KafkaWrapper>? _logger;
    private IProducer<string, string>? _producer;
    private IConsumer<string, string>? _consumer;
    private bool _disposed;
    private bool _isConsuming;
    private static int _instanceCounter = 0;
    private readonly int _instanceId;

    public KafkaWrapper(KafkaConfig config, ILogger<KafkaWrapper>? logger = null)
    {
        _instanceId = ++_instanceCounter;
        _config = config ?? throw new ArgumentNullException(nameof(config));
        _logger = logger;

        Log($"[KafkaWrapper#{_instanceId}] NEW INSTANCE created for clientId: {config.ClientId}");

        if (_config.Ssl != null)
        {
            Log($"SSL/TLS configuration enabled");
            Log($"  CA Path: {_config.Ssl.CaPath ?? "not set"}");
            Log($"  Certificate Path: {_config.Ssl.CertificatePath ?? "not set"}");
            Log($"  Key Path: {_config.Ssl.KeyPath ?? "not set"}");
        }
    }

    private void Log(string message)
    {
        _logger?.LogInformation(message);
        if (_config.LogLevel >= 3)
        {
            Console.WriteLine(message);
        }
    }

    private void LogDebug(string message)
    {
        _logger?.LogDebug(message);
        if (_config.LogLevel >= 4)
        {
            Console.WriteLine(message);
        }
    }

    private void LogError(string message, Exception? ex = null)
    {
        _logger?.LogError(ex, message);
        Console.Error.WriteLine(message);
    }

    /// <summary>
    /// Connects the Kafka producer
    /// </summary>
    public async Task ConnectProducerAsync()
    {
        if (_producer != null)
            return;

        var maxRequestSize = _config.MaxRequestSize ?? 10485760;

        var producerConfig = new ProducerConfig
        {
            BootstrapServers = string.Join(",", _config.Brokers),
            ClientId = _config.ClientId,
            Acks = Acks.All,
            EnableIdempotence = true,
            MessageTimeoutMs = _config.RequestTimeoutMs ?? 30000,
            RequestTimeoutMs = _config.RequestTimeoutMs ?? 30000,
            MessageMaxBytes = maxRequestSize
        };

        ApplySslConfig(producerConfig);

        _producer = new ProducerBuilder<string, string>(producerConfig)
            .SetErrorHandler((_, e) => LogError($"Kafka producer error: {e.Reason}"))
            .Build();

        Log("Kafka producer connected");
        Log($"  Max request size: {(maxRequestSize / 1024.0 / 1024.0):F2}MB");
        await Task.CompletedTask;
    }

    /// <summary>
    /// Connects the Kafka consumer
    /// </summary>
    public async Task ConnectConsumerAsync(string? groupId = null)
    {
        if (_consumer != null)
            return;

        var consumerGroupId = groupId ?? _config.GroupId ?? _config.ClientId;
        var maxBytes = _config.MaxBytes ?? _config.MaxBytesPerPartition ?? 10485760;
        var fetchMaxBytes = _config.FetchMaxBytes ?? 52428800;

        var consumerConfig = new ConsumerConfig
        {
            BootstrapServers = string.Join(",", _config.Brokers),
            ClientId = _config.ClientId,
            GroupId = consumerGroupId,
            AutoOffsetReset = AutoOffsetReset.Latest,
            EnableAutoCommit = true,
            SessionTimeoutMs = _config.SessionTimeoutMs ?? 60000,
            HeartbeatIntervalMs = _config.HeartbeatIntervalMs ?? 5000,
            MaxPollIntervalMs = _config.RebalanceTimeoutMs ?? 120000,
            PartitionAssignmentStrategy = PartitionAssignmentStrategy.RoundRobin,
            MaxPartitionFetchBytes = maxBytes,
            FetchMaxBytes = fetchMaxBytes
        };

        ApplySslConfig(consumerConfig);

        _consumer = new ConsumerBuilder<string, string>(consumerConfig)
            .SetErrorHandler((_, e) => LogError($"Kafka consumer error: {e.Reason}"))
            .Build();

        Log($"Kafka consumer connected with group: {consumerGroupId}");
        Log($"  Session timeout: {_config.SessionTimeoutMs ?? 60000}ms");
        Log($"  Heartbeat interval: {_config.HeartbeatIntervalMs ?? 5000}ms");
        Log($"  Max bytes per partition: {(maxBytes / 1024.0 / 1024.0):F2}MB");
        Log($"  Total fetch max bytes: {(fetchMaxBytes / 1024.0 / 1024.0):F2}MB");
        await Task.CompletedTask;
    }

    /// <summary>
    /// Gets the producer instance
    /// </summary>
    public IProducer<string, string> GetProducer()
    {
        if (_producer == null)
            throw new InvalidOperationException("Producer not connected. Call ConnectProducerAsync() first.");
        return _producer;
    }

    /// <summary>
    /// Gets the consumer instance
    /// </summary>
    public IConsumer<string, string> GetConsumer()
    {
        if (_consumer == null)
            throw new InvalidOperationException("Consumer not connected. Call ConnectConsumerAsync() first.");
        return _consumer;
    }

    /// <summary>
    /// Sends a message to a Kafka topic
    /// </summary>
    public async Task<(int Partition, long Offset)> SendMessageAsync(string topic, string message, string? key = null, CancellationToken cancellationToken = default)
    {
        var producer = GetProducer();

        var kafkaMessage = new Message<string, string>
        {
            Key = key!,
            Value = message,
            Timestamp = new Timestamp(DateTimeOffset.UtcNow)
        };

        var result = await producer.ProduceAsync(topic, kafkaMessage, cancellationToken);

        LogDebug($"Message sent to topic {result.Topic}, partition {result.Partition.Value}, offset {result.Offset.Value}");

        return (result.Partition.Value, result.Offset.Value);
    }

    /// <summary>
    /// Subscribes to topics and processes messages
    /// </summary>
    public async Task SubscribeAsync(string[] topics, Func<ConsumeResult<string, string>, Task> messageHandler, CancellationToken cancellationToken = default)
    {
        var consumer = GetConsumer();

        if (_isConsuming)
        {
            Log($"[KafkaWrapper#{_instanceId}] Consumer is already running. Ignoring duplicate subscribe() call.");
            return;
        }

        _isConsuming = true;

        consumer.Subscribe(topics);
        Log($"[KafkaWrapper#{_instanceId}] Subscribed to topics: {string.Join(", ", topics)}");

        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    var consumeResult = consumer.Consume(cancellationToken);

                    if (consumeResult?.Message != null)
                    {
                        LogDebug($"Received message from topic {consumeResult.Topic}, partition {consumeResult.Partition.Value}, offset {consumeResult.Offset.Value}");
                        await messageHandler(consumeResult);
                    }
                }
                catch (ConsumeException ex)
                {
                    LogError($"Error consuming message: {ex.Message}", ex);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    LogError($"Unexpected error in message handler: {ex.Message}", ex);
                }
            }
        }
        finally
        {
            _isConsuming = false;
            consumer.Close();
            Log("Consumer closed");
        }
    }

    /// <summary>
    /// Creates topics if they don't exist
    /// </summary>
    public async Task CreateTopicsAsync(string[] topics)
    {
        var adminConfig = new AdminClientConfig
        {
            BootstrapServers = string.Join(",", _config.Brokers)
        };

        ApplySslConfig(adminConfig);

        using var adminClient = new AdminClientBuilder(adminConfig).Build();

        var maxMessageBytes = _config.MaxMessageBytes ?? 10485760;

        var topicSpecs = topics.Select(topic => new TopicSpecification
        {
            Name = topic,
            NumPartitions = 3,
            ReplicationFactor = 1,
            Configs = new Dictionary<string, string>
            {
                { "max.message.bytes", maxMessageBytes.ToString() },
                { "retention.ms", "604800000" }
            }
        }).ToList();

        try
        {
            await adminClient.CreateTopicsAsync(topicSpecs);
            Log($"Topics created: {string.Join(", ", topics)}");
            Log($"  Max message bytes: {(maxMessageBytes / 1024.0 / 1024.0):F2}MB");
        }
        catch (CreateTopicsException ex)
        {
            foreach (var result in ex.Results)
            {
                if (result.Error.Code == ErrorCode.TopicAlreadyExists)
                {
                    Log($"Topic already exists: {result.Topic}");
                }
                else
                {
                    LogError($"Error creating topic {result.Topic}: {result.Error.Reason}");
                }
            }
        }
    }

    /// <summary>
    /// Disconnects from Kafka
    /// </summary>
    public async Task DisconnectAsync()
    {
        if (_producer != null)
        {
            _producer.Flush(TimeSpan.FromSeconds(10));
            _producer.Dispose();
            _producer = null;
            Log("Producer disconnected");
        }

        if (_consumer != null)
        {
            _consumer.Close();
            _consumer.Dispose();
            _consumer = null;
            Log("Consumer disconnected");
        }

        await Task.CompletedTask;
    }

    /// <summary>
    /// Checks if producer is connected
    /// </summary>
    public bool IsProducerConnected => _producer != null;

    /// <summary>
    /// Checks if consumer is connected
    /// </summary>
    public bool IsConsumerConnected => _consumer != null;

    private void ApplySslConfig(ClientConfig clientConfig)
    {
        if (_config.Ssl == null || !_config.Ssl.Enabled)
            return;

        clientConfig.SecurityProtocol = SecurityProtocol.Ssl;

        if (!string.IsNullOrEmpty(_config.Ssl.CaPath))
        {
            if (!File.Exists(_config.Ssl.CaPath))
                throw new FileNotFoundException($"CA certificate file not found: {_config.Ssl.CaPath}");
            clientConfig.SslCaLocation = _config.Ssl.CaPath;
            LogDebug($"SSL CA certificate loaded from: {_config.Ssl.CaPath}");
        }

        if (!string.IsNullOrEmpty(_config.Ssl.CertificatePath))
        {
            if (!File.Exists(_config.Ssl.CertificatePath))
                throw new FileNotFoundException($"Client certificate file not found: {_config.Ssl.CertificatePath}");
            clientConfig.SslCertificateLocation = _config.Ssl.CertificatePath;
            LogDebug($"SSL client certificate loaded from: {_config.Ssl.CertificatePath}");
        }

        if (!string.IsNullOrEmpty(_config.Ssl.KeyPath))
        {
            if (!File.Exists(_config.Ssl.KeyPath))
                throw new FileNotFoundException($"Client private key file not found: {_config.Ssl.KeyPath}");
            clientConfig.SslKeyLocation = _config.Ssl.KeyPath;
            LogDebug($"SSL client private key loaded from: {_config.Ssl.KeyPath}");
        }

        if (!string.IsNullOrEmpty(_config.Ssl.KeyPassword))
        {
            clientConfig.SslKeyPassword = _config.Ssl.KeyPassword;
            LogDebug("SSL key password configured");
        }

        if (!string.IsNullOrEmpty(_config.Ssl.SslEndpointIdentificationAlgorithm))
        {
            clientConfig.SslEndpointIdentificationAlgorithm = _config.Ssl.SslEndpointIdentificationAlgorithm == "https"
                ? SslEndpointIdentificationAlgorithm.Https
                : SslEndpointIdentificationAlgorithm.None;
        }
        else
        {
            clientConfig.SslEndpointIdentificationAlgorithm = SslEndpointIdentificationAlgorithm.Https;
        }

        Log("SSL/TLS configuration applied to Kafka client");
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            DisconnectAsync().GetAwaiter().GetResult();
            _disposed = true;
        }
        GC.SuppressFinalize(this);
    }
}
