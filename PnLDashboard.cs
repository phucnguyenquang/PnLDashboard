using System;
using System.Collections.Generic;
using System.Linq;
using cAlgo.API;
using cAlgo.API.Internals;
namespace cAlgo.Indicators
{
    // ─── Parameter enums ───────────────────────────────────────────────────
    public enum DayZone { UTC, ServerTime, NewYork, London, Tokyo }
    public enum ScopeMode { Account, CurrentSymbol }
    public enum AnchorCorner { TopLeft, TopRight, BottomLeft, BottomRight }
    public enum UiLanguage { Vietnamese, English }

    [Indicator(IsOverlay = true, TimeZone = TimeZones.UTC, AccessRights = AccessRights.None)]
    public class PnLDashboard : Indicator
    {
        // ─── General ───────────────────────────────────────────────────────
        [Parameter("Light Theme", DefaultValue = false, Group = "General")]
        public bool LightTheme { get; set; }
        [Parameter("Background Opacity (0-255)", DefaultValue = 210, MinValue = 0, MaxValue = 255, Group = "General")]
        public int BgOpacity { get; set; }
        [Parameter("Language", DefaultValue = UiLanguage.Vietnamese, Group = "General")]
        public UiLanguage Language { get; set; }
        [Parameter("Refresh Seconds", DefaultValue = 1, MinValue = 1, MaxValue = 3600, Group = "General")]
        public int RefreshSeconds { get; set; }

        // ─── Calculation ───────────────────────────────────────────────────
        [Parameter("Scope", DefaultValue = ScopeMode.Account, Group = "Calculation")]
        public ScopeMode Scope { get; set; }
        [Parameter("Day Reset Zone", DefaultValue = DayZone.UTC, Group = "Calculation")]
        public DayZone DayResetZone { get; set; }
        [Parameter("Day Reset Hour (0-23)", DefaultValue = 0, MinValue = 0, MaxValue = 23, Group = "Calculation")]
        public int DayResetHour { get; set; }

        // ─── Extra rows (off by default → unchanged default look) ───────────
        [Parameter("Show Currency", DefaultValue = false, Group = "Extra Rows")]
        public bool ShowCurrency { get; set; }
        [Parameter("Show Return %", DefaultValue = false, Group = "Extra Rows")]
        public bool ShowReturnPct { get; set; }
        [Parameter("Show Trade Count", DefaultValue = false, Group = "Extra Rows")]
        public bool ShowTradeCount { get; set; }
        [Parameter("Show Win Rate", DefaultValue = false, Group = "Extra Rows")]
        public bool ShowWinRate { get; set; }
        [Parameter("Show Best/Worst", DefaultValue = false, Group = "Extra Rows")]
        public bool ShowBestWorst { get; set; }

        // ─── Layout ────────────────────────────────────────────────────────
        [Parameter("Anchor", DefaultValue = AnchorCorner.TopLeft, Group = "Layout")]
        public AnchorCorner Anchor { get; set; }
        [Parameter("Panel X", DefaultValue = 20, MinValue = 0, Group = "Layout")]
        public int PanelX { get; set; }
        [Parameter("Panel Y", DefaultValue = 20, MinValue = 0, Group = "Layout")]
        public int PanelY { get; set; }
        [Parameter("Panel Width", DefaultValue = 200, MinValue = 120, MaxValue = 600, Group = "Layout")]
        public int PanelWidth { get; set; }
        [Parameter("Font Family", DefaultValue = "Courier New", Group = "Layout")]
        public string FontFamily { get; set; }
        [Parameter("Base Font Size", DefaultValue = 9, MinValue = 6, MaxValue = 24, Group = "Layout")]
        public int BaseFontSize { get; set; }

        // ─── Colors (hex; blank → theme defaults) ──────────────────────────
        [Parameter("Profit Color (#hex)", DefaultValue = "", Group = "Colors")]
        public string ProfitColorHex { get; set; }
        [Parameter("Loss Color (#hex)", DefaultValue = "", Group = "Colors")]
        public string LossColorHex { get; set; }
        [Parameter("Accent Color (#hex)", DefaultValue = "", Group = "Colors")]
        public string AccentColorHex { get; set; }

