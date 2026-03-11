using System.Text.Json;
using System.Text.RegularExpressions;

namespace SplpBroker.Utils;

/// <summary>
/// Options for sanitization
/// </summary>
public class SanitizerOptions
{
    public int MaxStringLength { get; set; } = 10000;
    public int MaxObjectDepth { get; set; } = 10;
    public int MaxArrayLength { get; set; } = 1000;
    public string[]? AllowedKeys { get; set; }
    public bool StrictMode { get; set; } = false;
    public string[]? SkipXSSFields { get; set; }
}

/// <summary>
/// Security error exception
/// </summary>
public class SecurityError : Exception
{
    public string Code { get; }

    public SecurityError(string message, string code) : base(message)
    {
        Code = code;
    }
}

/// <summary>
/// Security Sanitization and Validation Utilities
/// Protects against XSS, injection attacks, and malformed payloads
/// </summary>
public static class Sanitizer
{
    /// <summary>
    /// Sanitize string against XSS attacks
    /// </summary>
    public static string SanitizeXSS(string input)
    {
        if (string.IsNullOrEmpty(input))
            return string.Empty;

        var sanitized = input;

        // Remove script tags
        sanitized = Regex.Replace(sanitized, @"<script\b[^<]*(?:(?!</script>)<[^<]*)*</script>", "", RegexOptions.IgnoreCase);
        // Remove iframe tags
        sanitized = Regex.Replace(sanitized, @"<iframe\b[^<]*(?:(?!</iframe>)<[^<]*)*</iframe>", "", RegexOptions.IgnoreCase);
        // Remove event handlers
        sanitized = Regex.Replace(sanitized, @"\son\w+\s*=\s*[""'][^""']*[""']", "", RegexOptions.IgnoreCase);
        sanitized = Regex.Replace(sanitized, @"\son\w+\s*=\s*[^\s>]*", "", RegexOptions.IgnoreCase);
        // Remove javascript: protocol
        sanitized = Regex.Replace(sanitized, @"javascript:", "", RegexOptions.IgnoreCase);
        // Remove data:text/html
        sanitized = Regex.Replace(sanitized, @"data:text/html", "", RegexOptions.IgnoreCase);

        // HTML encode special characters
        sanitized = sanitized
            .Replace("&", "&amp;")
            .Replace("<", "&lt;")
            .Replace(">", "&gt;")
            .Replace("\"", "&quot;")
            .Replace("'", "&#x27;")
            .Replace("/", "&#x2F;");

        return sanitized;
    }

    /// <summary>
    /// Sanitize string against injection attacks
    /// </summary>
    public static string SanitizeInjection(string input, int maxLength = 1000)
    {
        if (string.IsNullOrEmpty(input))
            throw new SecurityError("Input must be a string", "INVALID_TYPE");

        if (input.Length > maxLength)
            throw new SecurityError($"String exceeds maximum length of {maxLength}", "MAX_LENGTH_EXCEEDED");

        // Remove null bytes
        var sanitized = input.Replace("\0", "");

        // SQL injection patterns
        var sqlPatterns = new[]
        {
            @"(\b(SELECT|INSERT|UPDATE|DELETE|DROP|CREATE|ALTER|EXEC|EXECUTE|UNION|DECLARE)\b)",
            @"(--|\#|\/\*|\*\/)",
            @"(\bOR\b.*=.*|1=1|'=')",
            @";.*(\bSELECT\b|\bDROP\b)"
        };

        foreach (var pattern in sqlPatterns)
        {
            if (Regex.IsMatch(sanitized, pattern, RegexOptions.IgnoreCase))
                throw new SecurityError("Potential SQL injection pattern detected", "SQL_INJECTION_DETECTED");
        }

        // NoSQL injection patterns
        var noSqlPatterns = new[] { @"\$where", @"\$ne", @"\$gt", @"\$lt", @"\$regex", @"\$or", @"\$and" };

        foreach (var pattern in noSqlPatterns)
        {
            if (Regex.IsMatch(sanitized, pattern, RegexOptions.IgnoreCase))
                throw new SecurityError("Potential NoSQL injection pattern detected", "NOSQL_INJECTION_DETECTED");
        }

        // Command injection patterns
        var commandPatterns = new[] { @"[;&|`$(){}[\]]", @"\.\.\/" , @"~\/" };

        foreach (var pattern in commandPatterns)
        {
            if (Regex.IsMatch(sanitized, pattern))
                throw new SecurityError("Potential command injection pattern detected", "COMMAND_INJECTION_DETECTED");
        }

        return sanitized;
    }

