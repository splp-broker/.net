using System.Net.Http;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using SplpBroker.Models;

namespace SplpBroker.Crypto;

/// <summary>
/// JSON Encryptor Class
/// Provides parameterized JSON encryption/decryption functionality using Seal API
/// </summary>
public class JsonEncryptor : IDisposable
{
    private readonly JsonEncryptorConfig _config;
    private readonly HttpClient _httpClient;
    private bool _disposed;

    public JsonEncryptor(JsonEncryptorConfig config)
    {
        _config = config ?? throw new ArgumentNullException(nameof(config));
        ValidateConfig();
        _httpClient = CreateHttpClient();
    }

    private void ValidateConfig()
    {
        if (string.IsNullOrEmpty(_config.ApiBaseUrl))
            throw new ArgumentException("ApiBaseUrl is required");

        if (_config.PublicKeys == null || _config.PublicKeys.Length == 0)
            throw new ArgumentException("At least one public key is required");

        foreach (var key in _config.PublicKeys)
        {
            if (!key.Contains("BEGIN PUBLIC KEY") && !key.Contains("BEGIN CERTIFICATE"))
                throw new ArgumentException("Invalid public key format");
        }
    }

    private HttpClient CreateHttpClient()
    {
        var handler = new HttpClientHandler();

        if (_config.TlsConfig != null)
        {
            if (!string.IsNullOrEmpty(_config.TlsConfig.ClientCertPath) &&
                !string.IsNullOrEmpty(_config.TlsConfig.ClientKeyPath))
            {
                try
                {
                    var clientCert = LoadCertificateWithKey(
                        _config.TlsConfig.ClientCertPath,
                        _config.TlsConfig.ClientKeyPath);
                    handler.ClientCertificates.Add(clientCert);
                    Log($"Client certificate loaded from: {_config.TlsConfig.ClientCertPath}");
                }
                catch (Exception ex)
                {
                    Log($"Warning: Failed to load client certificate: {ex.Message}");
                }
            }

            if (!_config.TlsConfig.RejectUnauthorized)
            {
                handler.ServerCertificateCustomValidationCallback = (message, cert, chain, errors) => true;
            }
            else if (!string.IsNullOrEmpty(_config.TlsConfig.CaPath) && File.Exists(_config.TlsConfig.CaPath))
            {
                try
                {
                    var caCertPem = File.ReadAllText(_config.TlsConfig.CaPath);
                    var caCert = X509Certificate2.CreateFromPem(caCertPem);
                    handler.ServerCertificateCustomValidationCallback = (message, cert, chain, errors) =>
                    {
                        if (chain != null)
                        {
                            chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
                            chain.ChainPolicy.CustomTrustStore.Add(caCert);
                            return chain.Build(cert!);
                        }
                        return false;
                    };
                }
                catch
                {
                    handler.ServerCertificateCustomValidationCallback = (message, cert, chain, errors) => true;
                }
            }
            else
            {
                handler.ServerCertificateCustomValidationCallback = (message, cert, chain, errors) => true;
            }
        }
        else
        {
            handler.ServerCertificateCustomValidationCallback = (message, cert, chain, errors) => true;
        }

        var client = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromMilliseconds(_config.ApiTimeout)
        };

