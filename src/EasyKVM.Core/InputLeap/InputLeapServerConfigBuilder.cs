using System.Text;

namespace EasyKVM.Core.InputLeap;

public sealed class InputLeapServerConfigBuilder
{
    public string Build(InputLeapServerConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        ValidateScreenName(configuration.ServerScreenName, nameof(configuration.ServerScreenName));
        ValidateScreenName(configuration.ClientScreenName, nameof(configuration.ClientScreenName));

        if (!string.IsNullOrWhiteSpace(configuration.ServerHostAlias))
        {
            ValidateAlias(configuration.ServerHostAlias, nameof(configuration.ServerHostAlias));
        }

        if (!string.IsNullOrWhiteSpace(configuration.ClientHostAlias))
        {
            ValidateAlias(configuration.ClientHostAlias, nameof(configuration.ClientHostAlias));
        }

        var serverToClient = ToConfigToken(configuration.ClientSide);
        var clientToServer = ToConfigToken(GetOppositeSide(configuration.ClientSide));

        var builder = new StringBuilder();
        builder.AppendLine("section: screens");
        builder.AppendLine($"    {configuration.ServerScreenName}:");
        builder.AppendLine($"    {configuration.ClientScreenName}:");
        builder.AppendLine("end");
        builder.AppendLine();
        builder.AppendLine("section: links");
        builder.AppendLine($"    {configuration.ServerScreenName}:");
        builder.AppendLine($"        {serverToClient} = {configuration.ClientScreenName}");
        builder.AppendLine($"    {configuration.ClientScreenName}:");
        builder.AppendLine($"        {clientToServer} = {configuration.ServerScreenName}");
        builder.AppendLine("end");
        builder.AppendLine();
        builder.AppendLine("section: options");
        builder.AppendLine("    clipboardSharing = false");
        builder.AppendLine("    screenSaverSync = false");
        builder.AppendLine("end");

        if (!string.IsNullOrWhiteSpace(configuration.ServerHostAlias) || !string.IsNullOrWhiteSpace(configuration.ClientHostAlias))
        {
            builder.AppendLine();
            builder.AppendLine("section: aliases");

            if (!string.IsNullOrWhiteSpace(configuration.ServerHostAlias))
            {
                builder.AppendLine($"    {configuration.ServerScreenName}:");
                builder.AppendLine($"        {configuration.ServerHostAlias}");
            }

            if (!string.IsNullOrWhiteSpace(configuration.ClientHostAlias))
            {
                builder.AppendLine($"    {configuration.ClientScreenName}:");
                builder.AppendLine($"        {configuration.ClientHostAlias}");
            }

            builder.AppendLine("end");
        }

        return builder.ToString();
    }

    private static void ValidateScreenName(string value, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("屏幕名不能为空。", parameterName);
        }

        if (value.IndexOfAny(['\r', '\n', ':', '\t']) >= 0)
        {
            throw new ArgumentException("屏幕名不能包含换行、冒号或制表符。", parameterName);
        }
    }

    private static void ValidateAlias(string value, string parameterName)
    {
        if (value.IndexOfAny(['\r', '\n', ':', '\t']) >= 0)
        {
            throw new ArgumentException("主机别名不能包含换行、冒号或制表符。", parameterName);
        }
    }

    private static string ToConfigToken(InputLeapScreenSide side)
    {
        return side switch
        {
            InputLeapScreenSide.Left => "left",
            InputLeapScreenSide.Right => "right",
            InputLeapScreenSide.Up => "up",
            InputLeapScreenSide.Down => "down",
            _ => throw new ArgumentOutOfRangeException(nameof(side), side, "不支持的屏幕方向。")
        };
    }

    private static InputLeapScreenSide GetOppositeSide(InputLeapScreenSide side)
    {
        return side switch
        {
            InputLeapScreenSide.Left => InputLeapScreenSide.Right,
            InputLeapScreenSide.Right => InputLeapScreenSide.Left,
            InputLeapScreenSide.Up => InputLeapScreenSide.Down,
            InputLeapScreenSide.Down => InputLeapScreenSide.Up,
            _ => throw new ArgumentOutOfRangeException(nameof(side), side, "不支持的屏幕方向。")
        };
    }
}
