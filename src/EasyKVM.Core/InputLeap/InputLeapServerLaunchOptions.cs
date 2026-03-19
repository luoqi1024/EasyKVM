namespace EasyKVM.Core.InputLeap;

public sealed record InputLeapServerLaunchOptions(
    string ServerScreenName,
    string ClientScreenName,
    InputLeapScreenSide ClientSide,
    string? ListenAddress = null,
    string? ServerHostAlias = null,
    string? ClientHostAlias = null);
