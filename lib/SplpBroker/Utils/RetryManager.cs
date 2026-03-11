namespace SplpBroker.Utils;

/// <summary>
/// Configuration for retry mechanism
/// </summary>
public class RetryConfig
{
    /// <summary>
    /// Maximum number of retry attempts
    /// </summary>
    public int MaxAttempts { get; set; } = 3;

    /// <summary>
    /// Base delay in milliseconds
    /// </summary>
    public int BaseDelay { get; set; } = 500;

    /// <summary>
    /// Maximum delay in milliseconds
    /// </summary>
    public int MaxDelay { get; set; } = 5000;

    /// <summary>
    /// Backoff multiplier for exponential backoff
    /// </summary>
    public double BackoffMultiplier { get; set; } = 2.0;

    /// <summary>
    /// Whether to add jitter to delays
    /// </summary>
    public bool Jitter { get; set; } = true;
}

/// <summary>
/// Retry Manager with Exponential Backoff
/// Provides automatic retry for transient failures
/// </summary>
public class RetryManager
{
    private readonly RetryConfig _config;
    private readonly Random _random = new();

    public RetryManager(RetryConfig config)
    {
        _config = config ?? throw new ArgumentNullException(nameof(config));
    }

    /// <summary>
    /// Execute a function with retry logic
    /// </summary>
    public async Task<T> ExecuteAsync<T>(Func<Task<T>> fn, Func<Exception, bool>? isRetryableError = null)
    {
        Exception? lastError = null;

        for (int attempt = 1; attempt <= _config.MaxAttempts; attempt++)
        {
            try
            {
                return await fn();
            }
            catch (Exception ex)
            {
                lastError = ex;

                if (isRetryableError != null && !isRetryableError(ex))
                {
                    throw;
                }

                if (attempt == _config.MaxAttempts)
                {
                    throw;
                }

                var delay = CalculateDelay(attempt);
                Console.WriteLine($"Attempt {attempt} failed, retrying in {delay}ms...");

                await Task.Delay(delay);
            }
        }

        throw lastError!;
    }

    /// <summary>
    /// Execute an action with retry logic
    /// </summary>
    public async Task ExecuteAsync(Func<Task> fn, Func<Exception, bool>? isRetryableError = null)
    {
        await ExecuteAsync(async () =>
        {
            await fn();
            return true;
        }, isRetryableError);
    }

    /// <summary>
    /// Execute a synchronous function with retry logic
    /// </summary>
    public T Execute<T>(Func<T> fn, Func<Exception, bool>? isRetryableError = null)
    {
        Exception? lastError = null;

        for (int attempt = 1; attempt <= _config.MaxAttempts; attempt++)
        {
            try
            {
                return fn();
            }
            catch (Exception ex)
            {
                lastError = ex;

                if (isRetryableError != null && !isRetryableError(ex))
                {
                    throw;
                }

                if (attempt == _config.MaxAttempts)
                {
                    throw;
                }

                var delay = CalculateDelay(attempt);
                Console.WriteLine($"Attempt {attempt} failed, retrying in {delay}ms...");

                Thread.Sleep(delay);
            }
        }

        throw lastError!;
    }

    private int CalculateDelay(int attempt)
    {
        var exponentialDelay = _config.BaseDelay * Math.Pow(_config.BackoffMultiplier, attempt - 1);
        var cappedDelay = Math.Min(exponentialDelay, _config.MaxDelay);

        if (_config.Jitter)
        {
            var jitterRange = cappedDelay * 0.25;
            var jitter = (_random.NextDouble() - 0.5) * 2 * jitterRange;
            return Math.Max(0, (int)(cappedDelay + jitter));
        }

        return (int)cappedDelay;
    }
}

/// <summary>
/// Predefined retry configurations
/// </summary>
public static class RetryConfigs
{
    /// <summary>
    /// Fast retry: 3 attempts, 100ms base delay, 1s max
    /// </summary>
    public static RetryConfig Fast => new()
    {
        MaxAttempts = 3,
        BaseDelay = 100,
        MaxDelay = 1000,
        BackoffMultiplier = 2,
        Jitter = true
    };

    /// <summary>
    /// Standard retry: 5 attempts, 500ms base delay, 5s max
    /// </summary>
    public static RetryConfig Standard => new()
    {
        MaxAttempts = 5,
        BaseDelay = 500,
        MaxDelay = 5000,
        BackoffMultiplier = 2,
        Jitter = true
    };

    /// <summary>
    /// Slow retry: 3 attempts, 2s base delay, 10s max
    /// </summary>
    public static RetryConfig Slow => new()
    {
        MaxAttempts = 3,
        BaseDelay = 2000,
        MaxDelay = 10000,
        BackoffMultiplier = 2,
        Jitter = true
    };
}
