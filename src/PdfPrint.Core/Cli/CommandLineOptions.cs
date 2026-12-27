namespace PdfPrint.Core.Cli;

public enum CliAction { OpenWindow, View, Print, Register, Unregister, Help }

public sealed record CommandLineOptions
{
    public CliAction Action { get; init; } = CliAction.OpenWindow;
    public PrintMode? Mode { get; init; }
    public string? Printer { get; init; }
    public int Copies { get; init; } = 1;
    public string? Pages { get; init; }
    public bool Greyscale { get; init; }
    public bool ActualSize { get; init; }
    public bool Quiet { get; init; }

    /// <summary>With --register: skip the classic menu (the Windows 11 package provides it).</summary>
    public bool ClassicMenu { get; init; } = true;
    public List<string> Files { get; init; } = [];

    public const string Usage = """
        PDF View/Print

          PdfPrint.exe [files...]                 Open the window with these files
          PdfPrint.exe --view files...            Show each file in the viewer
          PdfPrint.exe --mode <mode> files...     Print straight away
              <mode>        single | duplex | booklet (A3 paper) | booklet-a4
              --printer "<name>"
              --copies N
              --pages "1-4,7"
              --grey
              --actual-size
          PdfPrint.exe --register [--quiet]       Add Explorer right-click menu (current user)
              --no-classic-menu   only the 'Open with' entry (Windows 11 menu comes from the package)
          PdfPrint.exe --unregister [--quiet]     Remove it
        """;

    /// <summary>Parses arguments. File paths are made absolute against <paramref name="workingDirectory"/>.</summary>
    /// <exception cref="ArgumentException">With a message suitable for the user.</exception>
    public static CommandLineOptions Parse(IReadOnlyList<string> args, string? workingDirectory = null)
    {
        workingDirectory ??= Environment.CurrentDirectory;
        var o = new CommandLineOptions();
        var files = new List<string>();

        for (int i = 0; i < args.Count; i++)
        {
            string a = args[i];
            switch (a.ToLowerInvariant())
            {
                case "--mode" or "-m":
                    var m = Next(ref i, a);
                    if (!PrintModeNames.TryParse(m, out var mode))
                        throw new ArgumentException($"Unknown mode '{m}'. Use single, duplex, booklet or booklet-a4.");
                    o = o with { Mode = mode, Action = CliAction.Print };
                    break;
                case "--view":
                    o = o with { Action = CliAction.View };
                    break;
                case "--printer" or "-p":
                    o = o with { Printer = Next(ref i, a) };
                    break;
                case "--copies" or "-c":
                    var c = Next(ref i, a);
                    if (!int.TryParse(c, out int copies) || copies < 1 || copies > 999)
                        throw new ArgumentException($"Copies must be a number from 1 to 999 (got '{c}').");
                    o = o with { Copies = copies };
                    break;
                case "--pages":
                    o = o with { Pages = Next(ref i, a) };
                    break;
                case "--grey" or "--gray" or "--greyscale" or "--grayscale":
                    o = o with { Greyscale = true };
                    break;
                case "--actual-size":
                    o = o with { ActualSize = true };
                    break;
                case "--register":
                    o = o with { Action = CliAction.Register };
                    break;
                case "--unregister":
                    o = o with { Action = CliAction.Unregister };
                    break;
                case "--no-classic-menu":
                    o = o with { ClassicMenu = false };
                    break;
                case "--quiet" or "-q":
                    o = o with { Quiet = true };
                    break;
                case "--help" or "-h" or "/?":
                    o = o with { Action = CliAction.Help };
                    break;
                default:
                    if (a.StartsWith("--", StringComparison.Ordinal))
                        throw new ArgumentException($"Unknown option '{a}'.");
                    files.Add(Path.GetFullPath(a, workingDirectory));
                    break;
            }
        }

        if (o.Action == CliAction.Print && files.Count == 0)
            throw new ArgumentException("--mode needs at least one PDF file.");
        if (o.Action == CliAction.View && files.Count == 0)
            throw new ArgumentException("--view needs at least one PDF file.");

        return o with { Files = files };

        string Next(ref int i, string name)
        {
            if (i + 1 >= args.Count)
                throw new ArgumentException($"{name} needs a value.");
            return args[++i];
        }
    }
}

