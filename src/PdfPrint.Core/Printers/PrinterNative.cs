using System.Runtime.InteropServices;

namespace PdfPrint.Core.Printers;

/// <summary>The two questions System.Drawing can't answer: is "no duplex" a real answer, and which port is it on.</summary>
internal static class PrinterNative
{
    private const ushort DC_DUPLEX = 7;

    /// <returns>True or false as the driver says, or null if it didn't answer.</returns>
    public static bool? Duplex(string printer, string? port) =>
        DeviceCapabilitiesW(printer, port, DC_DUPLEX, IntPtr.Zero, IntPtr.Zero) switch
        {
            0 => false,
            > 0 => true,
            _ => null,
        };

    /// <returns>The port name, e.g. "PORTPROMPT:" for Microsoft Print to PDF, or null if it can't be read.</returns>
    public static string? Port(string printer)
    {
        if (!OpenPrinterW(printer, out var handle, IntPtr.Zero))
            return null;
        try
        {
            GetPrinterW(handle, 5, IntPtr.Zero, 0, out int size);
            if (size <= 0)
                return null;
            var buffer = Marshal.AllocHGlobal(size);
            try
            {
                // PRINTER_INFO_5: pPrinterName, pPortName, ...
                return GetPrinterW(handle, 5, buffer, size, out _)
                    ? Marshal.PtrToStringUni(Marshal.ReadIntPtr(buffer, IntPtr.Size))
                    : null;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        finally
        {
            ClosePrinter(handle);
        }
    }

    [DllImport("winspool.drv", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int DeviceCapabilitiesW(string device, string? port, ushort capability, IntPtr output, IntPtr devMode);

    [DllImport("winspool.drv", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenPrinterW(string name, out IntPtr handle, IntPtr defaults);

    [DllImport("winspool.drv", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetPrinterW(IntPtr handle, int level, IntPtr buffer, int size, out int needed);

    [DllImport("winspool.drv", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ClosePrinter(IntPtr handle);
}
