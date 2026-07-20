using Microsoft.AspNetCore.Mvc;
using ProjectBackend.Services;

namespace ProjectBackend.Controllers;

[ApiController]
[Route("api/cad")]
public class CadApiController : ControllerBase
{
    private readonly CadProcessingService _cadProcessingService;
    private readonly ILogger<CadApiController> _logger;

    public CadApiController(
        CadProcessingService cadProcessingService,
        ILogger<CadApiController> logger)
    {
        _cadProcessingService = cadProcessingService;
        _logger = logger;
    }

    /// <summary>
    /// Yüklenen bir .dxf dosyasını FreeCAD ile analiz eder ve geometri
    /// bilgisini (en/boy, toplam kesim uzunluğu, pierce sayısı) döner.
    /// </summary>
    [HttpPost("analyze")]
    [RequestSizeLimit(50 * 1024 * 1024)] // 50 MB
    public async Task<ActionResult<CadAnalysisResult>> Analyze(
        IFormFile? file,
        CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
        {
            return BadRequest(new CadAnalysisResult
            {
                Success = false,
                Error = "No file uploaded."
            });
        }

        var extension = Path.GetExtension(file.FileName);
        if (!string.Equals(extension, ".dxf", StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(new CadAnalysisResult
            {
                Success = false,
                Error = "Only .dxf files are supported."
            });
        }

        // Yüklenen dosyayı geçici bir yola yaz.
        var tempPath = Path.Combine(
            Path.GetTempPath(),
            $"cad_upload_{Guid.NewGuid():N}.dxf");

        try
        {
            await using (var stream = System.IO.File.Create(tempPath))
            {
                await file.CopyToAsync(stream, cancellationToken);
            }

            var result = await _cadProcessingService.AnalyzeDxfAsync(tempPath, cancellationToken);

            if (!result.Success)
            {
                _logger.LogWarning("CAD analysis failed: {Error}", result.Error);
                return UnprocessableEntity(result);
            }

            return Ok(result);
        }
        catch (OperationCanceledException)
        {
            return StatusCode(StatusCodes.Status499ClientClosedRequest, new CadAnalysisResult
            {
                Success = false,
                Error = "Request cancelled."
            });
        }
        finally
        {
            try
            {
                if (System.IO.File.Exists(tempPath))
                {
                    System.IO.File.Delete(tempPath);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to delete temp upload {Path}", tempPath);
            }
        }
    }
}