    /// <summary>
    /// Validate request ID format
    /// </summary>
    public static string ValidateRequestId(string requestId)
    {
        if (string.IsNullOrEmpty(requestId))
            throw new SecurityError("request_id must be a string", "INVALID_REQUEST_ID");

        if (!Regex.IsMatch(requestId, @"^[a-zA-Z0-9_-]{1,100}$"))
            throw new SecurityError("request_id contains invalid characters", "INVALID_REQUEST_ID_FORMAT");

        return requestId;
    }

    /// <summary>
    /// Validate identifier format
    /// </summary>
    public static string ValidateIdentifier(string identifier, string fieldName = "identifier")
    {
        if (string.IsNullOrEmpty(identifier))
            throw new SecurityError($"{fieldName} must be a string", "INVALID_IDENTIFIER");

        if (!Regex.IsMatch(identifier, @"^[a-zA-Z0-9._-]{1,200}$"))
            throw new SecurityError($"{fieldName} contains invalid characters or exceeds length limit", "INVALID_IDENTIFIER_FORMAT");

        return identifier;
    }

    /// <summary>
    /// Sanitize an object recursively
    /// </summary>
    public static object? SanitizeObject(object? obj, SanitizerOptions? options = null, int depth = 0, string? currentFieldName = null)
    {
        options ??= new SanitizerOptions();

        if (depth > options.MaxObjectDepth)
            throw new SecurityError($"Object depth exceeds maximum of {options.MaxObjectDepth}", "MAX_DEPTH_EXCEEDED");

        if (obj == null)
            return null;

        if (obj is string str)
        {
            if (str.Length > options.MaxStringLength)
                throw new SecurityError($"String exceeds maximum length of {options.MaxStringLength}", "MAX_STRING_LENGTH");

            if (currentFieldName != null && options.SkipXSSFields?.Contains(currentFieldName) == true)
                return str;

            var cleaned = SanitizeInjection(str, options.MaxStringLength);
            return SanitizeXSS(cleaned);
        }

        if (obj is int or long or double or float or decimal or bool)
            return obj;

        if (obj is Array arr)
        {
            if (arr.Length > options.MaxArrayLength)
                throw new SecurityError($"Array exceeds maximum length of {options.MaxArrayLength}", "MAX_ARRAY_LENGTH");

            var result = new object?[arr.Length];
            for (int i = 0; i < arr.Length; i++)
            {
                result[i] = SanitizeObject(arr.GetValue(i), options, depth + 1, currentFieldName);
            }
            return result;
        }

        if (obj is JsonElement jsonElement)
        {
            return SanitizeJsonElement(jsonElement, options, depth, currentFieldName);
        }

        if (obj is IDictionary<string, object?> dict)
        {
            var sanitized = new Dictionary<string, object?>();
            foreach (var kvp in dict)
            {
                if (!Regex.IsMatch(kvp.Key, @"^[a-zA-Z0-9_]{1,100}$"))
                {
                    if (options.StrictMode)
                        throw new SecurityError($"Object key \"{kvp.Key}\" contains invalid characters", "INVALID_OBJECT_KEY");
                    continue;
                }

                if (options.AllowedKeys != null && !options.AllowedKeys.Contains(kvp.Key))
                {
                    if (options.StrictMode)
                        throw new SecurityError($"Object key \"{kvp.Key}\" is not in allowed keys list", "KEY_NOT_ALLOWED");
                    continue;
                }

                sanitized[kvp.Key] = SanitizeObject(kvp.Value, options, depth + 1, kvp.Key);
            }
            return sanitized;
        }

        if (options.StrictMode)
            throw new SecurityError($"Unsupported data type: {obj.GetType().Name}", "UNSUPPORTED_TYPE");

        return null;
    }

    private static object? SanitizeJsonElement(JsonElement element, SanitizerOptions options, int depth, string? currentFieldName)
    {
        return element.ValueKind switch
        {
            JsonValueKind.String => SanitizeObject(element.GetString(), options, depth, currentFieldName),
            JsonValueKind.Number => element.TryGetInt64(out var l) ? l : element.GetDouble(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Null => null,
            JsonValueKind.Array => element.EnumerateArray()
                .Select((e, i) => SanitizeJsonElement(e, options, depth + 1, currentFieldName))
                .ToArray(),
            JsonValueKind.Object => element.EnumerateObject()
                .ToDictionary(p => p.Name, p => SanitizeJsonElement(p.Value, options, depth + 1, p.Name)),
            _ => null
        };
    }

