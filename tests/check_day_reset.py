"""Run with python3 tests/check_day_reset.py (requires .NET SDK 6+).

Compile the production day-reset methods with a fixed clock outside cTrader.
No cTrader runtime or test packages are needed; build artifacts stay temporary.
"""
from pathlib import Path
import subprocess
import tempfile

source = (Path(__file__).resolve().parents[1] / "PnLDashboard.cs").read_text()
calculations = source[source.index("        private DateTime TodaysOpenUtc()"):
                      source.index("        private List<HistoricalTrade> TodaysClosed()")]
zones = source[source.index("        private static TimeZoneInfo ResolveZone"):
               source.index("        private Color ParseColor")]
enum = source[source.index("    public enum DayZone"):source.index("    public enum ScopeMode")]
program = "using System;\nusing System.Linq;\n" + enum + """
class Check {
    DayZone DayResetZone;
    int DayResetHour;
    (DateTime Time, DateTime TimeInUtc) Server;
""" + calculations + zones + """
    static int Main() {
        int failures = 0;
        var cases = new[] {
            (DayZone.NewYork, 2, "2026-03-08T06:59:59Z", "2026-03-07T07:00:00Z"),
            (DayZone.NewYork, 2, "2026-03-08T07:00:00Z", "2026-03-08T07:00:00Z"),
            (DayZone.NewYork, 2, "2026-03-09T05:00:00Z", "2026-03-08T07:00:00Z"),
            (DayZone.London, 1, "2026-03-29T01:00:00Z", "2026-03-29T01:00:00Z"),
            (DayZone.NewYork, 1, "2026-11-01T04:59:59Z", "2026-10-31T05:00:00Z"),
            (DayZone.NewYork, 1, "2026-11-01T05:00:00Z", "2026-11-01T05:00:00Z"),
            (DayZone.NewYork, 1, "2026-11-01T05:30:00Z", "2026-11-01T05:00:00Z"),
            (DayZone.NewYork, 1, "2026-11-01T06:30:00Z", "2026-11-01T05:00:00Z"),
            (DayZone.London, 1, "2026-10-25T00:30:00Z", "2026-10-25T00:00:00Z"),
            (DayZone.London, 1, "2026-10-25T01:30:00Z", "2026-10-25T00:00:00Z"),
            (DayZone.UTC, 0, "2026-09-09T12:00:00Z", "2026-09-09T00:00:00Z"),
            (DayZone.UTC, 17, "2026-09-09T12:00:00Z", "2026-09-08T17:00:00Z"),
            (DayZone.ServerTime, 0, "2026-09-09T12:00:00Z", "2026-09-09T00:00:00Z"),
            (DayZone.Tokyo, 0, "2026-09-09T12:00:00Z", "2026-09-08T15:00:00Z"),
            (DayZone.NewYork, 17, "2026-03-08T20:30:00Z", "2026-03-07T22:00:00Z"),
            (DayZone.NewYork, 17, "2026-03-08T21:00:00Z", "2026-03-08T21:00:00Z")
        };
        foreach (var c in cases) {
            var now = DateTime.Parse(c.Item3).ToUniversalTime();
            var expected = DateTime.Parse(c.Item4).ToUniversalTime();
            var check = new Check { DayResetZone = c.Item1, DayResetHour = c.Item2,
                                    Server = (now, now) };
            try {
                var actual = check.TodaysOpenUtc();
                if (actual != expected || actual > now)
                    throw new Exception($"expected {expected:O}, got {actual:O}");
            } catch (Exception e) {
                failures++;
                Console.WriteLine($"FAIL {c.Item1} hour={c.Item2} now={c.Item3}: {e.Message}");
            }
        }
        Console.WriteLine($"{cases.Length - failures}/{cases.Length} day-reset checks passed");
        return failures == 0 ? 0 : 1;
    }
}
"""
sdk = subprocess.check_output(["dotnet", "--version"], text=True).strip().split(".")[0]
with tempfile.TemporaryDirectory(prefix="pnl-day-reset-") as folder:
    root = Path(folder)
    (root / "Check.csproj").write_text(
        '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>'
        f'<OutputType>Exe</OutputType><TargetFramework>net{sdk}.0</TargetFramework>'
        '</PropertyGroup></Project>')
    (root / "Program.cs").write_text(program)
    result = subprocess.run(["dotnet", "run", "--project", str(root / "Check.csproj")])
    raise SystemExit(result.returncode)