        return client;
    }

    private static X509Certificate2 LoadCertificateWithKey(string certPath, string keyPath)
    {
        var certPem = File.ReadAllText(certPath);
        var keyPem = File.ReadAllText(keyPath);

        var cert = X509Certificate2.CreateFromPem(certPem);

        // Try RSA first, then ECDSA
        try
        {
            using var rsa = System.Security.Cryptography.RSA.Create();
            rsa.ImportFromPem(keyPem);
            var certWithKey = cert.CopyWithPrivateKey(rsa);
            return new X509Certificate2(certWithKey.Export(X509ContentType.Pkcs12));
        }
        catch
        {
            using var ecdsa = System.Security.Cryptography.ECDsa.Create();
            ecdsa.ImportFromPem(keyPem);
            var certWithKey = cert.CopyWithPrivateKey(ecdsa);
            return new X509Certificate2(certWithKey.Export(X509ContentType.Pkcs12));
        }
    }

    private string GenerateRequestId()
    {
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var random = Guid.NewGuid().ToString("N").Substring(0, 7);
        return $"{_config.RequestIdPrefix}-{timestamp}-{random}";
    }

    private void Log(string message)
    {
        if (_config.EnableLogging)
        {
            Console.WriteLine(message);
        }
    }

    private static string JsonToBase64<T>(T data)
    {
        var jsonString = JsonSerializer.Serialize(data);
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(jsonString));
    }

    private static T Base64ToJson<T>(string base64String)
    {
        var jsonString = Encoding.UTF8.GetString(Convert.FromBase64String(base64String));
        return JsonSerializer.Deserialize<T>(jsonString)!;
    }

    /// <summary>
    /// Encrypt JSON data
    /// </summary>
    public async Task<EncryptedJson> EncryptAsync<T>(T data, string? requestId = null, string[]? publicKeys = null)
    {
        requestId ??= GenerateRequestId();
        publicKeys ??= _config.PublicKeys;

        Log($"🔐 Encrypting data with request ID: {requestId}");
        Log($"   Using {publicKeys.Length} public key(s)");

        var dataBase64 = JsonToBase64(data);
        Log($"   Data converted to base64 ({dataBase64.Length} chars)");

        var request = new
        {
            Plaintext = new[] { new { Text = dataBase64 } },
            PublicKeyBroadcast = publicKeys
        };

        var requestJson = JsonSerializer.Serialize(request);
        Log($"   Seal API Request: {requestJson}");

        var content = new StringContent(requestJson, Encoding.UTF8, "application/json");
        var url = $"{_config.ApiBaseUrl.TrimEnd('/')}/broadcast/asymmetric/seal/base64";

        Log($"📡 Making request to: {url}");

        var response = await _httpClient.PostAsync(url, content);
        var responseJson = await response.Content.ReadAsStringAsync();

        Log($"✅ Received response with status: {response.StatusCode}");
        Log($"   Raw API response: {responseJson}");

        if (!response.IsSuccessStatusCode)
        {
            throw new Exception($"HTTP {(int)response.StatusCode}: {response.ReasonPhrase} - {responseJson}");
        }

        var result = JsonSerializer.Deserialize<JsonElement>(responseJson);

        if (result.TryGetProperty("fault", out var fault))
        {
            var details = fault.TryGetProperty("details", out var d) ? d.GetString() : "Unknown error";
            var code = fault.TryGetProperty("code", out var c) ? c.GetString() : "UNKNOWN";
            throw new Exception($"API Error: {details} ({code})");
        }

        string encryptedData;
        if (result.TryGetProperty("Ciphertext", out var ciphertext) && ciphertext.GetArrayLength() > 0)
        {
            encryptedData = ciphertext[0].GetProperty("text").GetString()!;
        }
        else
        {
            throw new Exception("API returned empty ciphertext");
        }

        Log($"✅ Encryption successful ({encryptedData.Length} chars)");

        return new EncryptedJson
        {
            RequestId = requestId,
            Data = encryptedData,
            EncryptionMethod = "seal-api",
            Timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
        };
    }

    /// <summary>
    /// Decrypt encrypted JSON data
    /// </summary>
    public async Task<DecryptedJson<T>> DecryptAsync<T>(EncryptedJson encryptedData)
    {
        return await DecryptAsync<T>(encryptedData.Data, encryptedData.RequestId, encryptedData.Timestamp);
    }

    /// <summary>
    /// Decrypt encrypted JSON data from ciphertext string
    /// </summary>
    public async Task<DecryptedJson<T>> DecryptAsync<T>(string ciphertext, string? requestId = null, long? timestamp = null)
    {
        Log($"🔓 Decrypting data{(requestId != null ? $" with request ID: {requestId}" : "")}");
        Log($"   Ciphertext length: {ciphertext.Length} characters");

        var isBroadcastFormat = ciphertext.Contains(':');
        Log($"   Ciphertext format: {(isBroadcastFormat ? "Broadcast (contains :)" : "Single (no :)")}");

        string plaintextBase64;

        if (!isBroadcastFormat)
        {
            // Try single unseal first
            Log($"   Trying /asymmetric/unseal/base64 endpoint for single key...");
            try
            {
                var unsealRequest = new { Ciphertext = new[] { new { text = ciphertext } } };
                var requestJson = JsonSerializer.Serialize(unsealRequest);
                var content = new StringContent(requestJson, Encoding.UTF8, "application/json");
                var url = $"{_config.ApiBaseUrl.TrimEnd('/')}/asymmetric/unseal/base64";

                var response = await _httpClient.PostAsync(url, content);
                var responseJson = await response.Content.ReadAsStringAsync();

                if (response.IsSuccessStatusCode)
                {
                    var result = JsonSerializer.Deserialize<JsonElement>(responseJson);
                    if (result.TryGetProperty("Plaintext", out var plaintext) && plaintext.GetArrayLength() > 0)
                    {
                        plaintextBase64 = plaintext[0].GetProperty("text").GetString()!;
                        Log($"   ✓ Single unseal successful");
                    }
                    else
                    {
                        throw new Exception("API returned empty plaintext");
                    }
                }
                else
                {
                    throw new Exception($"Single unseal failed: {responseJson}");
                }
            }
            catch
            {
                // Fallback to broadcast unseal
                Log($"   ⚠️ Single unseal failed, trying broadcast_unseal...");
                plaintextBase64 = await BroadcastUnsealAsync(ciphertext);
            }
        }
        else
        {
            // Broadcast format
            Log($"   Using /broadcast/asymmetric/unseal/base64 endpoint for broadcast format...");
            plaintextBase64 = await BroadcastUnsealAsync(ciphertext);
        }

        Log($"   Plaintext received ({plaintextBase64.Length} chars)");

        var data = Base64ToJson<T>(plaintextBase64);
        Log($"✅ Decryption successful");

        return new DecryptedJson<T>
        {
            Data = data,
            RequestId = requestId,
            Timestamp = timestamp ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
        };
    }

    private async Task<string> BroadcastUnsealAsync(string ciphertext)
    {
        var request = new { Ciphertext = new[] { new { text = ciphertext } } };
        var requestJson = JsonSerializer.Serialize(request);
        var content = new StringContent(requestJson, Encoding.UTF8, "application/json");
        var url = $"{_config.ApiBaseUrl.TrimEnd('/')}/broadcast/asymmetric/unseal/base64";

        var response = await _httpClient.PostAsync(url, content);
        var responseJson = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
        {
            throw new Exception($"Decryption API returned {(int)response.StatusCode} {response.ReasonPhrase}. Response: {responseJson}");
        }

        var result = JsonSerializer.Deserialize<JsonElement>(responseJson);

        // Try both Plaintext and plaintext
        if (result.TryGetProperty("Plaintext", out var plaintext) && plaintext.GetArrayLength() > 0)
        {
            var firstElement = plaintext[0];
            if (firstElement.TryGetProperty("text", out var text))
                return text.GetString()!;
            if (firstElement.TryGetProperty("Text", out var textUpper))
                return textUpper.GetString()!;
        }
        else if (result.TryGetProperty("plaintext", out var plaintextLower) && plaintextLower.GetArrayLength() > 0)
        {
            var firstElement = plaintextLower[0];
            if (firstElement.TryGetProperty("text", out var text))
                return text.GetString()!;
            if (firstElement.TryGetProperty("Text", out var textUpper))
                return textUpper.GetString()!;
        }

        if (result.TryGetProperty("Error", out var error))
        {
            throw new Exception($"Decryption API error: {error.GetString()}");
        }

        throw new Exception($"Decryption API returned unexpected response format. Response: {responseJson}");
    }

    /// <summary>
    /// Encrypt multiple JSON objects in batch
    /// </summary>
    public async Task<EncryptedJson[]> EncryptBatchAsync<T>(T[] dataArray, string? requestIdPrefix = null, string[]? publicKeys = null)
    {
        Log($"🔐 Batch encrypting {dataArray.Length} items");

        publicKeys ??= _config.PublicKeys;
        requestIdPrefix ??= _config.RequestIdPrefix;

        var dataBase64Array = dataArray.Select(JsonToBase64).ToArray();

        var request = new
        {
            Plaintext = dataBase64Array.Select(text => new { Text = text }).ToArray(),
            PublicKeyBroadcast = publicKeys
        };

        var requestJson = JsonSerializer.Serialize(request);
        var content = new StringContent(requestJson, Encoding.UTF8, "application/json");
        var url = $"{_config.ApiBaseUrl.TrimEnd('/')}/broadcast/asymmetric/seal/base64";

        var response = await _httpClient.PostAsync(url, content);
        var responseJson = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
        {
            throw new Exception($"HTTP {(int)response.StatusCode}: {response.ReasonPhrase} - {responseJson}");
        }

        var result = JsonSerializer.Deserialize<JsonElement>(responseJson);

        if (!result.TryGetProperty("Ciphertext", out var ciphertext) || ciphertext.GetArrayLength() != dataArray.Length)
        {
            throw new Exception("API returned invalid number of ciphertexts");
        }

        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var results = new EncryptedJson[dataArray.Length];

        for (int i = 0; i < dataArray.Length; i++)
        {
            results[i] = new EncryptedJson
            {
                RequestId = $"{requestIdPrefix}-batch-{timestamp}-{i}",
                Data = ciphertext[i].GetProperty("text").GetString()!,
                EncryptionMethod = "seal-api",
                Timestamp = timestamp
            };
        }

        return results;
    }

    /// <summary>
    /// Update configuration
    /// </summary>
    public void UpdateConfig(Action<JsonEncryptorConfig> updateAction)
    {
        updateAction(_config);
        ValidateConfig();
    }

    /// <summary>
    /// Get current configuration (read-only copy)
    /// </summary>
    public JsonEncryptorConfig GetConfig()
    {
        return new JsonEncryptorConfig
        {
            ApiBaseUrl = _config.ApiBaseUrl,
            ApiTimeout = _config.ApiTimeout,
            TlsConfig = _config.TlsConfig,
            PublicKeys = _config.PublicKeys,
            RequestIdPrefix = _config.RequestIdPrefix,
            EnableLogging = _config.EnableLogging
        };
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            _httpClient.Dispose();
            _disposed = true;
        }
        GC.SuppressFinalize(this);
    }
}

/// <summary>
/// Factory method for creating JsonEncryptor
/// </summary>
public static class JsonEncryptorFactory
{
    public static JsonEncryptor Create(JsonEncryptorConfig config)
    {
        return new JsonEncryptor(config);
    }
}
