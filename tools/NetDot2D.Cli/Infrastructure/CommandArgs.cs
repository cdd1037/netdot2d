namespace NetDot2D.Cli;

internal static class CommandArgs
{
    public static (string[] Options, string[] Extra) Split(string[] args)
    {
        int separator = Array.IndexOf(args, "--");
        return separator < 0 ? (args, []) : (args[..separator], args[(separator + 1)..]);
    }

    public static string Value(string[] args, ref int i)
    {
        if (i + 1 == args.Length || string.IsNullOrWhiteSpace(args[i + 1]) || args[i + 1].StartsWith('-'))
            throw new UsageException($"Expected a value after {args[i]}.");
        return args[++i];
    }
}
