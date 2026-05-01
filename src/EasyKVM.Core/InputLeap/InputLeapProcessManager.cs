using EasyKVM.Core.Diagnostics;
using System.Diagnostics;
using System.IO;

namespace EasyKVM.Core.InputLeap;

public sealed class InputLeapProcessManager : IDisposable
{
    private readonly IEasyKvmLogger _logger;
    private readonly InputLeapInstallation _installation;
    private readonly InputLeapServerConfigBuilder _configBuilder;
    private readonly InputLeapJobObject _jobObject;
    private readonly List<ManagedProcessContext> _processes = new();
    private readonly object _syncRoot = new();
    private bool _disposed;

    public InputLeapProcessManager(IEasyKvmLogger logger, string? installationRoot = null)
    {
        _logger = logger;
        _installation = InputLeapBinaryLocator.Resolve(installationRoot);
        _configBuilder = new InputLeapServerConfigBuilder();
        _jobObject = new InputLeapJobObject();

        AppDomain.CurrentDomain.ProcessExit += OnProcessExit;
        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
    }

    public InputLeapInstallation Installation => _installation;

    public InputLeapManagedSession StartServer(InputLeapServerLaunchOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        lock (_syncRoot)
        {
            ThrowIfDisposed();
            EnsureRoleNotRunning(InputLeapRole.Server);

            var sessionDirectory = CreateSessionDirectory(InputLeapRole.Server);
            var profileDirectory = CreateProfileDirectory(sessionDirectory);
            var configPath = Path.Combine(sessionDirectory, "input-leap.conf");
            var logPath = Path.Combine(sessionDirectory, "input-leaps.log");

            var configuration = new InputLeapServerConfiguration(
                options.ServerScreenName,
                options.ClientScreenName,
                options.ClientSide,
                options.ServerHostAlias,
                options.ClientHostAlias);

            File.WriteAllText(configPath, _configBuilder.Build(configuration));

            var startInfo = new ProcessStartInfo(_installation.ServerExecutablePath)
            {
                WorkingDirectory = _installation.RootDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };

            startInfo.ArgumentList.Add("--config");
            startInfo.ArgumentList.Add(configPath);
            startInfo.ArgumentList.Add("--name");
            startInfo.ArgumentList.Add(options.ServerScreenName);
            startInfo.ArgumentList.Add("--no-tray");
            startInfo.ArgumentList.Add("--no-restart");
            startInfo.ArgumentList.Add("--debug");
            startInfo.ArgumentList.Add("INFO");
            startInfo.ArgumentList.Add("--log");
            startInfo.ArgumentList.Add(logPath);
            startInfo.ArgumentList.Add("--profile-dir");
            startInfo.ArgumentList.Add(profileDirectory);
            startInfo.ArgumentList.Add("--disable-crypto");

            if (!string.IsNullOrWhiteSpace(options.ListenAddress))
            {
                startInfo.ArgumentList.Add("--address");
                startInfo.ArgumentList.Add(options.ListenAddress);
            }

            var process = StartManagedProcess(InputLeapRole.Server, startInfo, sessionDirectory, configPath, logPath);

            _logger.Log(
                EasyKvmLogLevel.Info,
                $"Input Leap Server 已启动，PID={process.ProcessId}，Config={configPath}。");

            return process.ToPublicSession();
        }
    }

    public InputLeapManagedSession StartClient(InputLeapClientLaunchOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        lock (_syncRoot)
        {
            ThrowIfDisposed();
            EnsureRoleNotRunning(InputLeapRole.Client);

            var sessionDirectory = CreateSessionDirectory(InputLeapRole.Client);
            var profileDirectory = CreateProfileDirectory(sessionDirectory);
            var logPath = Path.Combine(sessionDirectory, "input-leapc.log");

            var startInfo = new ProcessStartInfo(_installation.ClientExecutablePath)
            {
                WorkingDirectory = _installation.RootDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };

            startInfo.ArgumentList.Add("--name");
            startInfo.ArgumentList.Add(options.ClientScreenName);
            startInfo.ArgumentList.Add("--no-tray");
            startInfo.ArgumentList.Add("--no-restart");
            startInfo.ArgumentList.Add("--debug");
            startInfo.ArgumentList.Add("INFO");
            startInfo.ArgumentList.Add("--log");
            startInfo.ArgumentList.Add(logPath);
            startInfo.ArgumentList.Add("--profile-dir");
            startInfo.ArgumentList.Add(profileDirectory);
            startInfo.ArgumentList.Add("--disable-crypto");
            startInfo.ArgumentList.Add(options.ServerAddress);

            var process = StartManagedProcess(InputLeapRole.Client, startInfo, sessionDirectory, null, logPath);

            _logger.Log(
                EasyKvmLogLevel.Info,
                $"Input Leap Client 已启动，PID={process.ProcessId}，ServerAddress={options.ServerAddress}。");

            return process.ToPublicSession();
        }
    }

    public IReadOnlyList<InputLeapManagedSession> GetRunningSessions()
    {
        lock (_syncRoot)
        {
            return _processes.Select(context => context.ToPublicSession()).ToArray();
        }
    }

    public void StopAll()
    {
        lock (_syncRoot)
        {
            StopAllInternal("StopAll");
        }
    }

