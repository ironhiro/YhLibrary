namespace YhLibrary.Native;

public class NativeException : Exception
{
    public NativeException(string message, int errorCode, string? libraryName = null, string? functionName = null)
        : base(BuildMessage(message, errorCode, libraryName, functionName))
    {
        ErrorCode = errorCode;
        LibraryName = libraryName;
        FunctionName = functionName;
    }

    public int ErrorCode { get; }

    public string? LibraryName { get; }

    public string? FunctionName { get; }

    private static string BuildMessage(string message, int errorCode, string? libraryName, string? functionName)
    {
        var location = (libraryName, functionName) switch
        {
            (not null, not null) => $" [{libraryName}!{functionName}]",
            (not null, null) => $" [{libraryName}]",
            (null, not null) => $" [{functionName}]",
            _ => string.Empty,
        };
        return $"{message}{location} (error 0x{errorCode:X8})";
    }
}
