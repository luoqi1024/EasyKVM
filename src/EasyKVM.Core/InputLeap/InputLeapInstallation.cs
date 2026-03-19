namespace EasyKVM.Core.InputLeap;

public sealed record InputLeapInstallation(
    string RootDirectory,
    string ServerExecutablePath,
    string ClientExecutablePath,
    string DaemonExecutablePath);
