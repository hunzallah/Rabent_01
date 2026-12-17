using System.Diagnostics;
using System.Drawing;
using System.Net.Http;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Rabbent.Desktop;

public sealed class MainForm : Form
{
    private const string DefaultAppUrl = "http://localhost:5151";

    private readonly string _appUrl = Environment.GetEnvironmentVariable("RABBENT_URL") ?? DefaultAppUrl;
    private readonly string _logPath = Path.Combine(Path.GetTempPath(), "rabbent-desktop.log");
    private readonly object _logLock = new();

    private readonly WebView2 _webView;
    private readonly Label _statusLabel;
    private Process? _serverProcess;
    private bool _startedServer;

    public MainForm()
    {
        Text = "RABBENT";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(1024, 700);
        Size = new Size(1440, 900);
        BackColor = Color.FromArgb(247, 244, 239);

        _webView = new WebView2
        {
            Dock = DockStyle.Fill,
            Visible = false
        };

        _statusLabel = new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter,
            Font = new Font("Georgia", 18f, FontStyle.Regular),
            ForeColor = Color.FromArgb(70, 66, 60),
            BackColor = Color.FromArgb(247, 244, 239),
            Text = "RABBENT\r\n\r\nStarting your atelier..."
        };

        Controls.Add(_webView);
        Controls.Add(_statusLabel);
        _statusLabel.BringToFront();

