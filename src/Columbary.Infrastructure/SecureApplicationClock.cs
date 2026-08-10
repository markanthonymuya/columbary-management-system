using System.Diagnostics;

namespace Columbary.Infrastructure;

internal static class SecureApplicationClock
{
    private static readonly object Gate=new();private static DateTimeOffset? _anchor;private static readonly Stopwatch Elapsed=Stopwatch.StartNew();
    public static DateTimeOffset Now(NativeSqliteDatabase db)
    {
        lock(Gate)
        {
            db.Execute("CREATE TABLE IF NOT EXISTS secure_clock(id INTEGER PRIMARY KEY CHECK(id=1),max_utc TEXT NOT NULL)");
            var system=DateTimeOffset.UtcNow;var storedText=db.QueryText("SELECT max_utc FROM secure_clock WHERE id=1");var stored=DateTimeOffset.TryParse(storedText,out var parsed)?parsed:system;
            _anchor??=system>stored?system:stored;var monotonic=_anchor.Value+Elapsed.Elapsed;var trusted=new[]{system,stored,monotonic}.Max();
            db.Execute("INSERT INTO secure_clock(id,max_utc) VALUES(1,?1) ON CONFLICT(id) DO UPDATE SET max_utc=CASE WHEN max_utc<excluded.max_utc THEN excluded.max_utc ELSE max_utc END",trusted.ToString("O"));return trusted;
        }
    }
}
