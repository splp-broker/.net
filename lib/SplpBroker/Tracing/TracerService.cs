using System.Diagnostics;
using OpenTelemetry;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using OpenTelemetry.Exporter;

namespace SplpBroker.Tracing;

/// <summary>
/// Configuration for OpenTelemetry tracing
/// </summary>
public class TracingConfig
{
    /// <summary>
    /// Service name for tracing
    /// </summary>
    public string ServiceName { get; set; } = "default-service";

    /// <summary>
    /// Tempo/OpenTelemetry endpoint
    /// </summary>
    public string? TempoEndpoint { get; set; }

    /// <summary>
    /// Enable/disable tracing
    /// </summary>
    public bool Enabled { get; set; } = true;
}

/// <summary>
/// Service for managing OpenTelemetry distributed tracing
/// </summary>
public class TracerService : IDisposable
{
    private static TracerProvider? _tracerProvider;
    private static bool _isInitialized = false;
    private static ActivitySource? _activitySource;
    private static string _serviceName = "default-service";

    /// <summary>
    /// Initialize OpenTelemetry tracing
    /// </summary>
    public static void InitTracing(TracingConfig config)
    {
        if (_isInitialized)
        {
            Console.WriteLine("Tracing already initialized");
            return;
        }

        if (!config.Enabled)
        {
            Console.WriteLine("Tracing disabled");
            return;
        }

        _serviceName = config.ServiceName;
        var tempoEndpoint = config.TempoEndpoint ??
                           Environment.GetEnvironmentVariable("TEMPO_ENDPOINT") ??
                           "http://localhost:4318/v1/traces";

        _activitySource = new ActivitySource(_serviceName);

        _tracerProvider = Sdk.CreateTracerProviderBuilder()
            .AddSource(_serviceName)
            .SetResourceBuilder(ResourceBuilder.CreateDefault()
                .AddService(serviceName: _serviceName))
            .AddOtlpExporter(options =>
            {
                options.Endpoint = new Uri(tempoEndpoint);
                options.Protocol = OtlpExportProtocol.HttpProtobuf;
            })
            .Build();

        _isInitialized = true;

        Console.WriteLine($"✓ Tracing initialized for service: {_serviceName}");
        Console.WriteLine($"✓ Tempo endpoint: {tempoEndpoint}");

        AppDomain.CurrentDomain.ProcessExit += (s, e) => ShutdownTracing();
    }

    /// <summary>
    /// Shutdown tracing
    /// </summary>
    public static void ShutdownTracing()
    {
        if (_tracerProvider != null)
        {
            _tracerProvider.Dispose();
            _tracerProvider = null;
            _isInitialized = false;
            _activitySource?.Dispose();
            _activitySource = null;
            Console.WriteLine("Tracing shut down");
        }
    }

    /// <summary>
    /// Get the ActivitySource for creating spans
    /// </summary>
    public static ActivitySource GetActivitySource()
    {
        if (_activitySource == null)
        {
            throw new InvalidOperationException("Tracing not initialized. Call InitTracing first.");
        }
        return _activitySource;
    }

    /// <summary>
    /// Get a tracer by name
    /// </summary>
    public static ActivitySource GetTracer(string name = "default")
    {
        return _activitySource ?? new ActivitySource(name);
    }

    /// <summary>
    /// Start a new activity (span) with the given name
    /// </summary>
    public static Activity? StartActivity(string name, ActivityKind kind = ActivityKind.Internal)
    {
        return _activitySource?.StartActivity(name, kind);
    }

    /// <summary>
    /// Execute an action within a span context
    /// </summary>
    public static void WithSpan(string name, Action<Activity?> action, ActivityKind kind = ActivityKind.Internal)
    {
        using var activity = StartActivity(name, kind);
        try
        {
            action(activity);
            activity?.SetStatus(ActivityStatusCode.Ok);
        }
        catch (Exception ex)
        {
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            activity?.RecordException(ex);
            throw;
        }
    }

    /// <summary>
    /// Execute an async action within a span context
    /// </summary>
    public static async Task WithSpanAsync(string name, Func<Activity?, Task> action, ActivityKind kind = ActivityKind.Internal)
    {
        using var activity = StartActivity(name, kind);
        try
        {
            await action(activity);
            activity?.SetStatus(ActivityStatusCode.Ok);
        }
        catch (Exception ex)
        {
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            activity?.RecordException(ex);
            throw;
        }
    }

