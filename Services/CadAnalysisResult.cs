using System.Text.Json.Serialization;

namespace ProjectBackend.Services;

public class CadAnalysisResult
{
    [JsonPropertyName("success")]
    public bool Success { get; set; }

    [JsonPropertyName("width")]
    public double Width { get; set; }

    [JsonPropertyName("height")]
    public double Height { get; set; }

    [JsonPropertyName("total_length_mm")]
    public double TotalLengthMm { get; set; }

    [JsonPropertyName("pierce_count")]
    public int PierceCount { get; set; }

    [JsonPropertyName("error")]
    public string? Error { get; set; }
}
