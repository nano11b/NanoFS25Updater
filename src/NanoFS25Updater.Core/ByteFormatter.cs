namespace NanoFS25Updater.Core;

public static class ByteFormatter
{
    public static string Format(long? amount) => amount switch
    {
        >= 1L << 30 => $"{amount.Value / (double)(1L << 30):0.0} GiB",
        >= 1L << 20 => $"{amount.Value / (double)(1L << 20):0.0} MiB",
        >= 1L << 10 => $"{amount.Value / 1024.0:0.0} KiB",
        { } bytes => $"{bytes} B",
        _ => "—"
    };
}
