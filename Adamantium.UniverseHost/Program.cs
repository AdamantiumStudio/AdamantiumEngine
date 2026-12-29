using Adamantium.Core.DependencyInjection;
using Serilog;
using Serilog.Events;

namespace Adamantium.UniverseHost;

/// <summary>Started with the name of the pipe to serve its viewer on; everything else comes from the viewer.</summary>
public static class Program
{
    public static int Main(string[] args) => Run(args);

    /// <summary>Serves a viewer on the pipe <paramref name="args"/> name and plays the game it launches, in what
    /// <paramref name="makeUniverse"/> makes - an application's own host, giving a game more, starts here too - and
    /// returns the exit code.</summary>
    public static int Run(string[] args, Func<IDependencyContainer, IGameUniverse> makeUniverse = null)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (args.Length != 1 || string.IsNullOrWhiteSpace(args[0]))
        {
            // The program run - an application's own host too - by its name.
            var name = System.Reflection.Assembly.GetEntryAssembly()?.GetName().Name ?? "Adamantium.UniverseHost";
            Console.Error.WriteLine(name + " <pipe to serve the viewer on>");
            return 2;
        }

        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Warning()
            .WriteTo.Console(standardErrorFromLevel: LogEventLevel.Verbose)
            .CreateLogger();
        try
        {
            using var host = new UniverseHost(makeUniverse);
            var stopAsked = false;
            Console.CancelKeyPress += (_, cancel) =>
            {
                cancel.Cancel = !stopAsked;
                stopAsked = true;
                host.Stop();
            };
            host.Serve(args[0]);
            return host.ExitCode;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine("The game could not play: " + exception);
            return 1;
        }
        finally
        {
            Log.CloseAndFlush();
        }
    }
}
