using System;

namespace Ocria.NET.Cli;

internal static class Program
{
    private static int Main(string[] args)
    {
        Console.Error.WriteLine("Ocria.NET CLI is not yet implemented in Phase 01 (Foundation).");
        return args.Length == 0 ? 1 : 2;
    }
}
