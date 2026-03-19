namespace EasyKVM.Core.InputLeap;

public sealed record InputLeapServerConfiguration(
    string ServerScreenName,
    string ClientScreenName,
    InputLeapScreenSide ClientSide,
    string? ServerHostAlias = null,
    string? ClientHostAlias = null);