        // ─── UI refs ───────────────────────────────────────────────────────
        private TextBlock _closedVal, _openVal, _totalVal;
        private TextBlock _returnVal, _countVal, _winVal, _bestVal, _worstVal;
        // ─── Colors ────────────────────────────────────────────────────────
        private Color _bg, _text, _muted, _border;
        private Color _green, _red, _accent;
        private readonly Color GREEN  = Color.FromArgb(255, 0, 210, 120);
        private readonly Color RED    = Color.FromArgb(255, 255, 70, 70);
        private readonly Color ACCENT = Color.FromArgb(255, 0, 205, 155);
        // ─── Layout constants ──────────────────────────────────────────────
        private const int HMargin = 10;     // row left/right inset
        private int ValueColW => Math.Max(60, PanelWidth / 3);
        private int LabelColW => PanelWidth - 2 * HMargin - ValueColW;
        // ──────────────────────────────────────────────────────────────────
        protected override void Initialize()
        {
            int op = Math.Max(0, Math.Min(255, BgOpacity));
            if (!LightTheme)
            {
                _bg     = Color.FromArgb(op,  12, 16, 26);
                _text   = Color.FromArgb(255, 210, 225, 245);
                _muted  = Color.FromArgb(255, 80, 105, 140);
                _border = Color.FromArgb(160, 40, 58, 80);
            }
            else
            {
                _bg     = Color.FromArgb(op,  250, 252, 255);
                _text   = Color.FromArgb(255, 25, 38, 58);
                _muted  = Color.FromArgb(255, 130, 150, 175);
                _border = Color.FromArgb(180, 190, 205, 222);
            }
            _green  = ParseColor(ProfitColorHex, GREEN);
            _red    = ParseColor(LossColorHex, RED);
            _accent = ParseColor(AccentColorHex, ACCENT);

            BuildUI();
            UpdateUI();

            Timer.Start(TimeSpan.FromSeconds(Math.Max(1, RefreshSeconds)));
        }
        public override void Calculate(int index)
        {
            if (index != Bars.Count - 1) return;
            UpdateUI();
        }
        protected override void OnTimer()
        {
            // Refresh even when this chart's symbol is quiet (account-wide P/L).
            UpdateUI();
        }
        // ──────────────────────────────────────────────────────────────────
        //  Calculations
        // ──────────────────────────────────────────────────────────────────
        // Start of the current trading day, expressed in UTC (History/Position
        // times are in the indicator's UTC timezone).
        private DateTime TodaysOpenUtc()
        {
            if (DayResetZone == DayZone.UTC && DayResetHour == 0)
                return Server.Time.Date;                       // back-compat: UTC midnight

            TimeZoneInfo tz = ResolveZone(DayResetZone);
            DateTime nowUtc = Server.TimeInUtc;
            DateTime nowLocal   = TimeZoneInfo.ConvertTimeFromUtc(nowUtc, tz);
            DateTime startLocal = nowLocal.Date.AddHours(DayResetHour);
            DateTime startUtc = ResetTimeUtc(startLocal, tz);
            return startUtc <= nowUtc ? startUtc : ResetTimeUtc(startLocal.AddDays(-1), tz);
        }
        private static DateTime ResetTimeUtc(DateTime local, TimeZoneInfo tz)
        {
            local = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
            // A skipped reset hour takes effect at the first valid local minute.
            while (tz.IsInvalidTime(local)) local = local.AddMinutes(1);
            // Use the first occurrence of a repeated hour so the day resets only once.
            if (tz.IsAmbiguousTime(local))
                return new DateTimeOffset(local, tz.GetAmbiguousTimeOffsets(local).Max()).UtcDateTime;
            return TimeZoneInfo.ConvertTimeToUtc(local, tz);
        }
        private List<HistoricalTrade> TodaysClosed()
        {
            DateTime open = TodaysOpenUtc();
            return History
                .Where(t => t.ClosingTime >= open &&
                            (Scope == ScopeMode.Account || t.SymbolName == SymbolName))
                .ToList();
        }
        private double OpenPnL()
        {
            IEnumerable<Position> ps = Scope == ScopeMode.Account
                ? Positions
                : Positions.Where(p => p.SymbolName == SymbolName);
            return ps.Sum(p => p.NetProfit);
        }
        // ──────────────────────────────────────────────────────────────────
        //  Build UI
        // ──────────────────────────────────────────────────────────────────
        private void BuildUI()
        {
            var L = Labels(Language);

            // Fixed-width panel: background + separators now align to PanelWidth,
            // so row content no longer overflows the panel (display-glitch fix).
            var rows = new StackPanel
            {
                Orientation = Orientation.Vertical,
                BackgroundColor = _bg,
                Width = PanelWidth,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment   = VerticalAlignment.Top,
            };
            // Header
            rows.AddChild(new TextBlock
            {
                Text            = L.Header,
                FontFamily      = FontFamily,
                FontSize        = BaseFontSize,
                FontWeight      = FontWeight.Bold,
                ForegroundColor = _accent,
                Margin          = new Thickness(HMargin, 7, HMargin, 5),
            });
            rows.AddChild(MakeSeparator(_accent, 1, new Thickness(0, 0, 0, 4)));

            // Row A — Closed
            rows.AddChild(MakeRow(L.Closed, out _closedVal));
            rows.AddChild(MakeSeparator(_border, 1));
            // Row C — Open positions
            rows.AddChild(MakeRow(L.Open, out _openVal));
            rows.AddChild(MakeSeparator(_border, 1));
            // Row B — Total (= A + C)
            rows.AddChild(MakeRow(L.Total, out _totalVal, isBold: true));

            // ─── Optional rows ───
            if (ShowReturnPct)  rows.AddChild(MakeRow(L.Return, out _returnVal));
            if (ShowTradeCount) rows.AddChild(MakeRow(L.Count,  out _countVal));
            if (ShowWinRate)    rows.AddChild(MakeRow(L.WinRate, out _winVal));
            if (ShowBestWorst)
            {
                rows.AddChild(MakeRow(L.Best,  out _bestVal));
                rows.AddChild(MakeRow(L.Worst, out _worstVal));
            }

            // Bottom padding
            rows.AddChild(MakeSeparator(Color.Transparent, 4));

            var wrapper = new Border
            {
                HorizontalAlignment = HAlign(Anchor),
                VerticalAlignment   = VAlign(Anchor),
                BackgroundColor     = Color.Transparent,
                Margin              = AnchorMargin(Anchor),
            };
            wrapper.Child = rows;
            Chart.AddControl(wrapper);
        }
        private StackPanel MakeRow(string label, out TextBlock valRef, bool isBold = false)
        {
            var row = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin      = new Thickness(HMargin, 4, HMargin, 4),
            };
            var lbl = new TextBlock
            {
                Text            = label,
                FontFamily      = FontFamily,
                FontSize        = BaseFontSize,
                Width           = LabelColW,
                ForegroundColor = _muted,
                VerticalAlignment = VerticalAlignment.Center,
            };
            var val = new TextBlock
            {
                Text            = "--",
                FontFamily      = FontFamily,
                FontSize        = isBold ? BaseFontSize + 3 : BaseFontSize + 1,
                FontWeight      = isBold ? FontWeight.Bold : FontWeight.Normal,
                Width           = ValueColW,
                ForegroundColor = _text,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment   = VerticalAlignment.Center,
            };
            valRef = val;
            row.AddChild(lbl);
            row.AddChild(val);
            return row;
        }
        private Border MakeSeparator(Color color, int height, Thickness? margin = null)
        {
            return new Border
            {
                Height          = height,
                Width           = PanelWidth,
                BackgroundColor = color,
                Margin          = margin ?? new Thickness(0),
            };
        }
        // ──────────────────────────────────────────────────────────────────
        //  Update
        // ──────────────────────────────────────────────────────────────────
        private void UpdateUI()
        {
            var closedTrades = TodaysClosed();
            double closed = closedTrades.Sum(t => t.NetProfit);
            double open   = OpenPnL();
            double total  = closed + open;

            SetMoney(_closedVal, closed);
            SetMoney(_openVal, open);
            SetMoney(_totalVal, total);

            if (_returnVal != null)
            {
                double pct = Account.Balance != 0 ? total / Account.Balance * 100.0 : 0;
                _returnVal.Text            = (pct >= 0 ? "+" : "") + pct.ToString("F2") + "%";
                _returnVal.ForegroundColor = pct >= 0 ? _green : _red;
            }
            if (_countVal != null)
            {
                _countVal.Text            = closedTrades.Count.ToString();
                _countVal.ForegroundColor = _text;
            }
            if (_winVal != null)
            {
                int n = closedTrades.Count;
                int wins = closedTrades.Count(t => t.NetProfit > 0);
                double rate = n > 0 ? 100.0 * wins / n : 0;
                _winVal.Text            = $"{wins}/{n} ({rate:F0}%)";
                _winVal.ForegroundColor = _text;
            }
            if (_bestVal != null)
            {
                double best = closedTrades.Count > 0 ? closedTrades.Max(t => t.NetProfit) : 0;
                SetMoney(_bestVal, best);
            }
            if (_worstVal != null)
            {
                double worst = closedTrades.Count > 0 ? closedTrades.Min(t => t.NetProfit) : 0;
                SetMoney(_worstVal, worst);
            }
        }
        private void SetMoney(TextBlock tb, double v)
        {
            if (tb == null) return;
            tb.Text            = Fmt(v) + (ShowCurrency ? " " + AccountCurrency() : "");
            tb.ForegroundColor = v >= 0 ? _green : _red;
        }
        private string Fmt(double v)
        {
            string sign = v >= 0 ? "+" : "";
            if (Math.Abs(v) >= 1000)
                return sign + (v / 1000.0).ToString("F2") + "K";
            return sign + v.ToString("F2");
        }
        // ──────────────────────────────────────────────────────────────────
        //  Helpers
        // ──────────────────────────────────────────────────────────────────
        private string AccountCurrency()
        {
            try { return Account.Asset != null ? Account.Asset.Name : ""; }
            catch { return ""; }
        }
        private static TimeZoneInfo ResolveZone(DayZone z)
        {
            switch (z)
            {
                case DayZone.NewYork: return FindTz("Eastern Standard Time", "America/New_York");
                case DayZone.London:  return FindTz("GMT Standard Time", "Europe/London");
                case DayZone.Tokyo:   return FindTz("Tokyo Standard Time", "Asia/Tokyo");
                // The indicator runs with TimeZone = UTC, so server time == UTC here.
                case DayZone.ServerTime: return TimeZoneInfo.Utc;
                default:              return TimeZoneInfo.Utc;
            }
        }
        private static TimeZoneInfo FindTz(string windowsId, string ianaId)
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(windowsId); }
            catch
            {
                try { return TimeZoneInfo.FindSystemTimeZoneById(ianaId); }
                catch { return TimeZoneInfo.Utc; }
            }
        }
        private Color ParseColor(string hex, Color fallback)
        {
            if (string.IsNullOrWhiteSpace(hex)) return fallback;
            hex = hex.Trim().TrimStart('#');
            try
            {
                if (hex.Length == 6)
                    return Color.FromArgb(255,
                        Convert.ToInt32(hex.Substring(0, 2), 16),
                        Convert.ToInt32(hex.Substring(2, 2), 16),
                        Convert.ToInt32(hex.Substring(4, 2), 16));
                if (hex.Length == 8)
                    return Color.FromArgb(
                        Convert.ToInt32(hex.Substring(0, 2), 16),
                        Convert.ToInt32(hex.Substring(2, 2), 16),
                        Convert.ToInt32(hex.Substring(4, 2), 16),
                        Convert.ToInt32(hex.Substring(6, 2), 16));
            }
            catch { /* fall through to fallback */ }
            return fallback;
        }
        private static HorizontalAlignment HAlign(AnchorCorner a) =>
            (a == AnchorCorner.TopRight || a == AnchorCorner.BottomRight)
                ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        private static VerticalAlignment VAlign(AnchorCorner a) =>
            (a == AnchorCorner.BottomLeft || a == AnchorCorner.BottomRight)
                ? VerticalAlignment.Bottom : VerticalAlignment.Top;
        private Thickness AnchorMargin(AnchorCorner a)
        {
            switch (a)
            {
                case AnchorCorner.TopRight:    return new Thickness(0, PanelY, PanelX, 0);
                case AnchorCorner.BottomLeft:  return new Thickness(PanelX, 0, 0, PanelY);
                case AnchorCorner.BottomRight: return new Thickness(0, 0, PanelX, PanelY);
                default:                       return new Thickness(PanelX, PanelY, 0, 0);
            }
        }
        // ─── Label sets ───
        private struct LabelSet
        {
            public string Header, Closed, Open, Total, Return, Count, WinRate, Best, Worst;
        }
        private static LabelSet Labels(UiLanguage lang)
        {
            if (lang == UiLanguage.English)
                return new LabelSet
                {
                    Header = "P/L TODAY", Closed = "Closed (A)", Open = "Open (C)",
                    Total = "Total (B=A+C)", Return = "Return %", Count = "Trades",
                    WinRate = "Win rate", Best = "Best", Worst = "Worst",
                };
            return new LabelSet
            {
                Header = "P/L HÔM NAY", Closed = "Đã chốt (A)", Open = "Đang mở (C)",
                Total = "Tổng (B=A+C)", Return = "Lợi nhuận %", Count = "Số lệnh",
                WinRate = "Tỉ lệ thắng", Best = "Lãi nhất", Worst = "Lỗ nhất",
            };
        }
    }
}
