namespace EasyKVM.Core.InputLeap;

public sealed record InputLeapManagedSession(
    InputLeapRole Role,
    int ProcessId,
    string ExecutablePath,
    string WorkingDirectory,
    string? ConfigurationPath,
    string LogPath);
