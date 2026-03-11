namespace SplpBroker.Utils;

/// <summary>
/// Request ID generation and validation utilities
/// </summary>
public static class RequestId
{
    /// <summary>
    /// Generate a new UUID request ID
    /// </summary>
    public static string Generate()
    {
        return Guid.NewGuid().ToString();
    }

    /// <summary>
    /// Generate a request ID with prefix
    /// </summary>
    public static string Generate(string prefix)
    {
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var random = Guid.NewGuid().ToString("N").Substring(0, 7);
        return $"{prefix}-{timestamp}-{random}";
    }

    /// <summary>
    /// Validate if a string is a valid UUID request ID
    /// </summary>
    public static bool IsValid(string requestId)
    {
        if (string.IsNullOrEmpty(requestId))
            return false;

        // UUID format: xxxxxxxx-xxxx-4xxx-yxxx-xxxxxxxxxxxx
        return Guid.TryParse(requestId, out _);
    }

    /// <summary>
    /// Validate if a string is a valid request ID (UUID or custom format)
    /// </summary>
    public static bool IsValidFormat(string requestId)
    {
        if (string.IsNullOrEmpty(requestId))
            return false;

        // Allow UUID format or custom prefix format
        if (Guid.TryParse(requestId, out _))
            return true;

        // Custom format: prefix-timestamp-random (e.g., splp-1234567890123-abc1234)
        var parts = requestId.Split('-');
        if (parts.Length >= 3)
        {
            // Check if middle part is a valid timestamp
            if (long.TryParse(parts[1], out var timestamp))
            {
                return timestamp > 0;
            }
        }

        return false;
    }
}