    /// <summary>
    /// Parse JSON safely with sanitization
    /// </summary>
    public static T ParseJsonSafely<T>(string jsonString, SanitizerOptions? options = null)
    {
        options ??= new SanitizerOptions();

        if (string.IsNullOrEmpty(jsonString))
            throw new SecurityError("Input must be a string", "INVALID_JSON_INPUT");

        var maxSize = options.MaxStringLength;
        if (jsonString.Length > maxSize)
            throw new SecurityError($"JSON string exceeds maximum size of {maxSize} bytes", "JSON_TOO_LARGE");

        JsonElement parsed;
        try
        {
            parsed = JsonSerializer.Deserialize<JsonElement>(jsonString);
        }
        catch (JsonException ex)
        {
            throw new SecurityError($"Invalid JSON: {ex.Message}", "JSON_PARSE_ERROR");
        }

        // Check for prototype pollution
        if (parsed.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in parsed.EnumerateObject())
            {
                if (prop.Name is "__proto__" or "constructor" or "prototype")
                    throw new SecurityError("Potential prototype pollution detected", "PROTOTYPE_POLLUTION");
            }
        }

        // Default skip fields for encrypted data
        options.SkipXSSFields ??= new[]
        {
            "data", "ciphertext", "encrypted_data", "encrypted",
            "payload", "signature", "hash", "token"
        };

        var sanitized = SanitizeJsonElement(parsed, options, 0, null);
        return JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(sanitized))!;
    }

    /// <summary>
    /// Validate encrypted message structure
    /// </summary>
    public static void ValidateEncryptedMessage(JsonElement msg)
    {
        if (msg.ValueKind != JsonValueKind.Object)
            throw new SecurityError("Message must be an object", "INVALID_MESSAGE");

        var requiredFields = new[] { "request_id", "data" };
        foreach (var field in requiredFields)
        {
            if (!msg.TryGetProperty(field, out _))
                throw new SecurityError($"Missing required field: {field}", "MISSING_FIELD");
        }

        if (msg.TryGetProperty("request_id", out var requestId))
        {
            ValidateRequestId(requestId.GetString()!);
        }

        if (msg.TryGetProperty("data", out var data))
        {
            if (data.ValueKind != JsonValueKind.String)
                throw new SecurityError("Field data must be a string", "INVALID_FIELD_TYPE");

            var dataStr = data.GetString()!;
            if (dataStr.Length < 1 || dataStr.Length > 1000000)
                throw new SecurityError("Field data has invalid length", "INVALID_FIELD_LENGTH");
        }
    }
}

/// <summary>
/// Rate limiter for request throttling
/// </summary>
public class RateLimiter
{
    private readonly Dictionary<string, List<long>> _requests = new();
    private readonly int _maxRequests;
    private readonly int _windowMs;
    private readonly object _lock = new();

    public RateLimiter(int maxRequests = 100, int windowMs = 60000)
    {
        _maxRequests = maxRequests;
        _windowMs = windowMs;
    }

    /// <summary>
    /// Check if request is allowed
    /// </summary>
    public bool IsAllowed(string identifier)
    {
        lock (_lock)
        {
            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

            if (!_requests.TryGetValue(identifier, out var timestamps))
            {
                timestamps = new List<long>();
                _requests[identifier] = timestamps;
            }

            // Filter valid timestamps
            var validTimestamps = timestamps.Where(ts => now - ts < _windowMs).ToList();

            if (validTimestamps.Count >= _maxRequests)
                return false;

            validTimestamps.Add(now);
            _requests[identifier] = validTimestamps;

            return true;
        }
    }

    /// <summary>
    /// Cleanup expired entries
    /// </summary>
    public void Cleanup()
    {
        lock (_lock)
        {
            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var keysToRemove = new List<string>();

            foreach (var kvp in _requests)
            {
                var valid = kvp.Value.Where(ts => now - ts < _windowMs).ToList();
                if (valid.Count == 0)
                {
                    keysToRemove.Add(kvp.Key);
                }
                else
                {
                    _requests[kvp.Key] = valid;
                }
            }

            foreach (var key in keysToRemove)
            {
                _requests.Remove(key);
            }
        }
    }
}