        Shown += MainForm_Shown;
    }

    private async void MainForm_Shown(object? sender, EventArgs e)
    {
        try
        {
            Log("Desktop host starting.");

            var userDataFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Rabbent",
                "WebView2");
            Directory.CreateDirectory(userDataFolder);

            var environment = await CoreWebView2Environment.CreateAsync(userDataFolder: userDataFolder);
            await _webView.EnsureCoreWebView2Async(environment);
            ConfigureWebView();

            if (!await IsServerRunningAsync())
            {
                _serverProcess = StartServer();
                _startedServer = true;

                if (_serverProcess is null)
                {
                    throw new InvalidOperationException(
                        "Could not start the RABBENT backend. Make sure Rabbent.Api.csproj is available.");
                }

                if (!await WaitForServerAsync())
                {
                    throw new TimeoutException(
                        "The RABBENT backend did not start. Check the desktop log for details.");
                }
            }

            _webView.Source = new Uri(_appUrl);
            _webView.Visible = true;
            _webView.BringToFront();
            _statusLabel.Visible = false;
            Log("Loading " + _appUrl);
        }
        catch (WebView2RuntimeNotFoundException)
        {
            ShowError(
                "Microsoft Edge WebView2 Runtime is not installed.\r\n\r\n" +
                "Install the WebView2 Runtime, then open RABBENT again.");
        }
        catch (Exception ex)
        {
            Log("ERROR " + ex);
            ShowError(ex.Message);
        }
    }

    private void ConfigureWebView()
    {
        _webView.DefaultBackgroundColor = Color.FromArgb(247, 244, 239);

        var core = _webView.CoreWebView2;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.AreDevToolsEnabled = true;
        core.Settings.AreDefaultContextMenusEnabled = true;
        core.Settings.IsZoomControlEnabled = true;

        core.NewWindowRequested += OnNewWindowRequested;
        core.PermissionRequested += OnPermissionRequested;
        core.ProcessFailed += OnProcessFailed;
    }

    private void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        e.Handled = true;

        if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri))
        {
            return;
        }

        if (uri.Scheme is "http" or "https")
        {
            if (uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || uri.Host == "127.0.0.1")
            {
                _webView.Source = uri;
            }
            else
            {
                Process.Start(new ProcessStartInfo(uri.ToString()) { UseShellExecute = true });
            }
        }
        else if (uri.Scheme is "mailto" or "tel")
        {
            Process.Start(new ProcessStartInfo(uri.ToString()) { UseShellExecute = true });
        }
    }

    private void OnPermissionRequested(object? sender, CoreWebView2PermissionRequestedEventArgs e)
    {
        if (e.PermissionKind == CoreWebView2PermissionKind.Geolocation)
        {
            e.State = CoreWebView2PermissionState.Allow;
        }
    }

    private void OnProcessFailed(object? sender, CoreWebView2ProcessFailedEventArgs e)
    {
        Log("WebView process failed: " + e.ProcessFailedKind);

        if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited)
        {
            BeginInvoke(() => ShowError("The embedded browser stopped unexpectedly. Please restart RABBENT."));
        }
    }

    private async Task<bool> IsServerRunningAsync()
    {
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
            using var response = await client.GetAsync(_appUrl);
            return response.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    private Process? StartServer()
    {
        var repoRoot = FindRepoRoot();
        if (repoRoot is null)
        {
            Log("Could not locate Rabbent.Api.csproj.");
            return null;
        }

        var projectPath = Path.Combine(repoRoot, "Rabbent.Api.csproj");
        var startInfo = new ProcessStartInfo
        {
            FileName = "dotnet",
            Arguments = $"run --no-build --project \"{projectPath}\"",
            WorkingDirectory = repoRoot,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        startInfo.Environment["ASPNETCORE_ENVIRONMENT"] = "Development";

        var process = new Process
        {
            StartInfo = startInfo,
            EnableRaisingEvents = true
        };

        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is not null) Log("[api] " + e.Data);
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is not null) Log("[api:err] " + e.Data);
        };
        process.Exited += (_, _) =>
        {
            Log($"Backend exited with code {process.ExitCode}.");
        };

        try
        {
            if (!process.Start())
            {
                return null;
            }

            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            Log("Started backend PID " + process.Id);
            return process;
        }
        catch (Exception ex)
        {
            Log("Failed to start backend: " + ex);
            process.Dispose();
            return null;
        }
    }

    private async Task<bool> WaitForServerAsync()
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };

        for (var attempt = 0; attempt < 90; attempt++)
        {
            if (_serverProcess is { HasExited: true })
            {
                Log("Backend exited before becoming ready.");
                return false;
            }

            try
            {
                using var response = await client.GetAsync(_appUrl);
                if (response.IsSuccessStatusCode)
                {
                    return true;
                }
            }
            catch
            {
            }

            await Task.Delay(500);
        }

        return false;
    }

    private static string? FindRepoRoot()
    {
        var configuredRoot = Environment.GetEnvironmentVariable("RABBENT_REPO_ROOT");
        if (!string.IsNullOrWhiteSpace(configuredRoot) &&
            File.Exists(Path.Combine(configuredRoot, "Rabbent.Api.csproj")))
        {
            return configuredRoot;
        }

        foreach (var startingPoint in new[] { AppContext.BaseDirectory, Environment.CurrentDirectory })
        {
            var directory = new DirectoryInfo(startingPoint);
            while (directory is not null)
            {
                if (File.Exists(Path.Combine(directory.FullName, "Rabbent.Api.csproj")))
                {
                    return directory.FullName;
                }

                directory = directory.Parent;
            }
        }

        return null;
    }

    private void ShowError(string message)
    {
        _webView.Visible = false;
        _statusLabel.Font = new Font("Segoe UI", 11f, FontStyle.Regular);
        _statusLabel.Text =
            "RABBENT could not start.\r\n\r\n" +
            message + "\r\n\r\n" +
            "Log: " + _logPath;
        _statusLabel.Visible = true;
        _statusLabel.BringToFront();
    }

    private void Log(string message)
    {
        try
        {
            lock (_logLock)
            {
                File.AppendAllText(
                    _logPath,
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}");
            }
        }
        catch
        {
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_startedServer && _serverProcess is { HasExited: false })
        {
            Log("Stopping backend PID " + _serverProcess.Id);

            try
            {
                _serverProcess.Kill(entireProcessTree: true);
                _serverProcess.WaitForExit(5000);
            }
            catch (Exception ex)
            {
                Log("Could not stop backend: " + ex.Message);
            }
        }

        _serverProcess?.Dispose();
        _serverProcess = null;
        base.OnFormClosing(e);
    }
}