    public void Dispose()
    {
        lock (_syncRoot)
        {
            if (_disposed)
            {
                return;
            }

            StopAllInternal("Dispose");
            AppDomain.CurrentDomain.ProcessExit -= OnProcessExit;
            AppDomain.CurrentDomain.UnhandledException -= OnUnhandledException;
            _jobObject.Dispose();
            _disposed = true;
        }
    }

    private ManagedProcessContext StartManagedProcess(
        InputLeapRole role,
        ProcessStartInfo startInfo,
        string sessionDirectory,
        string? configurationPath,
        string logPath)
    {
        _logger.Log(
            EasyKvmLogLevel.Debug,
            $"准备启动 Input Leap {role}，FileName={startInfo.FileName}。");

        var process = Process.Start(startInfo);
        if (process is null)
        {
            throw new InvalidOperationException($"启动 {role} 进程失败，Process.Start 返回 null。");
        }

        _logger.Log(
            EasyKvmLogLevel.Debug,
            $"Input Leap {role} 已创建进程句柄，PID={process.Id}。");

        process.EnableRaisingEvents = true;
        process.Exited += (_, _) => OnManagedProcessExited(process.Id, role);

        _logger.Log(
            EasyKvmLogLevel.Debug,
            $"准备把 Input Leap {role}，PID={process.Id} 绑定到 Job Object。");

        _jobObject.Assign(process);

        _logger.Log(
            EasyKvmLogLevel.Debug,
            $"Input Leap {role}，PID={process.Id} 已绑定到 Job Object。");

        var context = new ManagedProcessContext(role, process, sessionDirectory, configurationPath, logPath);
        _processes.Add(context);
        return context;
    }

    private void EnsureRoleNotRunning(InputLeapRole role)
    {
        if (_processes.Any(process => process.Role == role && !process.Process.HasExited))
        {
            throw new InvalidOperationException($"Input Leap {role} 已经在运行。");
        }
    }

    private string CreateSessionDirectory(InputLeapRole role)
    {
        var root = Path.Combine(Path.GetTempPath(), "EasyKVM", "InputLeap", role.ToString(), DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
        Directory.CreateDirectory(root);
        return root;
    }

    private static string CreateProfileDirectory(string sessionDirectory)
    {
        var profileDirectory = Path.Combine(sessionDirectory, "profile");
        Directory.CreateDirectory(profileDirectory);
        return profileDirectory;
    }

    private void StopAllInternal(string reason)
    {
        for (var index = _processes.Count - 1; index >= 0; index--)
        {
            var context = _processes[index];
            var processId = context.ProcessId;
            var role = context.Role;

            try
            {
                if (!context.Process.HasExited)
                {
                    _logger.Log(
                        EasyKvmLogLevel.Info,
                        $"准备停止 Input Leap {role} 进程，PID={processId}，Reason={reason}。");

                    _logger.Log(
                        EasyKvmLogLevel.Debug,
                        $"正在调用 Kill()，PID={processId}。");

                    context.Process.Kill();

                    _logger.Log(
                        EasyKvmLogLevel.Debug,
                        $"Kill() 已返回，准备等待进程退出，PID={processId}。");

                    if (!context.Process.WaitForExit(3000))
                    {
                        _logger.Log(
                            EasyKvmLogLevel.Warning,
                            $"等待 Input Leap {role} 进程退出超时，PID={processId}。");
                    }
                    else
                    {
                        _logger.Log(
                            EasyKvmLogLevel.Debug,
                            $"Input Leap {role} 进程已完成退出等待，PID={processId}。");
                    }
                }
            }
            catch (Exception exception)
            {
                _logger.Log(
                    EasyKvmLogLevel.Warning,
                    $"停止 Input Leap {role} 进程失败，PID={processId}。",
                    exception);
            }
            finally
            {
                context.Process.Dispose();
            }
        }

        _processes.Clear();
    }

    private void OnManagedProcessExited(int processId, InputLeapRole role)
    {
        lock (_syncRoot)
        {
            var context = _processes.FirstOrDefault(item => item.Process.Id == processId);
            if (context is null)
            {
                return;
            }

            _logger.Log(
                EasyKvmLogLevel.Info,
                $"Input Leap {role} 进程已退出，PID={processId}，ExitCode={context.Process.ExitCode}。");

            _processes.Remove(context);
        }
    }

    private void OnProcessExit(object? sender, EventArgs eventArgs)
    {
        lock (_syncRoot)
        {
            if (_disposed)
            {
                return;
            }

            StopAllInternal("ProcessExit");
        }
    }

    private void OnUnhandledException(object sender, UnhandledExceptionEventArgs eventArgs)
    {
        lock (_syncRoot)
        {
            if (_disposed)
            {
                return;
            }

            StopAllInternal("UnhandledException");
        }
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }

    private sealed record ManagedProcessContext(
        InputLeapRole Role,
        Process Process,
        string SessionDirectory,
        string? ConfigurationPath,
        string LogPath)
    {
        public int ProcessId => Process.Id;

        public InputLeapManagedSession ToPublicSession()
        {
            return new InputLeapManagedSession(
                Role,
                Process.Id,
                Process.StartInfo.FileName ?? string.Empty,
                SessionDirectory,
                ConfigurationPath,
                LogPath);
        }
    }
}
