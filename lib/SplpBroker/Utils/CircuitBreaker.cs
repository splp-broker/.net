namespace SplpBroker.Utils;

/// <summary>
/// Circuit breaker states
/// </summary>
public enum CircuitState
{
    Closed,
    Open,
    HalfOpen
}

/// <summary>
/// Configuration for circuit breaker
/// </summary>
public class CircuitBreakerConfig
{
    /// <summary>
    /// Number of failures before opening the circuit
    /// </summary>
    public int FailureThreshold { get; set; } = 5;

    /// <summary>
    /// Time in milliseconds to wait before attempting recovery
    /// </summary>
    public int RecoveryTimeout { get; set; } = 30000;

    /// <summary>
    /// Time window in milliseconds for counting failures
    /// </summary>
    public int MonitoringPeriod { get; set; } = 60000;
}

/// <summary>
/// Circuit Breaker Pattern Implementation
/// Provides fault tolerance and prevents cascading failures
/// </summary>
public class CircuitBreaker
{
    private CircuitState _state = CircuitState.Closed;
    private int _failureCount = 0;
    private long _lastFailureTime = 0;
    private readonly CircuitBreakerConfig _config;
    private readonly object _lock = new();

    public CircuitBreaker(CircuitBreakerConfig config)
    {
        _config = config ?? throw new ArgumentNullException(nameof(config));
    }

    /// <summary>
    /// Execute a function with circuit breaker protection
    /// </summary>
    public async Task<T> ExecuteAsync<T>(Func<Task<T>> fn)
    {
        lock (_lock)
        {
            if (_state == CircuitState.Open)
            {
                var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                if (now - _lastFailureTime > _config.RecoveryTimeout)
                {
                    _state = CircuitState.HalfOpen;
                }
                else
                {
                    throw new CircuitBreakerOpenException("Circuit breaker is OPEN - service unavailable");
                }
            }
        }

        try
        {
            var result = await fn();
            OnSuccess();
            return result;
        }
        catch (Exception)
        {
            OnFailure();
            throw;
        }
    }

    /// <summary>
    /// Execute an action with circuit breaker protection
    /// </summary>
    public async Task ExecuteAsync(Func<Task> fn)
    {
        await ExecuteAsync(async () =>
        {
            await fn();
            return true;
        });
    }

    /// <summary>
    /// Execute a synchronous function with circuit breaker protection
    /// </summary>
    public T Execute<T>(Func<T> fn)
    {
        lock (_lock)
        {
            if (_state == CircuitState.Open)
            {
                var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                if (now - _lastFailureTime > _config.RecoveryTimeout)
                {
                    _state = CircuitState.HalfOpen;
                }
                else
                {
                    throw new CircuitBreakerOpenException("Circuit breaker is OPEN - service unavailable");
                }
            }
        }

        try
        {
            var result = fn();
            OnSuccess();
            return result;
        }
        catch (Exception)
        {
            OnFailure();
            throw;
        }
    }

    private void OnSuccess()
    {
        lock (_lock)
        {
            _failureCount = 0;
            _state = CircuitState.Closed;
        }
    }

    private void OnFailure()
    {
        lock (_lock)
        {
            _failureCount++;
            _lastFailureTime = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

            if (_failureCount >= _config.FailureThreshold)
            {
                _state = CircuitState.Open;
            }
        }
    }

    /// <summary>
    /// Get current circuit state
    /// </summary>
    public CircuitState State
    {
        get
        {
            lock (_lock)
            {
                return _state;
            }
        }
    }

    /// <summary>
    /// Get current failure count
    /// </summary>
    public int FailureCount
    {
        get
        {
            lock (_lock)
            {
                return _failureCount;
            }
        }
    }

    /// <summary>
    /// Reset the circuit breaker
    /// </summary>
    public void Reset()
    {
        lock (_lock)
        {
            _state = CircuitState.Closed;
            _failureCount = 0;
            _lastFailureTime = 0;
        }
    }
}

/// <summary>
/// Exception thrown when circuit breaker is open
/// </summary>
public class CircuitBreakerOpenException : Exception
{
    public CircuitBreakerOpenException(string message) : base(message) { }
}