    /// <summary>
    /// Execute a function within a span context and return result
    /// </summary>
    public static T WithSpan<T>(string name, Func<Activity?, T> func, ActivityKind kind = ActivityKind.Internal)
    {
        using var activity = StartActivity(name, kind);
        try
        {
            var result = func(activity);
            activity?.SetStatus(ActivityStatusCode.Ok);
            return result;
        }
        catch (Exception ex)
        {
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            activity?.RecordException(ex);
            throw;
        }
    }

    /// <summary>
    /// Execute an async function within a span context and return result
    /// </summary>
    public static async Task<T> WithSpanAsync<T>(string name, Func<Activity?, Task<T>> func, ActivityKind kind = ActivityKind.Internal)
    {
        using var activity = StartActivity(name, kind);
        try
        {
            var result = await func(activity);
            activity?.SetStatus(ActivityStatusCode.Ok);
            return result;
        }
        catch (Exception ex)
        {
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            activity?.RecordException(ex);
            throw;
        }
    }

    /// <summary>
    /// Add attributes to an activity
    /// </summary>
    public static void AddSpanAttributes(Activity? activity, Dictionary<string, object> attributes)
    {
        if (activity == null) return;

        foreach (var attr in attributes)
        {
            activity.SetTag(attr.Key, attr.Value);
        }
    }

    /// <summary>
    /// Add an event to an activity
    /// </summary>
    public static void AddSpanEvent(Activity? activity, string name, Dictionary<string, object>? attributes = null)
    {
        if (activity == null) return;

        if (attributes != null)
        {
            var tags = new ActivityTagsCollection(attributes.Select(kv =>
                new KeyValuePair<string, object?>(kv.Key, kv.Value)));
            activity.AddEvent(new ActivityEvent(name, tags: tags));
        }
        else
        {
            activity.AddEvent(new ActivityEvent(name));
        }
    }

    /// <summary>
    /// Convert request_id (UUID) to trace_id format
    /// </summary>
    public static string RequestIdToTraceId(string requestId)
    {
        var cleaned = requestId.Replace("-", "");
        if (cleaned.Length == 32)
        {
            return cleaned;
        }
        return cleaned.PadRight(32, '0').Substring(0, 32);
    }

    /// <summary>
    /// Set custom trace ID for an activity
    /// </summary>
    public static Activity? SetCustomTraceId(string requestId, string activityName)
    {
        var traceId = RequestIdToTraceId(requestId);
        var activityTraceId = ActivityTraceId.CreateFromString(traceId.AsSpan());

        var activity = _activitySource?.StartActivity(
            activityName,
            ActivityKind.Internal,
            new ActivityContext(activityTraceId, ActivitySpanId.CreateRandom(), ActivityTraceFlags.Recorded)
        );

        return activity;
    }

    /// <summary>
    /// Inject trace context into headers
    /// </summary>
    public static Dictionary<string, string> InjectTraceContext(Dictionary<string, string>? headers = null)
    {
        headers ??= new Dictionary<string, string>();

        var activity = Activity.Current;
        if (activity != null)
        {
            headers["traceparent"] = $"00-{activity.TraceId}-{activity.SpanId}-01";
            if (!string.IsNullOrEmpty(activity.TraceStateString))
            {
                headers["tracestate"] = activity.TraceStateString;
            }
        }

        return headers;
    }

    /// <summary>
    /// Extract trace context from headers
    /// </summary>
    public static ActivityContext? ExtractTraceContext(Dictionary<string, string> headers)
    {
        if (headers.TryGetValue("traceparent", out var traceparent))
        {
            var parts = traceparent.Split('-');
            if (parts.Length >= 4)
            {
                var traceId = ActivityTraceId.CreateFromString(parts[1].AsSpan());
                var spanId = ActivitySpanId.CreateFromString(parts[2].AsSpan());
                var flags = parts[3] == "01" ? ActivityTraceFlags.Recorded : ActivityTraceFlags.None;

                string? traceState = null;
                headers.TryGetValue("tracestate", out traceState);

                return new ActivityContext(traceId, spanId, flags, traceState);
            }
        }

        return null;
    }

    /// <summary>
    /// Create a child span from headers
    /// </summary>
    public static Activity? CreateChildSpan(string name, Dictionary<string, string> headers)
    {
        var parentContext = ExtractTraceContext(headers);
        if (parentContext.HasValue)
        {
            return _activitySource?.StartActivity(name, ActivityKind.Internal, parentContext.Value);
        }
        return _activitySource?.StartActivity(name, ActivityKind.Internal);
    }

    public void Dispose()
    {
        ShutdownTracing();
    }
}
