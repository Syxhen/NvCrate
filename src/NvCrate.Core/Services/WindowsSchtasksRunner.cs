using System.Diagnostics;

namespace NvCrate.Core.Services;

public interface IScheduledTaskRunner
{
    string QueryCsvNoHeader();
    string? QueryTaskXml(string fullTaskPath);
    void SetTaskEnabled(string fullTaskPath, bool enabled);
}

public sealed class WindowsSchtasksRunner : IScheduledTaskRunner
{
    public string QueryCsvNoHeader()
    {
        (int exitCode, string stdout, _) = RunSchtasks("/Query /FO CSV /NH");
        return exitCode == 0 ? stdout : string.Empty;
    }

    public string? QueryTaskXml(string fullTaskPath)
    {
        (int exitCode, string stdout, _) = RunSchtasks($"/Query /TN \"{fullTaskPath}\" /XML");
        return exitCode == 0 && !string.IsNullOrWhiteSpace(stdout) ? stdout : null;
    }

    public void SetTaskEnabled(string fullTaskPath, bool enabled)
    {
        string action = enabled ? "/ENABLE" : "/DISABLE";
        (int exitCode, string stdout, string stderr) = RunSchtasks($"/Change /TN \"{fullTaskPath}\" {action}");
        if (exitCode != 0)
        {
            string details = string.IsNullOrWhiteSpace(stderr) ? stdout.Trim() : stderr.Trim();
            throw new InvalidOperationException(
                string.IsNullOrWhiteSpace(details)
                    ? $"schtasks.exe failed with exit code {exitCode} for '{fullTaskPath}'."
                    : details);
        }
    }

    private static (int ExitCode, string Stdout, string Stderr) RunSchtasks(string arguments)
    {
        try
        {
            string exePath = Path.Combine(Environment.SystemDirectory, "schtasks.exe");
            using var proc = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = File.Exists(exePath) ? exePath : "schtasks.exe",
                    Arguments = arguments,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };

            if (!proc.Start())
            {
                return (-1, string.Empty, "Unable to launch schtasks.exe.");
            }

            Task<string> stdoutTask = proc.StandardOutput.ReadToEndAsync();
            Task<string> stderrTask = proc.StandardError.ReadToEndAsync();
            proc.WaitForExit(10000);
            Task.WaitAll([stdoutTask, stderrTask], 2000);

            return (proc.ExitCode, stdoutTask.GetAwaiter().GetResult(), stderrTask.GetAwaiter().GetResult());
        }
        catch (Exception ex)
        {
            return (-1, string.Empty, ex.Message);
        }
    }
}

