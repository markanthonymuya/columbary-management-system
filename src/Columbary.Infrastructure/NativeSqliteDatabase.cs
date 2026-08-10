using System.Runtime.InteropServices;

namespace Columbary.Infrastructure;

internal sealed partial class NativeSqliteDatabase : IDisposable
{
    private const int Ok = 0;
    private const int Row = 100;
    private const int OpenReadWrite = 0x00000002;
    private const int OpenCreate = 0x00000004;
    private static readonly nint Transient = new(-1);
    private nint _handle;

    private NativeSqliteDatabase(nint handle) => _handle = handle;

    public static NativeSqliteDatabase Open(string path)
    {
        var result = Native.sqlite3_open_v2(path, out var handle, OpenReadWrite | OpenCreate, null);
        if (result != Ok) throw Error(handle, result, "Unable to open SQLite database");
        return new NativeSqliteDatabase(handle);
    }

    public void Execute(string sql, params object?[] parameters)
    {
        if (parameters.Length == 0)
        {
            var result = Native.sqlite3_exec(_handle, sql, nint.Zero, nint.Zero, out var error);
            if (result != Ok)
            {
                var message = error == nint.Zero ? "SQLite execution failed." : Marshal.PtrToStringUTF8(error)!;
                if (error != nint.Zero) Native.sqlite3_free(error);
                throw new InvalidOperationException($"{message} (SQLite {result})");
            }
            return;
        }

        using var statement = Prepare(sql);
        Bind(statement.Handle, parameters);
        var step = Native.sqlite3_step(statement.Handle);
        if (step is not Ok and not 101) throw Error(_handle, step, "SQLite command failed");
    }

    public long QueryInt64(string sql, params object?[] parameters)
    {
        using var statement = Prepare(sql);
        Bind(statement.Handle, parameters);
        var step = Native.sqlite3_step(statement.Handle);
        if (step != Row) throw Error(_handle, step, "SQLite query returned no row");
        return Native.sqlite3_column_int64(statement.Handle, 0);
    }

    public string? QueryText(string sql, params object?[] parameters)
    {
        using var statement = Prepare(sql);
        Bind(statement.Handle, parameters);
        var step = Native.sqlite3_step(statement.Handle);
        if (step != Row) return null;
        var pointer = Native.sqlite3_column_text(statement.Handle, 0);
        return pointer == nint.Zero ? null : Marshal.PtrToStringUTF8(pointer);
    }

    public IReadOnlyList<IReadOnlyDictionary<string, string?>> Query(string sql, params object?[] parameters)
    {
        using var statement = Prepare(sql);
        Bind(statement.Handle, parameters);
        var rows = new List<IReadOnlyDictionary<string, string?>>();
        var columnCount = Native.sqlite3_column_count(statement.Handle);
        while (true)
        {
            var step = Native.sqlite3_step(statement.Handle);
            if (step == 101) break;
            if (step != Row) throw Error(_handle, step, "SQLite query failed");
            var row = new Dictionary<string, string?>(columnCount, StringComparer.OrdinalIgnoreCase);
            for (var column = 0; column < columnCount; column++)
            {
                var namePointer = Native.sqlite3_column_name(statement.Handle, column);
                var valuePointer = Native.sqlite3_column_text(statement.Handle, column);
                var name = Marshal.PtrToStringUTF8(namePointer) ?? $"Column{column}";
                row[name] = valuePointer == nint.Zero ? null : Marshal.PtrToStringUTF8(valuePointer);
            }
            rows.Add(row);
        }
        return rows;
    }

    private Statement Prepare(string sql)
    {
        var result = Native.sqlite3_prepare_v2(_handle, sql, -1, out var statement, nint.Zero);
        if (result != Ok) throw Error(_handle, result, "Unable to prepare SQLite statement");
        return new Statement(statement);
    }

    private static void Bind(nint statement, object?[] parameters)
    {
        for (var i = 0; i < parameters.Length; i++)
        {
            var index = i + 1;
            var result = parameters[i] switch
            {
                int value => Native.sqlite3_bind_int64(statement, index, value),
                long value => Native.sqlite3_bind_int64(statement, index, value),
                string value => Native.sqlite3_bind_text(statement, index, value, -1, Transient),
                null => Native.sqlite3_bind_null(statement, index),
                _ => throw new NotSupportedException($"SQLite parameter type {parameters[i]!.GetType().Name} is not supported.")
            };
            if (result != Ok) throw new InvalidOperationException($"Unable to bind SQLite parameter {index} (SQLite {result}).");
        }
    }

    private static Exception Error(nint handle, int code, string prefix)
    {
        var pointer = handle == nint.Zero ? nint.Zero : Native.sqlite3_errmsg(handle);
        var message = pointer == nint.Zero ? "Unknown SQLite error" : Marshal.PtrToStringUTF8(pointer);
        return new InvalidOperationException($"{prefix}: {message} (SQLite {code})");
    }

    public void Dispose()
    {
        if (_handle == nint.Zero) return;
        Native.sqlite3_close(_handle);
        _handle = nint.Zero;
    }

    private sealed class Statement(nint handle) : IDisposable
    {
        public nint Handle { get; } = handle;
        public void Dispose() => Native.sqlite3_finalize(Handle);
    }

    private static partial class Native
    {
        [LibraryImport("winsqlite3.dll", StringMarshalling = StringMarshalling.Utf8)]
        internal static partial int sqlite3_open_v2(string filename, out nint database, int flags, string? vfs);
        [LibraryImport("winsqlite3.dll", StringMarshalling = StringMarshalling.Utf8)]
        internal static partial int sqlite3_exec(nint database, string sql, nint callback, nint context, out nint errorMessage);
        [LibraryImport("winsqlite3.dll", StringMarshalling = StringMarshalling.Utf8)]
        internal static partial int sqlite3_prepare_v2(nint database, string sql, int bytes, out nint statement, nint tail);
        [LibraryImport("winsqlite3.dll")]
        internal static partial int sqlite3_step(nint statement);
        [LibraryImport("winsqlite3.dll")]
        internal static partial long sqlite3_column_int64(nint statement, int column);
        [LibraryImport("winsqlite3.dll")]
        internal static partial int sqlite3_column_count(nint statement);
        [LibraryImport("winsqlite3.dll")]
        internal static partial nint sqlite3_column_name(nint statement, int column);
        [LibraryImport("winsqlite3.dll")]
        internal static partial nint sqlite3_column_text(nint statement, int column);
        [LibraryImport("winsqlite3.dll")]
        internal static partial int sqlite3_bind_int64(nint statement, int index, long value);
        [LibraryImport("winsqlite3.dll", StringMarshalling = StringMarshalling.Utf8)]
        internal static partial int sqlite3_bind_text(nint statement, int index, string value, int bytes, nint destructor);
        [LibraryImport("winsqlite3.dll")]
        internal static partial int sqlite3_bind_null(nint statement, int index);
        [LibraryImport("winsqlite3.dll")]
        internal static partial int sqlite3_finalize(nint statement);
        [LibraryImport("winsqlite3.dll")]
        internal static partial int sqlite3_close(nint database);
        [LibraryImport("winsqlite3.dll")]
        internal static partial nint sqlite3_errmsg(nint database);
        [LibraryImport("winsqlite3.dll")]
        internal static partial void sqlite3_free(nint pointer);
    }
}
