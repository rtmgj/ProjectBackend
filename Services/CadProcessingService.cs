using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ProjectBackend.Services;

public class CadProcessingService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public async Task<CadAnalysisResult> AnalyzeDxfAsync(
        string dxfPath,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(dxfPath))
        {
            return new CadAnalysisResult
            {
                Success = false,
                Error = "DXF path is empty."
            };
        }

        if (!File.Exists(dxfPath))
        {
            return new CadAnalysisResult
            {
                Success = false,
                Error = $"DXF file not found: {dxfPath}"
            };
        }

        var freeCadCmd = Environment.GetEnvironmentVariable("FREECAD_CMD")
                         ?? "/Applications/FreeCAD.app/Contents/Resources/bin/freecadcmd";

        var scriptPath = Environment.GetEnvironmentVariable("CAD_ANALYZE_SCRIPT")
                        ?? Path.Combine(AppContext.BaseDirectory, "analyze_dxf.py");

        if (!File.Exists(scriptPath))
        {
            return new CadAnalysisResult
            {
                Success = false,
                Error = $"Python script not found: {scriptPath}"
            };
        }

        var outputPath = Path.Combine(
            Path.GetTempPath(),
            $"cad_result_{Guid.NewGuid():N}.json");

        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = freeCadCmd,
                Arguments = $"\"{scriptPath}\"",
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = Path.GetDirectoryName(scriptPath) ?? AppContext.BaseDirectory
            };

            startInfo.EnvironmentVariables["DXF_FILE"] = dxfPath;
            startInfo.EnvironmentVariables["OUTPUT_FILE"] = outputPath;

            using var process = new Process
            {
                StartInfo = startInfo,
                EnableRaisingEvents = true
            };

            if (!process.Start())
            {
                return new CadAnalysisResult
                {
                    Success = false,
                    Error = "Failed to start FreeCAD process."
                };
            }

            var stdoutTask = process.StandardOutput.ReadToEndAsync();
            var stderrTask = process.StandardError.ReadToEndAsync();

            await process.WaitForExitAsync(cancellationToken);
            var stdout = await stdoutTask;
            var stderr = await stderrTask;

            if (process.ExitCode != 0)
            {
                var message = string.IsNullOrWhiteSpace(stderr)
                    ? $"FreeCAD exited with code {process.ExitCode}."
                    : $"FreeCAD exited with code {process.ExitCode}: {stderr.Trim()}";

                return new CadAnalysisResult
                {
                    Success = false,
                    Error = message
                };
            }

            if (!File.Exists(outputPath))
            {
                return new CadAnalysisResult
                {
                    Success = false,
                    Error = string.IsNullOrWhiteSpace(stdout)
                        ? "Result file was not created."
                        : $"Result file was not created. Stdout: {stdout.Trim()}"
                };
            }

            var jsonContent = await File.ReadAllTextAsync(outputPath, cancellationToken);
            var result = JsonSerializer.Deserialize<CadAnalysisResult>(jsonContent, JsonOptions);

            return result ?? new CadAnalysisResult
            {
                Success = false,
                Error = "Result JSON is empty or invalid."
            };
        }
        catch (OperationCanceledException)
        {
            return new CadAnalysisResult
            {
                Success = false,
                Error = "Operation cancelled."
            };
        }
        catch (Exception ex)
        {
            return new CadAnalysisResult
            {
                Success = false,
                Error = $"Processing failed: {ex.Message}"
            };
        }
        finally
        {
            try
            {
                if (File.Exists(outputPath))
                {
                    File.Delete(outputPath);
                }
            }
            catch
            {
                // Ignore cleanup failures.
            }
        }
    }
}
